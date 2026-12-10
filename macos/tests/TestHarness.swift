import Foundation

@main
struct TestRunner {
    static func assertTrue(_ cond: Bool, _ msg: String) {
        if !cond {
            fputs("ASSERTION FAILED: \(msg)\n", stderr)
            exit(1)
        }
    }

    static func main() async {
        guard CommandLine.arguments.count >= 2 else {
            fputs("Usage: TestHarness <portal_host_with_port>\n", stderr)
            exit(2)
        }

        let host = CommandLine.arguments[1]

        // 1. 测试配置脱敏与五个运营商参数
        var cfg = AppConfig()
        cfg.username = "2025000001"
        assertTrue(cfg.maskedUsername == "2025****01", "Masked username mismatch: \(cfg.maskedUsername)")

        assertTrue(CampusOperator.campus.r3 == "0" && CampusOperator.campus.r6 == "1" && CampusOperator.campus.terminalType == "2", "campus mismatch")
        assertTrue(CampusOperator.telecom.r3 == "1" && CampusOperator.telecom.r6 == "0" && CampusOperator.telecom.terminalType == "1", "telecom mismatch")
        assertTrue(CampusOperator.unicom.r3 == "2" && CampusOperator.unicom.r6 == "0" && CampusOperator.unicom.terminalType == "1", "unicom mismatch")
        assertTrue(CampusOperator.mobile.r3 == "3" && CampusOperator.mobile.r6 == "0" && CampusOperator.mobile.terminalType == "1", "mobile mismatch")
        assertTrue(CampusOperator.broadnet.r3 == "4" && CampusOperator.broadnet.r6 == "0" && CampusOperator.broadnet.versionParam == "6780", "broadnet mismatch")

        // 2. 测试模拟 Dr.COM 门户全流程（含特殊字符密码 URL 编码）
        cfg.operatorType = .unicom
        cfg.portalHost = host
        cfg.requestTimeoutSeconds = 5

        let client = DrComClient()
        let specialPwd = "a&b=c#d%e+123"

        let st0 = await client.checkStatus(config: cfg)
        assertTrue(st0.state == .offline, "Initial state should be offline, got \(st0.state) (\(st0.message))")

        let bad = await client.login(config: cfg, plainPassword: "wrong_pwd", skipPreCheck: false)
        assertTrue(!bad.success, "Wrong password should fail")
        assertTrue(bad.message.contains("密码错误"), "Expected friendly password error, got: \(bad.message)")

        let good = await client.login(config: cfg, plainPassword: specialPwd, skipPreCheck: false)
        assertTrue(good.success, "Valid login should succeed, got: \(good.message)")

        let st1 = await client.checkStatus(config: cfg)
        assertTrue(st1.state == .online, "State after login should be online")
        assertTrue(st1.account == "2025000001", "Account mismatch")
        assertTrue(st1.clientIp == "10.10.20.30", "ClientIp mismatch")

        let dup = await client.login(config: cfg, plainPassword: specialPwd, skipPreCheck: false)
        assertTrue(dup.success && dup.alreadyInTargetState, "Second login should detect already online")

        let logout = await client.logout(config: cfg)
        assertTrue(logout.success, "Logout should succeed, got: \(logout.message)")

        let st2 = await client.checkStatus(config: cfg)
        assertTrue(st2.state == .offline, "State after logout should be offline")

        // 3. 测试 GitHub Release 版本解析与比较
        assertTrue(UpdateChecker.isNewerVersion(candidate: "v1.2.0", current: "1.1.1"), "v1.2.0 should be newer")
        assertTrue(!UpdateChecker.isNewerVersion(candidate: "v1.1.1", current: "1.1.1"), "v1.1.1 should not be newer")
        assertTrue(!UpdateChecker.isNewerVersion(candidate: "v1.1.0", current: "1.1.1"), "v1.1.0 should not be newer")

        let u1 = UpdateChecker.parseReleaseJson(
            "{\"tag_name\":\"v1.2.0\",\"html_url\":\"https://github.com/LetLikeCC/CampusAutoLogin/releases/tag/v1.2.0\"}",
            currentVersion: "1.1.1"
        )
        assertTrue(u1.success && u1.hasUpdate && u1.latestVersion == "v1.2.0", "Update parse newer failed")

        let u2 = UpdateChecker.parseReleaseJson(
            "{\"tag_name\":\"v1.1.1\",\"html_url\":\"https://github.com/LetLikeCC/CampusAutoLogin/releases/tag/v1.1.1\"}",
            currentVersion: "1.1.1"
        )
        assertTrue(u2.success && !u2.hasUpdate, "Update parse same failed")

        print("ALL_TESTS_PASSED")
    }
}
