import Foundation
import CoreFoundation

enum PortalState: Equatable {
    case unknown
    case online
    case offline
    case unreachable
}

struct StatusResult {
    var state: PortalState = .unknown
    var account: String = ""
    var clientIp: String = ""
    var message: String = ""
}

struct ActionResult {
    var success: Bool = false
    var alreadyInTargetState: Bool = false
    var message: String = ""
}

private final class NoRedirectDelegate: NSObject, URLSessionTaskDelegate {
    func urlSession(
        _ session: URLSession,
        task: URLSessionTask,
        willPerformHTTPRedirection response: HTTPURLResponse,
        newRequest request: URLRequest,
        completionHandler: @escaping (URLRequest?) -> Void
    ) {
        completionHandler(nil)
    }
}

final class DrComClient {
    private static let unreservedChars: CharacterSet = {
        var cs = CharacterSet()
        cs.insert(charactersIn: "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-._~")
        return cs
    }()

    private func makeDirectSession(timeoutSeconds: Int) -> URLSession {
        let cfg = URLSessionConfiguration.ephemeral
        // 显式关闭系统代理，避免开启 Clash/Surge 等代理软件时连不上校园网认证地址 10.1.2.3
        cfg.connectionProxyDictionary = [:]
        cfg.requestCachePolicy = .reloadIgnoringLocalCacheData
        cfg.urlCache = nil
        let timeout = TimeInterval(max(timeoutSeconds, 3))
        cfg.timeoutIntervalForRequest = timeout
        cfg.timeoutIntervalForResource = timeout + 2
        return URLSession(configuration: cfg, delegate: NoRedirectDelegate(), delegateQueue: nil)
    }

    private func fetchDirect(url: URL, timeoutSeconds: Int) async throws -> (Data, HTTPURLResponse?) {
        let session = makeDirectSession(timeoutSeconds: timeoutSeconds)
        defer { session.finishTasksAndInvalidate() }
        var req = URLRequest(url: url)
        req.httpMethod = "GET"
        req.setValue("Mozilla/5.0 (Macintosh; arm64 Mac OS X) CampusAutoLogin/\(AppInfo.currentVersion)", forHTTPHeaderField: "User-Agent")
        let (data, response) = try await session.data(for: req)
        return (data, response as? HTTPURLResponse)
    }

    private static func encodeQueryValue(_ value: String) -> String {
        return value.addingPercentEncoding(withAllowedCharacters: unreservedChars) ?? value
    }

    private static func buildBaseURL(_ host: String) -> String {
        let trimmed = host.trimmingCharacters(in: .whitespacesAndNewlines)
        if trimmed.lowercased().hasPrefix("http://") || trimmed.lowercased().hasPrefix("https://") {
            return trimmed.trimmingCharacters(in: CharacterSet(charactersIn: "/"))
        }
        return "http://" + trimmed.trimmingCharacters(in: CharacterSet(charactersIn: "/"))
    }

    private static func normalizePath(_ path: String, fallback: String) -> String {
        var p = path.trimmingCharacters(in: .whitespacesAndNewlines)
        if p.isEmpty { p = fallback }
        if !p.hasPrefix("/") { p = "/" + p }
        return p
    }

    private static func decodeResponse(_ data: Data) -> String {
        if data.isEmpty { return "" }
        if let utf8 = String(data: data, encoding: .utf8), !utf8.contains("\u{FFFD}") {
            return utf8
        }
        let gbkRaw = CFStringConvertEncodingToNSStringEncoding(
            CFStringEncoding(CFStringEncodings.GB_18030_2000.rawValue)
        )
        let gbkEncoding = String.Encoding(rawValue: gbkRaw)
        if let gbk = String(data: data, encoding: gbkEncoding) {
            return gbk
        }
        return String(decoding: data, as: UTF8.self)
    }

    private static func extractRegex(_ pattern: String, from text: String) -> String {
        guard let regex = try? NSRegularExpression(pattern: pattern, options: []) else {
            return ""
        }
        let range = NSRange(text.startIndex..<text.endIndex, in: text)
        guard let match = regex.firstMatch(in: text, options: [], range: range),
              match.numberOfRanges > 1,
              let swiftRange = Range(match.range(at: 1), in: text) else {
            return ""
        }
        return String(text[swiftRange])
    }

    func checkStatus(config: AppConfig) async -> StatusResult {
        var res = StatusResult()
        let baseUrl = Self.buildBaseURL(config.portalHost)
        let statusPath = Self.normalizePath(config.statusPath, fallback: "/drcom/chkstatus")
        let ts = Int64(Date().timeIntervalSince1970 * 1000)
        let urlStr = "\(baseUrl)\(statusPath)?callback=\(Self.encodeQueryValue(config.callback))&_=\(ts)"

        guard let url = URL(string: urlStr) else {
            res.state = .unreachable
            res.message = "认证地址格式无效"
            return res
        }

        do {
            let (data, _) = try await fetchDirect(url: url, timeoutSeconds: config.requestTimeoutSeconds)
            let body = Self.decodeResponse(data)

            let code = Self.extractRegex("\"result\"\\s*:\\s*(\\d+)", from: body)
            res.account = Self.extractRegex("\"uid\"\\s*:\\s*\"([^\"]*)\"", from: body)
            res.clientIp = Self.extractRegex("\"v46ip\"\\s*:\\s*\"([^\"]*)\"", from: body)
            if res.clientIp.isEmpty {
                res.clientIp = Self.extractRegex("\"v4ip\"\\s*:\\s*\"([^\"]*)\"", from: body)
            }

            if code == "1" {
                res.state = .online
                res.message = "校园网已在线"
                return res
            }
            if code == "0" {
                res.state = .offline
                res.message = "校园网未登录"
                return res
            }

            let internetOk = await checkCaptive204(timeoutSeconds: config.requestTimeoutSeconds)
            if internetOk {
                res.state = .online
                res.message = "网络已连通（外网 204 检测通过）"
            } else {
                res.state = .offline
                res.message = "门户返回未认证状态"
            }
            return res
        } catch {
            let internetOk = await checkCaptive204(timeoutSeconds: min(config.requestTimeoutSeconds, 4))
            if internetOk {
                res.state = .online
                res.message = "无法访问校园网门户，但当前外网畅通（可能正在使用其他网络）"
            } else {
                res.state = .unreachable
                res.message = "无法连接校园网门户：\(error.localizedDescription)"
            }
            return res
        }
    }

    private func checkCaptive204(timeoutSeconds: Int) async -> Bool {
        let probes: [(String, Bool)] = [
            ("http://connect.rom.miui.com/generate_204", true),
            ("http://www.msftconnecttest.com/connecttest.txt", false)
        ]
        for (urlStr, expect204) in probes {
            guard let url = URL(string: urlStr) else { continue }
            do {
                let (data, httpResp) = try await fetchDirect(url: url, timeoutSeconds: timeoutSeconds)
                if expect204 && httpResp?.statusCode == 204 {
                    return true
                }
                if !expect204 && httpResp?.statusCode == 200 {
                    let body = String(decoding: data, as: UTF8.self)
                    if body.contains("Microsoft Connect Test") {
                        return true
                    }
                }
            } catch {
                continue
            }
        }
        return false
    }

    static func buildLoginURL(config: AppConfig, loginUser: String, plainPassword: String) -> URL? {
        let baseUrl = buildBaseURL(config.portalHost)
        let loginPath = normalizePath(config.loginPath, fallback: "/drcom/login")
        let op = config.operatorType

        let pairs: [(String, String)] = [
            ("callback", config.callback),
            ("DDDDD", loginUser),
            ("upass", plainPassword),
            ("0MKKey", config.mkKey),
            ("R1", config.r1),
            ("R2", config.r2),
            ("R3", op.r3),
            ("R6", op.r6),
            ("para", config.para),
            ("v6ip", config.v6ip),
            ("terminal_type", op.terminalType),
            ("lang", config.lang),
            ("jsVersion", config.jsVersion),
            ("v", op.versionParam),
            ("lang", "zh")
        ]

        let query = pairs
            .map { "\($0.0)=\(encodeQueryValue($0.1))" }
            .joined(separator: "&")

        return URL(string: "\(baseUrl)\(loginPath)?\(query)")
    }

    func login(config: AppConfig, plainPassword: String, skipPreCheck: Bool = false) async -> ActionResult {
        var result = ActionResult()
        let loginUser = config.effectiveUsername
        if loginUser.isEmpty || plainPassword.isEmpty {
            result.success = false
            result.message = "请先填写学号和密码"
            return result
        }

        if !skipPreCheck {
            let pre = await checkStatus(config: config)
            if pre.state == .online {
                result.success = true
                result.alreadyInTargetState = true
                result.message = "当前已在线，无需重复登录"
                return result
            }
        }

        guard let url = Self.buildLoginURL(config: config, loginUser: loginUser, plainPassword: plainPassword) else {
            result.success = false
            result.message = "构建登录请求地址失败"
            return result
        }

        do {
            let (data, _) = try await fetchDirect(url: url, timeoutSeconds: config.requestTimeoutSeconds)
            let body = Self.decodeResponse(data)

            let code = Self.extractRegex("\"result\"\\s*:\\s*(\\d+)", from: body)
            let msga = Self.extractRegex("\"msga\"\\s*:\\s*\"([^\"]*)\"", from: body)
            let retCode = Self.extractRegex("\"ret_code\"\\s*:\\s*\"?([^\",}\\s]+)\"?", from: body)

            if code == "1" {
                try? await Task.sleep(nanoseconds: 600_000_000)
                let verify = await checkStatus(config: config)
                result.success = true
                if verify.state == .online {
                    result.message = "校园网登录成功！"
                } else {
                    result.message = "门户已返回登录成功，但状态校验暂未确认，请稍后再检"
                }
                return result
            }

            if code == "0" {
                result.success = false
                result.message = Self.translateReject(msga: msga, retCode: retCode)
                return result
            }

            try? await Task.sleep(nanoseconds: 500_000_000)
            let fallback = await checkStatus(config: config)
            if fallback.state == .online {
                result.success = true
                result.message = "登录成功（状态复核通过）"
            } else {
                result.success = false
                result.message = "门户返回了无法识别的响应，请确认当前连接的是校园网"
            }
            return result
        } catch {
            result.success = false
            result.message = "登录失败：\(error.localizedDescription)"
            return result
        }
    }

    func logout(config: AppConfig) async -> ActionResult {
        var result = ActionResult()
        let baseUrl = Self.buildBaseURL(config.portalHost)
        let logoutPath = Self.normalizePath(config.logoutPath, fallback: "/drcom/logout")
        let op = config.operatorType
        let urlStr = "\(baseUrl)\(logoutPath)?callback=\(Self.encodeQueryValue(config.callback))&jsVersion=\(Self.encodeQueryValue(config.jsVersion))&v=\(Self.encodeQueryValue(op.versionParam))&lang=zh"

        guard let url = URL(string: urlStr) else {
            result.success = false
            result.message = "构建注销请求地址失败"
            return result
        }

        do {
            let (data, _) = try await fetchDirect(url: url, timeoutSeconds: config.requestTimeoutSeconds)
            let body = Self.decodeResponse(data)
            let code = Self.extractRegex("\"result\"\\s*:\\s*(\\d+)", from: body)

            try? await Task.sleep(nanoseconds: 500_000_000)
            let verify = await checkStatus(config: config)

            if verify.state == .offline || code == "1" {
                result.success = true
                result.message = "已成功注销下线"
            } else if verify.state == .unreachable {
                result.success = false
                result.message = "无法连接认证服务器，注销失败"
            } else {
                result.success = false
                result.message = "已发送注销请求，但检测到仍处于在线状态"
            }
            return result
        } catch {
            result.success = false
            result.message = "注销失败：\(error.localizedDescription)"
            return result
        }
    }

    private static func translateReject(msga: String, retCode: String) -> String {
        let m = msga.trimmingCharacters(in: .whitespacesAndNewlines)
        let lower = m.lowercased()
        if lower.contains("ldap auth error") || lower.contains("password") {
            return "登录被拒绝：账号或密码错误（\(m)）"
        }
        if lower.contains("userid error") {
            return "登录被拒绝：账号不存在或运营商选择不对，请尝试切换运营商"
        }
        if lower.contains("bind") {
            return "登录被拒绝：账号绑定限制（\(m)）"
        }
        if lower.contains("online") || lower.contains("limit") {
            return "登录被拒绝：同时在线设备数已达上限，请先下线其他设备"
        }
        if lower.contains("fee") || lower.contains("balance") {
            return "登录被拒绝：校园网余额不足或已欠费停机"
        }
        if !m.isEmpty {
            return "登录被拒绝：\(m)"
        }
        if retCode == "2" {
            return "登录被拒绝：该设备或 IP 已在线"
        }
        if !retCode.isEmpty {
            return "登录被拒绝（错误码：\(retCode)），请检查账号、密码或运营商设置"
        }
        return "登录被拒绝，请检查账号、密码及所选运营商是否正确"
    }
}
