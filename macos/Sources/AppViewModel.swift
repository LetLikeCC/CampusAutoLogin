import Foundation
import Combine
import Network
import AppKit

@MainActor
final class AppViewModel: ObservableObject {
    @Published var config: AppConfig
    @Published var usernameInput: String
    @Published var passwordInput: String
    @Published var showPassword: Bool = false
    @Published var isLoginBoxExpanded: Bool = false

    @Published var portalState: PortalState = .unknown
    @Published var statusBadgeText: String = "待检测"
    @Published var subtitleText: String = "正在准备检测校园网状态..."
    @Published var isBusy: Bool = false
    @Published var isCheckingUpdate: Bool = false
    @Published var showAboutSheet: Bool = false
    @Published var logLines: [String] = []

    var onStatusChanged: ((PortalState) -> Void)?
    var onHideToMenuBar: (() -> Void)?

    private let client = DrComClient()
    private var opInFlight = false
    private var manualLogoutPaused = false
    private var consecutiveAutoFailures = 0
    private var lastScheduleRunDate = ""
    private var nextAutoCheckDate = Date().addingTimeInterval(60)
    private var networkDebounceTarget: Date = .distantFuture
    private var hasObservedInitialPath = false

    private var heartbeatTimer: Timer?
    private let pathMonitor = NWPathMonitor()
    private let monitorQueue = DispatchQueue(label: "com.letlikecc.CampusAutoLogin.netmonitor")

    init() {
        let loaded = AppConfig.load()
        self.config = loaded
        self.usernameInput = loaded.username
        self.passwordInput = KeychainHelper.loadPassword()
        appendLog("程序已就绪（当前运营商：\(loaded.operatorType.displayName)）")
    }

    var hasSavedCredentials: Bool {
        !usernameInput.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty && !passwordInput.isEmpty
    }

    var maskedUsernameDisplay: String {
        var tmp = config
        tmp.username = usernameInput
        return tmp.maskedUsername
    }

    var scheduleDateBindingValue: Date {
        var comps = DateComponents()
        comps.year = 2026
        comps.month = 1
        comps.day = 1
        comps.hour = config.scheduledHour
        comps.minute = config.scheduledMinute
        return Calendar.current.date(from: comps) ?? Date()
    }

    func startBackgroundServices() {
        startHeartbeatTimer()
        startNetworkMonitor()

        Task {
            if config.autoLoginOnStartOrNetwork && hasSavedCredentials {
                await triggerLogin(isManual: false, reason: "启动自动登录")
            } else {
                await refreshStatus(logOutput: false)
            }
        }
    }

    func stopBackgroundServices() {
        heartbeatTimer?.invalidate()
        heartbeatTimer = nil
        pathMonitor.cancel()
        persistConfigOnly()
    }

    private func startHeartbeatTimer() {
        heartbeatTimer?.invalidate()
        heartbeatTimer = Timer.scheduledTimer(withTimeInterval: 1.0, repeats: true) { [weak self] _ in
            Task { @MainActor [weak self] in
                await self?.onHeartbeatTick()
            }
        }
    }

    private func startNetworkMonitor() {
        pathMonitor.pathUpdateHandler = { [weak self] path in
            Task { @MainActor [weak self] in
                guard let self = self else { return }
                if !self.hasObservedInitialPath {
                    self.hasObservedInitialPath = true
                    return
                }
                if path.status == .satisfied {
                    // 防抖 3 秒，等 DHCP 与路由就绪
                    self.networkDebounceTarget = Date().addingTimeInterval(3)
                }
            }
        }
        pathMonitor.start(queue: monitorQueue)
    }

    private func onHeartbeatTick() async {
        let now = Date()

        // 1. 网络变动防抖触发
        if now >= networkDebounceTarget {
            networkDebounceTarget = .distantFuture
            if config.autoLoginOnStartOrNetwork && !manualLogoutPaused && hasSavedCredentials {
                await triggerLogin(isManual: false, reason: "检测到网络恢复")
            } else {
                await refreshStatus(logOutput: false)
            }
            return
        }

        // 2. 每日定时登录检查
        if config.scheduledLoginEnabled && hasSavedCredentials {
            let cal = Calendar.current
            let hour = cal.component(.hour, from: now)
            let minute = cal.component(.minute, from: now)
            let today = Self.dateKeyFormatter.string(from: now)
            if hour == config.scheduledHour && minute == config.scheduledMinute && lastScheduleRunDate != today {
                lastScheduleRunDate = today
                manualLogoutPaused = false
                let timeLabel = String(format: "%02d:%02d", config.scheduledHour, config.scheduledMinute)
                await triggerLogin(isManual: false, reason: "每日定时登录(\(timeLabel))")
                return
            }
        }

        // 3. 后台断线自动重连检查
        if config.autoReconnect && !manualLogoutPaused && now >= nextAutoCheckDate {
            nextAutoCheckDate = now.addingTimeInterval(TimeInterval(config.checkIntervalSeconds))
            await runAutoKeepAlive()
        }
    }

    func saveCredentialsAndCollapse() {
        let trimmedUser = usernameInput.trimmingCharacters(in: .whitespacesAndNewlines)
        if trimmedUser.isEmpty || passwordInput.isEmpty {
            showInfoAlert(title: "提示", message: "请输入学号和密码后再保存。")
            return
        }
        usernameInput = trimmedUser
        config.username = trimmedUser
        config.save()
        let saved = KeychainHelper.savePassword(passwordInput)
        if saved {
            appendLog("已通过 macOS 钥匙串加密保存登录信息（\(maskedUsernameDisplay)）")
        } else {
            appendLog("警告：钥匙串保存密码失败，请检查系统钥匙串权限")
        }
        isLoginBoxExpanded = false
    }

    func updateOperator(_ op: CampusOperator) {
        guard config.operatorType != op else { return }
        config.operatorType = op
        config.save()
        appendLog("已切换运营商为：\(op.displayName)")
    }

    func updateAutoLogin(_ enabled: Bool) {
        config.autoLoginOnStartOrNetwork = enabled
        config.save()
    }

    func updateAutoReconnect(_ enabled: Bool) {
        config.autoReconnect = enabled
        config.save()
        if enabled {
            nextAutoCheckDate = Date().addingTimeInterval(TimeInterval(config.checkIntervalSeconds))
        }
    }

    func updateScheduledLogin(_ enabled: Bool) {
        config.scheduledLoginEnabled = enabled
        config.save()
        if enabled {
            let label = String(format: "%02d:%02d", config.scheduledHour, config.scheduledMinute)
            appendLog("已开启每日定时登录（每天 \(label)）")
        }
    }

    func updateScheduledTime(_ date: Date) {
        let cal = Calendar.current
        config.scheduledHour = cal.component(.hour, from: date)
        config.scheduledMinute = cal.component(.minute, from: date)
        config.save()
    }

    func updateStartWithMacOS(_ enabled: Bool) {
        do {
            try LaunchAgentManager.setEnabled(enabled)
            config.startWithMacOS = enabled
            config.save()
            appendLog(enabled ? "已开启开机自动启动（开机静默运行在顶部菜单栏）" : "已关闭开机自动启动")
        } catch {
            config.startWithMacOS = LaunchAgentManager.isEnabled()
            appendLog("设置开机自启失败：\(error.localizedDescription)")
            showInfoAlert(title: "提示", message: "设置开机自启失败：\(error.localizedDescription)")
        }
    }

    func persistConfigOnly() {
        config.username = usernameInput.trimmingCharacters(in: .whitespacesAndNewlines)
        config.save()
        if !passwordInput.isEmpty {
            KeychainHelper.savePassword(passwordInput)
        }
    }

    func refreshStatus(logOutput: Bool) async {
        guard !opInFlight else { return }
        opInFlight = true
        setBusy(true, badgeText: "检测中...")
        defer {
            setBusy(false, badgeText: nil)
            opInFlight = false
        }

        let st = await client.checkStatus(config: config)
        applyStatus(st)
        if logOutput {
            appendLog("状态检测：\(st.message)\(formatExtraInfo(st))")
        }
    }

    func triggerLogin(isManual: Bool, reason: String) async {
        guard !opInFlight else {
            if isManual { appendLog("正在执行上一次操作，请稍候...") }
            return
        }

        if isManual {
            manualLogoutPaused = false
            consecutiveAutoFailures = 0
        }

        persistConfigOnly()
        if !hasSavedCredentials {
            if isManual {
                isLoginBoxExpanded = true
                appendLog("未有登录信息，请先填写学号和密码")
                showInfoAlert(title: "提示", message: "请先填写学号和密码并保存后再登录。")
            }
            return
        }

        if isLoginBoxExpanded {
            isLoginBoxExpanded = false
        }

        opInFlight = true
        setBusy(true, badgeText: "登录中...")
        defer {
            setBusy(false, badgeText: nil)
            opInFlight = false
        }

        appendLog("\(reason)（\(config.operatorType.displayName)）...")
        let res = await client.login(config: config, plainPassword: passwordInput, skipPreCheck: false)
        appendLog(res.message)

        let st = await client.checkStatus(config: config)
        applyStatus(st)
        nextAutoCheckDate = Date().addingTimeInterval(TimeInterval(config.checkIntervalSeconds))
    }

    func triggerLogout() async {
        guard !opInFlight else {
            appendLog("正在执行上一次操作，请稍候...")
            return
        }

        opInFlight = true
        setBusy(true, badgeText: "注销中...")
        defer {
            setBusy(false, badgeText: nil)
            opInFlight = false
        }

        appendLog("正在发送注销下线请求...")
        let res = await client.logout(config: config)
        appendLog(res.message)
        if res.success {
            manualLogoutPaused = true
            if config.autoReconnect {
                appendLog("已暂停自动重连（点击“立即登录”后自动恢复）")
            }
        }
        let st = await client.checkStatus(config: config)
        applyStatus(st)
    }

    private func runAutoKeepAlive() async {
        guard hasSavedCredentials, !opInFlight else { return }
        opInFlight = true
        defer { opInFlight = false }

        let st = await client.checkStatus(config: config)
        applyStatus(st)

        if st.state == .online {
            consecutiveAutoFailures = 0
            return
        }

        if st.state == .offline {
            appendLog("检测到校园网已掉线，正在自动重连...")
            let loginRes = await client.login(config: config, plainPassword: passwordInput, skipPreCheck: true)
            appendLog(loginRes.message)

            let after = await client.checkStatus(config: config)
            applyStatus(after)

            if loginRes.success {
                consecutiveAutoFailures = 0
            } else {
                consecutiveAutoFailures += 1
                if consecutiveAutoFailures >= 5 {
                    nextAutoCheckDate = Date().addingTimeInterval(300)
                    consecutiveAutoFailures = 0
                    appendLog("连续自动重连失败 5 次，进入 5 分钟冷却期以避免频繁请求")
                }
            }
        }
    }

    func checkForUpdates() async {
        guard !isCheckingUpdate else { return }
        isCheckingUpdate = true
        appendLog("正在连接 GitHub 检查最新版本...")
        defer { isCheckingUpdate = false }

        let res = await UpdateChecker.checkLatest()
        appendLog("更新检查：\(res.message)")

        let alert = NSAlert()
        if res.success && res.hasUpdate {
            alert.messageText = "发现新版本"
            alert.informativeText = "\(res.message)\n\n是否立即打开 GitHub Release 页面下载最新版本？"
            alert.alertStyle = .informational
            alert.addButton(withTitle: "打开下载页面")
            alert.addButton(withTitle: "稍后再说")
            if alert.runModal() == .alertFirstButtonReturn {
                openURL(res.releaseUrl)
            }
        } else if res.success {
            alert.messageText = "检查更新"
            alert.informativeText = res.message
            alert.alertStyle = .informational
            alert.addButton(withTitle: "好的")
            alert.runModal()
        } else {
            alert.messageText = "检查更新"
            alert.informativeText = "\(res.message)\n\n是否直接打开 GitHub Releases 页面手动查看？"
            alert.alertStyle = .warning
            alert.addButton(withTitle: "打开 GitHub")
            alert.addButton(withTitle: "取消")
            if alert.runModal() == .alertFirstButtonReturn {
                openURL(AppInfo.releasesUrl)
            }
        }
    }

    func openURL(_ urlString: String) {
        if let url = URL(string: urlString) {
            NSWorkspace.shared.open(url)
        }
    }

    func clearLogs() {
        logLines.removeAll()
    }

    func appendLog(_ message: String) {
        let ts = Self.timeFormatter.string(from: Date())
        logLines.append("[\(ts)] \(message)")
        if logLines.count > 120 {
            logLines.removeFirst(logLines.count - 80)
        }
    }

    private func setBusy(_ busy: Bool, badgeText: String?) {
        isBusy = busy
        if busy, let text = badgeText {
            statusBadgeText = text
        }
    }

    private func applyStatus(_ st: StatusResult) {
        portalState = st.state
        switch st.state {
        case .online:
            statusBadgeText = "已在线"
        case .offline:
            statusBadgeText = "未登录"
        case .unreachable:
            statusBadgeText = "未连接门户"
        case .unknown:
            statusBadgeText = "待检测"
        }
        let extra = formatExtraInfo(st)
        subtitleText = extra.isEmpty ? st.message : "\(st.message)\(extra)"
        onStatusChanged?(st.state)
    }

    private func formatExtraInfo(_ st: StatusResult) -> String {
        if !st.account.isEmpty && !st.clientIp.isEmpty {
            return "（账号 \(st.account) / IP \(st.clientIp)）"
        }
        if !st.clientIp.isEmpty {
            return "（IP \(st.clientIp)）"
        }
        return ""
    }

    private func showInfoAlert(title: String, message: String) {
        let alert = NSAlert()
        alert.messageText = title
        alert.informativeText = message
        alert.alertStyle = .informational
        alert.addButton(withTitle: "好的")
        alert.runModal()
    }

    private static let timeFormatter: DateFormatter = {
        let f = DateFormatter()
        f.dateFormat = "HH:mm:ss"
        return f
    }()

    private static let dateKeyFormatter: DateFormatter = {
        let f = DateFormatter()
        f.dateFormat = "yyyy-MM-dd"
        return f
    }()
}
