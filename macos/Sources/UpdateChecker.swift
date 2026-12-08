import Foundation

struct UpdateCheckResult {
    var success: Bool = false
    var hasUpdate: Bool = false
    var latestVersion: String = ""
    var releaseUrl: String = AppInfo.releasesUrl
    var message: String = ""
}

enum UpdateChecker {
    static func checkLatest() async -> UpdateCheckResult {
        return await checkFromApi(apiUrl: AppInfo.latestReleaseApi, currentVersion: AppInfo.currentVersion)
    }

    static func checkFromApi(apiUrl: String, currentVersion: String) async -> UpdateCheckResult {
        var res = UpdateCheckResult()
        guard let url = URL(string: apiUrl) else {
            res.message = "更新接口地址无效"
            return res
        }

        // 访问 GitHub 时保留系统代理，方便开启代理的同学正常检查更新
        let cfg = URLSessionConfiguration.ephemeral
        cfg.timeoutIntervalForRequest = 10
        cfg.timeoutIntervalForResource = 12
        let session = URLSession(configuration: cfg)
        defer { session.finishTasksAndInvalidate() }

        var req = URLRequest(url: url)
        req.httpMethod = "GET"
        req.setValue("\(AppInfo.englishName)/\(currentVersion)", forHTTPHeaderField: "User-Agent")
        req.setValue("application/vnd.github+json", forHTTPHeaderField: "Accept")

        do {
            let (data, response) = try await session.data(for: req)
            if let http = response as? HTTPURLResponse, !(200...299).contains(http.statusCode) {
                res.success = false
                res.message = "检查更新失败（HTTP \(http.statusCode)），可稍后重试或直接打开 GitHub 页面查看。"
                return res
            }
            let json = String(decoding: data, as: UTF8.self)
            return parseReleaseJson(json, currentVersion: currentVersion)
        } catch {
            res.success = false
            res.message = "无法连接 GitHub 检查更新：\(error.localizedDescription)"
            return res
        }
    }

    static func parseReleaseJson(_ json: String, currentVersion: String) -> UpdateCheckResult {
        var res = UpdateCheckResult()
        guard let data = json.data(using: .utf8),
              let obj = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
              let tagRaw = obj["tag_name"] as? String,
              !tagRaw.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty else {
            res.success = false
            res.message = "未找到已发布的版本信息。"
            return res
        }

        let latestTag = tagRaw.trimmingCharacters(in: .whitespacesAndNewlines)
        if let htmlUrl = obj["html_url"] as? String, !htmlUrl.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty {
            res.releaseUrl = htmlUrl.trimmingCharacters(in: .whitespacesAndNewlines)
        }

        res.success = true
        res.latestVersion = latestTag
        res.hasUpdate = isNewerVersion(candidate: latestTag, current: currentVersion)
        let normCurrent = normalizeVersion(currentVersion)
        if res.hasUpdate {
            res.message = "发现新版本 \(latestTag)（当前版本 v\(normCurrent)）"
        } else {
            res.message = "当前已是最新版本（v\(normCurrent)）"
        }
        return res
    }

    static func isNewerVersion(candidate: String, current: String) -> Bool {
        let a = parseComponents(candidate)
        let b = parseComponents(current)
        if !a.isEmpty && !b.isEmpty {
            let count = max(a.count, b.count)
            for i in 0..<count {
                let va = i < a.count ? a[i] : 0
                let vb = i < b.count ? b[i] : 0
                if va != vb {
                    return va > vb
                }
            }
            return false
        }
        return normalizeVersion(candidate).caseInsensitiveCompare(normalizeVersion(current)) != .orderedSame
    }

    private static func normalizeVersion(_ raw: String) -> String {
        var s = raw.trimmingCharacters(in: .whitespacesAndNewlines)
        if s.lowercased().hasPrefix("v") {
            s.removeFirst()
        }
        if let dash = s.firstIndex(of: "-") {
            s = String(s[..<dash])
        }
        return s
    }

    private static func parseComponents(_ raw: String) -> [Int] {
        let s = normalizeVersion(raw)
        let parts = s.split(separator: ".")
        var nums: [Int] = []
        for p in parts {
            guard let n = Int(p) else { return [] }
            nums.append(n)
        }
        return nums
    }
}
