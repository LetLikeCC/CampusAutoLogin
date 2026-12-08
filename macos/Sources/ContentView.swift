import SwiftUI
import AppKit

struct ContentView: View {
    @ObservedObject var vm: AppViewModel

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            headerSection
            accountAndActionCard
            toggleCard
            logCard
            footerBar
        }
        .padding(.horizontal, 16)
        .padding(.top, 14)
        .padding(.bottom, 10)
        .frame(width: 432)
        .background(Color(NSColor.windowBackgroundColor))
        .fixedSize(horizontal: false, vertical: true)
        .sheet(isPresented: $vm.showAboutSheet) {
            AboutSheetView(onOpenRepo: { vm.openURL(AppInfo.repoUrl) })
        }
    }

    // MARK: - 顶部标题与状态胶囊
    private var headerSection: some View {
        VStack(alignment: .leading, spacing: 4) {
            HStack(alignment: .center) {
                Text(AppInfo.appName)
                    .font(.system(size: 18, weight: .bold))
                Spacer()
                StatusPillView(text: vm.statusBadgeText, state: vm.portalState, isBusy: vm.isBusy)
            }
            Text(vm.subtitleText)
                .font(.system(size: 11.5))
                .foregroundColor(.secondary)
                .lineLimit(1)
                .truncationMode(.tail)
        }
    }

    // MARK: - 折叠式登录信息 + 运营商 + 操作按钮
    private var accountAndActionCard: some View {
        CardBox {
            VStack(alignment: .leading, spacing: 10) {
                // 折叠摘要行
                HStack {
                    HStack(spacing: 6) {
                        Circle()
                            .fill(vm.hasSavedCredentials ? Color.green : Color.orange)
                            .frame(width: 7, height: 7)
                        Text(vm.hasSavedCredentials ? "已保存登录信息（\(vm.maskedUsernameDisplay)）" : "未有登录信息")
                            .font(.system(size: 12.5, weight: .semibold))
                            .foregroundColor(vm.hasSavedCredentials ? Color.green : Color.orange)
                    }
                    Spacer()
                    Button(action: {
                        withAnimation(.easeInOut(duration: 0.16)) {
                            vm.isLoginBoxExpanded.toggle()
                        }
                    }) {
                        Text(vm.isLoginBoxExpanded ? "收起登录框" : (vm.hasSavedCredentials ? "修改登录信息" : "填写登录信息"))
                            .font(.system(size: 11.5))
                    }
                    .buttonStyle(.bordered)
                    .controlSize(.small)
                }

                // 可折叠的账号密码输入区
                if vm.isLoginBoxExpanded {
                    VStack(spacing: 8) {
                        HStack(spacing: 8) {
                            Text("学号")
                                .font(.system(size: 12.5))
                                .frame(width: 34, alignment: .leading)
                            TextField("请输入校园网学号", text: $vm.usernameInput)
                                .textFieldStyle(.roundedBorder)
                        }

                        HStack(spacing: 8) {
                            Text("密码")
                                .font(.system(size: 12.5))
                                .frame(width: 34, alignment: .leading)
                            if vm.showPassword {
                                TextField("请输入校园网密码", text: $vm.passwordInput)
                                    .textFieldStyle(.roundedBorder)
                                    .onSubmit { vm.saveCredentialsAndCollapse() }
                            } else {
                                SecureField("请输入校园网密码", text: $vm.passwordInput)
                                    .textFieldStyle(.roundedBorder)
                                    .onSubmit { vm.saveCredentialsAndCollapse() }
                            }
                            Button(vm.showPassword ? "隐藏" : "显示") {
                                vm.showPassword.toggle()
                            }
                            .buttonStyle(.bordered)
                            .controlSize(.small)
                        }

                        HStack {
                            Spacer().frame(width: 42)
                            Button(action: { vm.saveCredentialsAndCollapse() }) {
                                Text("保存登录信息并收起")
                                    .frame(maxWidth: .infinity)
                            }
                            .buttonStyle(.borderedProminent)
                            .controlSize(.regular)
                        }
                    }
                    .padding(10)
                    .background(Color(NSColor.controlBackgroundColor).opacity(0.6))
                    .cornerRadius(8)
                    .overlay(
                        RoundedRectangle(cornerRadius: 8)
                            .stroke(Color(NSColor.separatorColor).opacity(0.4), lineWidth: 1)
                    )
                }

                Divider()

                // 运营商选择
                HStack(spacing: 10) {
                    Text("运营商")
                        .font(.system(size: 12.5))
                        .frame(width: 44, alignment: .leading)
                    Picker("", selection: Binding(
                        get: { vm.config.operatorType },
                        set: { vm.updateOperator($0) }
                    )) {
                        ForEach(CampusOperator.allCases) { op in
                            Text(op.displayName).tag(op)
                        }
                    }
                    .labelsHidden()
                    .pickerStyle(.menu)
                    .disabled(vm.isBusy)
                }

                // 三个主按钮
                HStack(spacing: 8) {
                    Button(action: {
                        Task { await vm.triggerLogin(isManual: true, reason: "手动点击登录") }
                    }) {
                        Text("立即登录")
                            .font(.system(size: 13, weight: .semibold))
                            .frame(maxWidth: .infinity, minHeight: 28)
                    }
                    .buttonStyle(.borderedProminent)
                    .disabled(vm.isBusy)

                    Button(action: {
                        Task { await vm.triggerLogout() }
                    }) {
                        Text("一键注销")
                            .font(.system(size: 12.5))
                            .foregroundColor(.red)
                            .frame(width: 88, height: 28)
                    }
                    .buttonStyle(.bordered)
                    .disabled(vm.isBusy)

                    Button(action: {
                        Task { await vm.refreshStatus(logOutput: true) }
                    }) {
                        Text("检测状态")
                            .font(.system(size: 12.5))
                            .frame(width: 88, height: 28)
                    }
                    .buttonStyle(.bordered)
                    .disabled(vm.isBusy)
                }
            }
        }
    }

    // MARK: - 四个功能开关卡片
    private var toggleCard: some View {
        CardBox {
            VStack(spacing: 10) {
                toggleRow(
                    title: "启动 / 连网自动登录",
                    subtitle: "打开软件或重新连上校园网时自动登录",
                    isOn: Binding(
                        get: { vm.config.autoLoginOnStartOrNetwork },
                        set: { vm.updateAutoLogin($0) }
                    )
                )

                Divider()

                toggleRow(
                    title: "断线自动重连",
                    subtitle: "后台定时检测状态，掉线后自动重连",
                    isOn: Binding(
                        get: { vm.config.autoReconnect },
                        set: { vm.updateAutoReconnect($0) }
                    )
                )

                Divider()

                HStack(alignment: .center) {
                    VStack(alignment: .leading, spacing: 2) {
                        Text("每日定时登录")
                            .font(.system(size: 12.5, weight: .semibold))
                        Text("每天到达指定时间自动登录校园网")
                            .font(.system(size: 11))
                            .foregroundColor(.secondary)
                    }
                    Spacer()
                    DatePicker(
                        "",
                        selection: Binding(
                            get: { vm.scheduleDateBindingValue },
                            set: { vm.updateScheduledTime($0) }
                        ),
                        displayedComponents: .hourAndMinute
                    )
                    .labelsHidden()
                    .datePickerStyle(.field)
                    .frame(width: 68)
                    .disabled(!vm.config.scheduledLoginEnabled)

                    Toggle("", isOn: Binding(
                        get: { vm.config.scheduledLoginEnabled },
                        set: { vm.updateScheduledLogin($0) }
                    ))
                    .labelsHidden()
                    .toggleStyle(.switch)
                    .controlSize(.small)
                }

                Divider()

                toggleRow(
                    title: "开机自动启动",
                    subtitle: "开机静默运行在顶部菜单栏，无需管理员权限",
                    isOn: Binding(
                        get: { vm.config.startWithMacOS },
                        set: { vm.updateStartWithMacOS($0) }
                    )
                )
            }
        }
    }

    private func toggleRow(title: String, subtitle: String, isOn: Binding<Bool>) -> some View {
        HStack(alignment: .center) {
            VStack(alignment: .leading, spacing: 2) {
                Text(title)
                    .font(.system(size: 12.5, weight: .semibold))
                Text(subtitle)
                    .font(.system(size: 11))
                    .foregroundColor(.secondary)
            }
            Spacer()
            Toggle("", isOn: isOn)
                .labelsHidden()
                .toggleStyle(.switch)
                .controlSize(.small)
        }
    }

    // MARK: - 底部运行日志卡片
    private var logCard: some View {
        CardBox {
            VStack(alignment: .leading, spacing: 6) {
                HStack {
                    Text("运行日志")
                        .font(.system(size: 11.5, weight: .semibold))
                        .foregroundColor(.secondary)
                    Spacer()
                    Button("隐藏到菜单栏") {
                        vm.onHideToMenuBar?()
                    }
                    .buttonStyle(.plain)
                    .font(.system(size: 11))
                    .foregroundColor(.accentColor)

                    Button("清空") {
                        vm.clearLogs()
                    }
                    .buttonStyle(.plain)
                    .font(.system(size: 11))
                    .foregroundColor(.secondary)
                    .padding(.leading, 8)
                }

                ScrollViewReader { proxy in
                    ScrollView {
                        LazyVStack(alignment: .leading, spacing: 3) {
                            ForEach(Array(vm.logLines.enumerated()), id: \.offset) { idx, line in
                                Text(line)
                                    .font(.system(size: 11, design: .monospaced))
                                    .foregroundColor(.primary)
                                    .frame(maxWidth: .infinity, alignment: .leading)
                                    .id(idx)
                            }
                        }
                        .padding(6)
                    }
                    .frame(height: 86)
                    .background(Color(NSColor.textBackgroundColor))
                    .cornerRadius(6)
                    .overlay(
                        RoundedRectangle(cornerRadius: 6)
                            .stroke(Color(NSColor.separatorColor).opacity(0.4), lineWidth: 1)
                    )
                    .modifier(LogAutoScrollModifier(count: vm.logLines.count, proxy: proxy))
                }
            }
        }
    }

    // MARK: - 底部右下角小字按钮（检查更新 + 关于）
    private var footerBar: some View {
        HStack {
            Text("v\(AppInfo.currentVersion) · GUAT")
                .font(.system(size: 10.5))
                .foregroundColor(.secondary.opacity(0.8))
            Spacer()
            Button(vm.isCheckingUpdate ? "检查中..." : "检查更新") {
                Task { await vm.checkForUpdates() }
            }
            .buttonStyle(.plain)
            .font(.system(size: 11))
            .foregroundColor(.secondary)
            .disabled(vm.isCheckingUpdate)

            Button("关于") {
                vm.showAboutSheet = true
            }
            .buttonStyle(.plain)
            .font(.system(size: 11))
            .foregroundColor(.secondary)
            .padding(.leading, 12)
        }
        .padding(.horizontal, 2)
    }
}

// MARK: - 兼容 macOS 12 ~ macOS 27+ 的日志自动滚动修饰器
private struct LogAutoScrollModifier: ViewModifier {
    let count: Int
    let proxy: ScrollViewProxy

    func body(content: Content) -> some View {
        if #available(macOS 14.0, *) {
            content.onChange(of: count) { _, newCount in
                if newCount > 0 {
                    proxy.scrollTo(newCount - 1, anchor: .bottom)
                }
            }
        } else {
            content.onChange(of: count) { newCount in
                if newCount > 0 {
                    proxy.scrollTo(newCount - 1, anchor: .bottom)
                }
            }
        }
    }
}

// MARK: - 通用卡片容器
private struct CardBox<Content: View>: View {
    let content: Content

    init(@ViewBuilder content: () -> Content) {
        self.content = content()
    }

    var body: some View {
        content
            .padding(12)
            .background(Color(NSColor.controlBackgroundColor))
            .cornerRadius(10)
            .overlay(
                RoundedRectangle(cornerRadius: 10)
                    .stroke(Color(NSColor.separatorColor).opacity(0.55), lineWidth: 1)
            )
    }
}

// MARK: - 状态胶囊
private struct StatusPillView: View {
    let text: String
    let state: PortalState
    let isBusy: Bool

    private var tintColor: Color {
        if isBusy { return .blue }
        switch state {
        case .online: return .green
        case .offline: return .orange
        case .unreachable: return .red
        case .unknown: return .blue
        }
    }

    var body: some View {
        HStack(spacing: 5) {
            Circle()
                .fill(tintColor)
                .frame(width: 7, height: 7)
            Text(text)
                .font(.system(size: 11.5, weight: .semibold))
                .foregroundColor(tintColor)
        }
        .padding(.horizontal, 10)
        .padding(.vertical, 4)
        .background(tintColor.opacity(0.14))
        .clipShape(Capsule())
    }
}

// MARK: - 关于弹窗
private struct AboutSheetView: View {
    @Environment(\.dismiss) private var dismiss
    let onOpenRepo: () -> Void

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            HStack(spacing: 12) {
                ZStack {
                    RoundedRectangle(cornerRadius: 10)
                        .fill(Color.accentColor)
                        .frame(width: 42, height: 42)
                    Image(systemName: "wifi")
                        .font(.system(size: 20, weight: .bold))
                        .foregroundColor(.white)
                }
                VStack(alignment: .leading, spacing: 2) {
                    Text("\(AppInfo.appName) (\(AppInfo.englishName))")
                        .font(.system(size: 15, weight: .bold))
                    Text("版本 v\(AppInfo.currentVersion) · macOS 12+ 通用版 · MIT License")
                        .font(.system(size: 11.5))
                        .foregroundColor(.secondary)
                }
            }

            Divider()

            VStack(alignment: .leading, spacing: 6) {
                Text("专为 \(AppInfo.schoolName) 校园网环境打造的原生轻量级自动登录工具。")
                    .font(.system(size: 12.5))
                Text("• 原生 macOS 通用应用（Apple Silicon & Intel），支持五大运营商快速切换")
                    .font(.system(size: 12))
                    .foregroundColor(.secondary)
                Text("• 支持启动/连网自动登录、断线重连、定时登录与开机静默自启")
                    .font(.system(size: 12))
                    .foregroundColor(.secondary)
                Text("• 密码经 macOS 钥匙串本机加密保存，不上传任何个人数据")
                    .font(.system(size: 12))
                    .foregroundColor(.secondary)
            }

            VStack(alignment: .leading, spacing: 4) {
                Text("GitHub 开源仓库：")
                    .font(.system(size: 11.5, weight: .semibold))
                    .foregroundColor(.secondary)
                Button(action: onOpenRepo) {
                    Text(AppInfo.repoUrl)
                        .font(.system(size: 12))
                        .underline()
                }
                .buttonStyle(.plain)
                .foregroundColor(.accentColor)
            }
            .padding(.top, 2)

            HStack {
                Spacer()
                Button("关闭") {
                    dismiss()
                }
                .keyboardShortcut(.cancelAction)
                .buttonStyle(.bordered)
            }
        }
        .padding(20)
        .frame(width: 390)
    }
}
