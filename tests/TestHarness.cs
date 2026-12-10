using System;
using System.Threading;
using System.Threading.Tasks;

namespace CampusAutoLogin
{
    internal static class TestHarness
    {
        private static void Assert(bool cond, string msg)
        {
            if (!cond)
            {
                throw new Exception("ASSERTION FAILED: " + msg);
            }
        }

        private static int Main(string[] args)
        {
            if (args.Length < 1)
            {
                Console.Error.WriteLine("Usage: TestHarness.exe <portal_host_with_port>");
                return 2;
            }
            string host = args[0];
            try
            {
                RunTestsAsync(host).GetAwaiter().GetResult();
                Console.WriteLine("ALL_TESTS_PASSED");
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex.ToString());
                return 1;
            }
        }

        private static async Task RunTestsAsync(string host)
        {
            // 1. 测试 DPAPI 加密与脱敏展示
            AppConfig cfg = new AppConfig();
            Assert(!cfg.HasSavedCredentials(), "Fresh config should have no saved credentials");

            cfg.Username = "2025000001";
            cfg.RememberPassword = true;
            string specialPwd = "a&b=c#d%e+123";
            cfg.SetPlainPassword(specialPwd);
            Assert(cfg.HasSavedCredentials(), "Config should report saved credentials");
            Assert(cfg.GetMaskedUsername() == "2025****01", "Masked username mismatch: " + cfg.GetMaskedUsername());
            Assert(cfg.EncryptedPassword.IndexOf("a&b", StringComparison.Ordinal) < 0, "EncryptedPassword must not contain plaintext");
            Assert(cfg.GetPlainPassword() == specialPwd, "DPAPI roundtrip failed");

            // 2. 测试五个运营商参数映射
            cfg.ApplyOperator("campus");
            Assert(cfg.R3 == "0" && cfg.R6 == "1" && cfg.TerminalType == "2", "campus profile mismatch");
            cfg.ApplyOperator("telecom");
            Assert(cfg.R3 == "1" && cfg.R6 == "0" && cfg.TerminalType == "1", "telecom profile mismatch");
            cfg.ApplyOperator("unicom");
            Assert(cfg.R3 == "2" && cfg.R6 == "0" && cfg.TerminalType == "1", "unicom profile mismatch");
            cfg.ApplyOperator("mobile");
            Assert(cfg.R3 == "3" && cfg.R6 == "0" && cfg.TerminalType == "1", "mobile profile mismatch");
            cfg.ApplyOperator("broadnet");
            Assert(cfg.R3 == "4" && cfg.R6 == "0" && cfg.TerminalType == "1" && cfg.Version == "6780", "broadnet profile mismatch");

            // 3. 测试模拟 Dr.COM 门户全流程（以 unicom R3=2 为例）
            cfg.ApplyOperator("unicom");
            cfg.PortalHost = host;
            cfg.RequestTimeoutSeconds = 5;

            DrComClient client = new DrComClient();

            StatusResult st0 = await client.CheckStatusAsync(cfg, CancellationToken.None);
            Assert(st0.State == PortalState.Offline, "Initial state should be Offline, got " + st0.State + " (" + st0.Message + ")");

            ActionResult bad = await client.LoginAsync(cfg, "wrong_pwd", false, CancellationToken.None);
            Assert(!bad.Success, "Wrong password should fail");
            Assert(bad.Message.IndexOf("密码错误", StringComparison.Ordinal) >= 0, "Expected friendly password error, got: " + bad.Message);

            ActionResult good = await client.LoginAsync(cfg, specialPwd, false, CancellationToken.None);
            Assert(good.Success, "Valid login should succeed, got: " + good.Message);

            StatusResult st1 = await client.CheckStatusAsync(cfg, CancellationToken.None);
            Assert(st1.State == PortalState.Online, "State after login should be Online");
            Assert(st1.Account == "2025000001", "Account should match mock response");
            Assert(st1.ClientIp == "10.10.20.30", "ClientIp should match mock response");

            ActionResult dup = await client.LoginAsync(cfg, specialPwd, false, CancellationToken.None);
            Assert(dup.Success && dup.AlreadyInTargetState, "Second login should detect already online");

            ActionResult logout = await client.LogoutAsync(cfg, CancellationToken.None);
            Assert(logout.Success, "Logout should succeed, got: " + logout.Message);

            StatusResult st2 = await client.CheckStatusAsync(cfg, CancellationToken.None);
            Assert(st2.State == PortalState.Offline, "State after logout should be Offline");

            // 4. 测试版本更新解析与比较逻辑
            Assert(UpdateChecker.IsNewerVersion("v1.2.0", "1.1.1"), "v1.2.0 should be newer than 1.1.1");
            Assert(!UpdateChecker.IsNewerVersion("v1.1.1", "1.1.1"), "v1.1.1 should not be newer than 1.1.1");
            Assert(!UpdateChecker.IsNewerVersion("v1.1.0", "1.1.1"), "v1.1.0 should not be newer than 1.1.1");

            UpdateCheckResult u1 = UpdateChecker.ParseReleaseJson(
                "{\"tag_name\":\"v1.2.0\",\"html_url\":\"https://github.com/LetLikeCC/CampusAutoLogin/releases/tag/v1.2.0\"}",
                "1.1.1");
            Assert(u1.Success && u1.HasUpdate && u1.LatestVersion == "v1.2.0", "Update parse (newer) failed");

            UpdateCheckResult u2 = UpdateChecker.ParseReleaseJson(
                "{\"tag_name\":\"v1.1.1\",\"html_url\":\"https://github.com/LetLikeCC/CampusAutoLogin/releases/tag/v1.1.1\"}",
                "1.1.1");
            Assert(u2.Success && !u2.HasUpdate, "Update parse (same) failed");
        }
    }
}
