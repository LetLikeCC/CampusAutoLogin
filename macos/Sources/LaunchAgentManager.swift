import Foundation

enum LaunchAgentManager {
    private static let label = AppInfo.bundleIdentifier

    private static var plistURL: URL {
        let home = FileManager.default.homeDirectoryForCurrentUser
        return home
            .appendingPathComponent("Library/LaunchAgents", isDirectory: true)
            .appendingPathComponent("\(label).plist")
    }

    static func isEnabled() -> Bool {
        FileManager.default.fileExists(atPath: plistURL.path)
    }

    static func setEnabled(_ enable: Bool) throws {
        let fm = FileManager.default
        if !enable {
            if fm.fileExists(atPath: plistURL.path) {
                try fm.removeItem(at: plistURL)
            }
            return
        }

        let dir = plistURL.deletingLastPathComponent()
        try fm.createDirectory(at: dir, withIntermediateDirectories: true)

        let executablePath = Bundle.main.executablePath ?? CommandLine.arguments[0]
        let plistDict: [String: Any] = [
            "Label": label,
            "ProgramArguments": [executablePath, "--silent"],
            "RunAtLoad": true,
            "KeepAlive": false
        ]

        let data = try PropertyListSerialization.data(
            fromPropertyList: plistDict,
            format: .xml,
            options: 0
        )
        try data.write(to: plistURL, options: .atomic)
    }
}
