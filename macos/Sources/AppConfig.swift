import Foundation

enum CampusOperator: String, CaseIterable, Codable, Identifiable {
    case campus = "campus"
    case telecom = "telecom"
    case mobile = "mobile"
    case unicom = "unicom"
    case broadnet = "broadnet"

    var id: String { rawValue }

    var displayName: String {
        switch self {
        case .campus: return "校园网"
        case .telecom: return "中国电信"
        case .mobile: return "中国移动"
        case .unicom: return "中国联通"
        case .broadnet: return "中国广电"
        }
    }

    var r3: String {
        switch self {
        case .campus: return "0"
        case .telecom: return "1"
        case .unicom: return "2"
        case .mobile: return "3"
        case .broadnet: return "4"
        }
    }

    var r6: String {
        switch self {
        case .campus: return "1"
        default: return "0"
        }
    }

    var terminalType: String {
        switch self {
        case .campus: return "2"
        default: return "1"
        }
    }

    var versionParam: String {
        switch self {
        case .campus: return "1224"
        case .broadnet: return "6780"
        default: return "4822"
        }
    }
}

struct AppConfig: Codable {
    var username: String = ""
    var operatorType: CampusOperator = .campus

    var autoLoginOnStartOrNetwork: Bool = true
    var autoReconnect: Bool = true
    var scheduledLoginEnabled: Bool = false
    var scheduledHour: Int = 6
    var scheduledMinute: Int = 30
    var startWithMacOS: Bool = false

    var portalHost: String = "10.1.2.3"
    var loginPath: String = "/drcom/login"
    var statusPath: String = "/drcom/chkstatus"
    var logoutPath: String = "/drcom/logout"
    var userSuffix: String = ""
    var callback: String = "dr1003"
    var mkKey: String = "123456"
    var r1: String = "0"
    var r2: String = ""
    var para: String = "00"
    var v6ip: String = ""
    var lang: String = "zh-cn"
    var jsVersion: String = "4.2.1"

    var checkIntervalSeconds: Int = 60
    var requestTimeoutSeconds: Int = 8

    var effectiveUsername: String {
        username.trimmingCharacters(in: .whitespacesAndNewlines) +
        userSuffix.trimmingCharacters(in: .whitespacesAndNewlines)
    }

    var maskedUsername: String {
        let u = username.trimmingCharacters(in: .whitespacesAndNewlines)
        if u.count <= 4 { return u }
        if u.count <= 7 {
            return "\(u.prefix(2))***\(u.suffix(2))"
        }
        return "\(u.prefix(4))****\(u.suffix(2))"
    }

    mutating func normalize() {
        if portalHost.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty { portalHost = "10.1.2.3" }
        if loginPath.isEmpty { loginPath = "/drcom/login" }
        if statusPath.isEmpty { statusPath = "/drcom/chkstatus" }
        if logoutPath.isEmpty { logoutPath = "/drcom/logout" }
        if callback.isEmpty { callback = "dr1003" }
        if mkKey.isEmpty { mkKey = "123456" }
        if lang.isEmpty { lang = "zh-cn" }
        if jsVersion.isEmpty { jsVersion = "4.2.1" }
        checkIntervalSeconds = min(max(checkIntervalSeconds, 15), 3600)
        requestTimeoutSeconds = min(max(requestTimeoutSeconds, 3), 30)
        if scheduledHour < 0 || scheduledHour > 23 { scheduledHour = 6 }
        if scheduledMinute < 0 || scheduledMinute > 59 { scheduledMinute = 30 }
    }

    static func configFileURL() -> URL {
        let appSupport = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask).first!
        let dir = appSupport.appendingPathComponent(AppInfo.englishName, isDirectory: true)
        try? FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
        return dir.appendingPathComponent("config.json")
    }

    static func load() -> AppConfig {
        let url = configFileURL()
        guard let data = try? Data(contentsOf: url),
              var decoded = try? JSONDecoder().decode(AppConfig.self, from: data) else {
            var fresh = AppConfig()
            fresh.startWithMacOS = LaunchAgentManager.isEnabled()
            return fresh
        }
        decoded.normalize()
        decoded.startWithMacOS = LaunchAgentManager.isEnabled()
        return decoded
    }

    func save() {
        var copy = self
        copy.normalize()
        let url = Self.configFileURL()
        let encoder = JSONEncoder()
        encoder.outputFormatting = [.prettyPrinted, .sortedKeys]
        guard let data = try? encoder.encode(copy) else { return }
        try? data.write(to: url, options: .atomic)
    }
}
