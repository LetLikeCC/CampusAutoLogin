using System;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace CampusAutoLogin
{
    public static class AppInfo
    {
        public const string AppName = "校园网自动登录";
        public const string EnglishName = "CampusAutoLogin";
        public const string CurrentVersion = "1.1.0";
        public const string SchoolName = "桂林航天工业学院（GUAT）";
        public const string RepoUrl = "https://github.com/LetLikeCC/CampusAutoLogin";
        public const string ReleasesUrl = "https://github.com/LetLikeCC/CampusAutoLogin/releases";
        public const string LatestReleaseApi = "https://api.github.com/repos/LetLikeCC/CampusAutoLogin/releases/latest";
    }

    public class UpdateCheckResult
    {
        public bool Success { get; set; }
        public bool HasUpdate { get; set; }
        public string LatestVersion { get; set; }
        public string ReleaseUrl { get; set; }
        public string Message { get; set; }
    }

    public static class UpdateChecker
    {
        private static readonly Regex TagRegex = new Regex("\"tag_name\"\\s*:\\s*\"([^\"]+)\"", RegexOptions.Compiled);
        private static readonly Regex HtmlUrlRegex = new Regex("\"html_url\"\\s*:\\s*\"([^\"]+)\"", RegexOptions.Compiled);

        public static async Task<UpdateCheckResult> CheckLatestAsync(CancellationToken ct)
        {
            return await CheckFromApiAsync(AppInfo.LatestReleaseApi, AppInfo.CurrentVersion, ct).ConfigureAwait(false);
        }

        public static async Task<UpdateCheckResult> CheckFromApiAsync(string apiUrl, string currentVersion, CancellationToken ct)
        {
            UpdateCheckResult res = new UpdateCheckResult();
            res.ReleaseUrl = AppInfo.ReleasesUrl;

            try
            {
                // 确保 .NET 4.x 支持 TLS 1.2 访问 GitHub API
                ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;

                // 访问 GitHub 时保留系统代理，方便开启代理的用户正常检查更新
                using (HttpClient client = new HttpClient())
                {
                    client.Timeout = TimeSpan.FromSeconds(10);
                    client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", AppInfo.EnglishName + "/" + currentVersion);
                    client.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "application/vnd.github+json");

                    HttpResponseMessage resp = await client.GetAsync(apiUrl, ct).ConfigureAwait(false);
                    if (!resp.IsSuccessStatusCode)
                    {
                        res.Success = false;
                        res.Message = string.Format("检查更新失败（HTTP {0}），可稍后重试或直接打开 GitHub 页面查看。", (int)resp.StatusCode);
                        return res;
                    }

                    string json = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                    return ParseReleaseJson(json, currentVersion);
                }
            }
            catch (OperationCanceledException)
            {
                res.Success = false;
                res.Message = "检查更新超时，请检查网络连接或代理设置。";
                return res;
            }
            catch (Exception ex)
            {
                Exception cur = ex;
                while (cur.InnerException != null) cur = cur.InnerException;
                res.Success = false;
                res.Message = "无法连接 GitHub 检查更新：" + cur.Message;
                return res;
            }
        }

        public static UpdateCheckResult ParseReleaseJson(string json, string currentVersion)
        {
            UpdateCheckResult res = new UpdateCheckResult();
            res.ReleaseUrl = AppInfo.ReleasesUrl;

            if (string.IsNullOrWhiteSpace(json))
            {
                res.Success = false;
                res.Message = "GitHub 返回内容为空，无法解析版本信息。";
                return res;
            }

            Match tagMatch = TagRegex.Match(json);
            if (!tagMatch.Success)
            {
                res.Success = false;
                res.Message = "未找到已发布的版本信息。";
                return res;
            }

            string latestTag = tagMatch.Groups[1].Value.Trim();
            Match urlMatch = HtmlUrlRegex.Match(json);
            if (urlMatch.Success && !string.IsNullOrWhiteSpace(urlMatch.Groups[1].Value))
            {
                res.ReleaseUrl = urlMatch.Groups[1].Value.Trim();
            }

            res.Success = true;
            res.LatestVersion = latestTag;
            res.HasUpdate = IsNewerVersion(latestTag, currentVersion);
            if (res.HasUpdate)
            {
                res.Message = string.Format("发现新版本 {0}（当前版本 v{1}）", latestTag, NormalizeVersionString(currentVersion));
            }
            else
            {
                res.Message = string.Format("当前已是最新版本（v{0}）", NormalizeVersionString(currentVersion));
            }
            return res;
        }

        public static bool IsNewerVersion(string candidate, string current)
        {
            Version vCand;
            Version vCurr;
            if (TryParseSemVer(candidate, out vCand) && TryParseSemVer(current, out vCurr))
            {
                return vCand > vCurr;
            }
            return !string.Equals(NormalizeVersionString(candidate), NormalizeVersionString(current), StringComparison.OrdinalIgnoreCase);
        }

        private static string NormalizeVersionString(string raw)
        {
            string s = (raw ?? "").Trim();
            if (s.StartsWith("v", StringComparison.OrdinalIgnoreCase))
            {
                s = s.Substring(1);
            }
            int dash = s.IndexOf('-');
            if (dash > 0)
            {
                s = s.Substring(0, dash);
            }
            return s;
        }

        private static bool TryParseSemVer(string raw, out Version parsed)
        {
            string s = NormalizeVersionString(raw);
            return Version.TryParse(s, out parsed);
        }
    }
}
