import AppKit
import SwiftUI

@MainActor
final class AppDelegate: NSObject, NSApplicationDelegate, NSWindowDelegate {
    private static let showWindowNotification = Notification.Name("com.letlikecc.CampusAutoLogin.ShowMainWindow")

    private let viewModel = AppViewModel()
    private var mainWindow: NSWindow?
    private var statusItem: NSStatusItem?
    private var isQuitting = false

    func applicationDidFinishLaunching(_ notification: Notification) {
        // 单实例检测：如果已有实例在运行，发送唤醒通知并退出当前新进程
        let running = NSRunningApplication.runningApplications(withBundleIdentifier: AppInfo.bundleIdentifier)
        if running.count > 1 {
            DistributedNotificationCenter.default().postNotificationName(
                Self.showWindowNotification,
                object: nil,
                userInfo: nil,
                deliverImmediately: true
            )
            NSApp.terminate(nil)
            return
        }

        DistributedNotificationCenter.default().addObserver(
            self,
            selector: #selector(handleExternalShowRequest),
            name: Self.showWindowNotification,
            object: nil
        )

        setupMainMenu()
        setupStatusBarItem()
        setupMainWindow()

        viewModel.onStatusChanged = { [weak self] state in
            self?.updateStatusBarIcon(state: state)
        }
        viewModel.onHideToMenuBar = { [weak self] in
            self?.hideToMenuBar()
        }

        let startSilent = CommandLine.arguments.contains("--silent")
        if startSilent {
            NSApp.setActivationPolicy(.accessory)
            mainWindow?.orderOut(nil)
        } else {
            showMainWindow()
        }

        viewModel.startBackgroundServices()
    }

    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows flag: Bool) -> Bool {
        showMainWindow()
        return true
    }

    func applicationWillTerminate(_ notification: Notification) {
        viewModel.stopBackgroundServices()
        DistributedNotificationCenter.default().removeObserver(self)
    }

    func windowShouldClose(_ sender: NSWindow) -> Bool {
        if isQuitting {
            return true
        }
        hideToMenuBar()
        return false
    }

    private func setupMainMenu() {
        // 补齐标准应用菜单与编辑菜单，确保 TextField/SecureField 中 ⌘C / ⌘V / ⌘X / ⌘A 正常工作
        let mainMenu = NSMenu()

        let appMenuItem = NSMenuItem()
        mainMenu.addItem(appMenuItem)
        let appMenu = NSMenu()
        appMenu.addItem(withTitle: "关于 \(AppInfo.appName)", action: #selector(menuShowAbout), keyEquivalent: "")
        appMenu.addItem(NSMenuItem.separator())
        appMenu.addItem(withTitle: "隐藏到菜单栏", action: #selector(menuHideToMenuBar), keyEquivalent: "w")
        appMenu.addItem(withTitle: "退出 \(AppInfo.appName)", action: #selector(menuQuit), keyEquivalent: "q")
        appMenuItem.submenu = appMenu

        let editMenuItem = NSMenuItem()
        mainMenu.addItem(editMenuItem)
        let editMenu = NSMenu(title: "编辑")
        editMenu.addItem(withTitle: "撤销", action: Selector(("undo:")), keyEquivalent: "z")
        editMenu.addItem(withTitle: "重做", action: Selector(("redo:")), keyEquivalent: "Z")
        editMenu.addItem(NSMenuItem.separator())
        editMenu.addItem(withTitle: "剪切", action: #selector(NSText.cut(_:)), keyEquivalent: "x")
        editMenu.addItem(withTitle: "拷贝", action: #selector(NSText.copy(_:)), keyEquivalent: "c")
        editMenu.addItem(withTitle: "粘贴", action: #selector(NSText.paste(_:)), keyEquivalent: "v")
        editMenu.addItem(withTitle: "全选", action: #selector(NSText.selectAll(_:)), keyEquivalent: "a")
        editMenuItem.submenu = editMenu

        NSApp.mainMenu = mainMenu
    }

    private func setupMainWindow() {
        let hostingController = NSHostingController(rootView: ContentView(vm: viewModel))
        if #available(macOS 13.0, *) {
            hostingController.sizingOptions = [.preferredContentSize]
        }

        let window = NSWindow(contentViewController: hostingController)
        window.title = AppInfo.appName
        window.styleMask = [.titled, .closable, .miniaturizable]
        window.isReleasedWhenClosed = false
        window.delegate = self
        window.center()
        mainWindow = window
    }

    private func setupStatusBarItem() {
        let item = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength)
        statusItem = item
        updateStatusBarIcon(state: .unknown)

        let menu = NSMenu()
        menu.addItem(withTitle: "打开主界面", action: #selector(menuOpenMainWindow), keyEquivalent: "")
        menu.addItem(NSMenuItem.separator())
        menu.addItem(withTitle: "立即登录", action: #selector(menuLogin), keyEquivalent: "")
        menu.addItem(withTitle: "一键注销", action: #selector(menuLogout), keyEquivalent: "")
        menu.addItem(withTitle: "检测状态", action: #selector(menuCheckStatus), keyEquivalent: "")
        menu.addItem(NSMenuItem.separator())
        menu.addItem(withTitle: "退出程序", action: #selector(menuQuit), keyEquivalent: "")
        item.menu = menu
    }

    private func updateStatusBarIcon(state: PortalState) {
        guard let button = statusItem?.button else { return }
        let symbolName: String
        let tooltip: String
        switch state {
        case .online:
            symbolName = "wifi"
            tooltip = "\(AppInfo.appName) - 已在线"
        case .offline:
            symbolName = "wifi.exclamationmark"
            tooltip = "\(AppInfo.appName) - 未登录"
        case .unreachable:
            symbolName = "wifi.slash"
            tooltip = "\(AppInfo.appName) - 无法连接门户"
        case .unknown:
            symbolName = "wifi"
            tooltip = AppInfo.appName
        }

        if let img = NSImage(systemSymbolName: symbolName, accessibilityDescription: tooltip) {
            img.isTemplate = true
            button.image = img
        } else {
            button.title = "网"
        }
        button.toolTip = tooltip
    }

    private func showMainWindow() {
        NSApp.setActivationPolicy(.regular)
        mainWindow?.makeKeyAndOrderFront(nil)
        if #available(macOS 14.0, *) {
            NSApp.activate()
        } else {
            NSApp.activate(ignoringOtherApps: true)
        }
    }

    private func hideToMenuBar() {
        viewModel.persistConfigOnly()
        mainWindow?.orderOut(nil)
        NSApp.setActivationPolicy(.accessory)
    }

    @objc private func handleExternalShowRequest() {
        showMainWindow()
    }

    @objc private func menuOpenMainWindow() {
        showMainWindow()
    }

    @objc private func menuHideToMenuBar() {
        hideToMenuBar()
    }

    @objc private func menuShowAbout() {
        showMainWindow()
        viewModel.showAboutSheet = true
    }

    @objc private func menuLogin() {
        Task { await viewModel.triggerLogin(isManual: true, reason: "菜单栏快捷登录") }
    }

    @objc private func menuLogout() {
        Task { await viewModel.triggerLogout() }
    }

    @objc private func menuCheckStatus() {
        Task { await viewModel.refreshStatus(logOutput: true) }
    }

    @objc private func menuQuit() {
        isQuitting = true
        viewModel.stopBackgroundServices()
        NSApp.terminate(nil)
    }
}
