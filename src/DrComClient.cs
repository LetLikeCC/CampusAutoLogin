using System;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace CampusAutoLogin
{
    public enum PortalState
    {
        Unknown,
        Online,
        Offline,
        Unreachable
    }

    public class StatusResult
    {
        public PortalState State { get; set; }
        public string Account { get; set; }
        public string ClientIp { get; set; }
        public string Message { get; set; }
    }

    public class ActionResult
    {
        public bool Success { get; set; }
        public bool AlreadyInTargetState { get; set; }
        public string Message { get; set; }
    }

    public class DrComClient
    {
        private static readonly Regex ResultRegex = new Regex("\"result\"\\s*:\\s*(\\d+)", RegexOptions.Compiled);
        private static readonly Regex MsgaRegex = new Regex("\"msga\"\\s*:\\s*\"([^\"]*)\"", RegexOptions.Compiled);
        private static readonly Regex RetCodeRegex = new Regex("\"ret_code\"\\s*:\\s*\"?([^\",}\\s]+)\"?", RegexOptions.Compiled);
        private static readonly Regex UidRegex = new Regex("\"uid\"\\s*:\\s*\"([^\"]*)\"", RegexOptions.Compiled);
        private static readonly Regex V46IpRegex = new Regex("\"v46ip\"\\s*:\\s*\"([^\"]*)\"", RegexOptions.Compiled);
        private static readonly Regex V4IpRegex = new Regex("\"v4ip\"\\s*:\\s*\"([^\"]*)\"", RegexOptions.Compiled);

        private HttpClient CreateHttpClient(int timeoutSeconds)
        {
            // 显式关闭系统代理，避免开启梯子/系统代理时连不上内网认证地址 10.1.2.3
            HttpClientHandler handler = new HttpClientHandler();
            handler.UseProxy = false;
            handler.Proxy = null;
            handler.AllowAutoRedirect = false;

            HttpClient client = new HttpClient(handler, true);
            client.Timeout = TimeSpan.FromSeconds(timeoutSeconds < 3 ? 3 : timeoutSeconds);
            client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) CampusAutoLogin/1.0");
            return client;
        }

        private static string BuildBaseUrl(string host)
        {
            string h = (host ?? "").Trim();
            if (h.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                h.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                return h.TrimEnd('/');
            }
            return "http://" + h.TrimEnd('/');
        }

        private static string NormalizePath(string path, string fallback)
        {
            string p = (path ?? "").Trim();
            if (string.IsNullOrEmpty(p)) p = fallback;
            if (!p.StartsWith("/")) p = "/" + p;
            return p;
        }

        private static string DecodeResponseBytes(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0) return "";
            // Dr.COM 门户响应可能是 UTF-8 或 GBK/GB2312；先按 UTF-8 解，若出现替换符再回退 GB18030/GBK
            string utf8 = Encoding.UTF8.GetString(bytes);
            if (utf8.IndexOf('\uFFFD') >= 0)
            {
                try
                {
                    Encoding gbk = Encoding.GetEncoding(936);
                    return gbk.GetString(bytes);
                }
                catch
                {
                    return utf8;
                }
            }
            return utf8;
        }

        public async Task<StatusResult> CheckStatusAsync(AppConfig config, CancellationToken ct)
        {
            StatusResult res = new StatusResult();
            res.State = PortalState.Unknown;
            res.Account = "";
            res.ClientIp = "";

            string baseUrl = BuildBaseUrl(config.PortalHost);
            string statusPath = NormalizePath(config.StatusPath, "/drcom/chkstatus");
            string url = string.Format("{0}{1}?callback={2}&_={3}",
                baseUrl,
                statusPath,
                Uri.EscapeDataString(config.Callback ?? "dr1003"),
                DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());

            Exception caughtEx = null;
            try
            {
                using (HttpClient client = CreateHttpClient(config.RequestTimeoutSeconds))
                {
                    HttpResponseMessage response = await client.GetAsync(url, ct).ConfigureAwait(false);
                    byte[] raw = await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                    string body = DecodeResponseBytes(raw);

                    string resultCode = ExtractGroup(ResultRegex, body);
                    res.Account = ExtractGroup(UidRegex, body);
                    res.ClientIp = ExtractGroup(V46IpRegex, body);
                    if (string.IsNullOrEmpty(res.ClientIp))
                    {
                        res.ClientIp = ExtractGroup(V4IpRegex, body);
                    }

                    if (resultCode == "1")
                    {
                        res.State = PortalState.Online;
                        res.Message = "校园网已在线";
                        return res;
                    }
                    if (resultCode == "0")
                    {
                        res.State = PortalState.Offline;
                        res.Message = "校园网未登录";
                        return res;
                    }

                    // 门户返回了非标准格式，再用 204 探测兜底判断
                    bool internetOk = await CheckCaptive204Async(config.RequestTimeoutSeconds, ct).ConfigureAwait(false);
                    if (internetOk)
                    {
                        res.State = PortalState.Online;
                        res.Message = "网络已连通（外网 204 检测通过）";
                    }
                    else
                    {
                        res.State = PortalState.Offline;
                        res.Message = "门户返回未认证状态";
                    }
                    return res;
                }
            }
            catch (OperationCanceledException)
            {
                res.State = PortalState.Unreachable;
                res.Message = "连接认证服务器超时，请检查是否已连接校园网";
                return res;
            }
            catch (Exception ex)
            {
                caughtEx = ex;
            }

            // 连不上内网门户时，再探测一次外网 204，区分“连着其他 Wi-Fi/热点”与“断网”
            bool fallbackOnline = await CheckCaptive204Async(Math.Min(config.RequestTimeoutSeconds, 4), ct).ConfigureAwait(false);
            if (fallbackOnline)
            {
                res.State = PortalState.Online;
                res.Message = "无法访问校园网门户，但当前外网畅通（可能正在使用其他网络）";
            }
            else
            {
                res.State = PortalState.Unreachable;
                res.Message = "无法连接校园网门户：" + SimplifyError(caughtEx);
            }
            return res;
        }

        private async Task<bool> CheckCaptive204Async(int timeoutSeconds, CancellationToken ct)
        {
            string[] probes = new string[]
            {
                "http://connect.rom.miui.com/generate_204",
                "http://www.msftconnecttest.com/connecttest.txt"
            };
            using (HttpClient client = CreateHttpClient(timeoutSeconds))
            {
                for (int i = 0; i < probes.Length; i++)
                {
                    try
                    {
                        HttpResponseMessage resp = await client.GetAsync(probes[i], ct).ConfigureAwait(false);
                        if (i == 0 && resp.StatusCode == HttpStatusCode.NoContent)
                        {
                            return true;
                        }
                        if (i == 1 && resp.StatusCode == HttpStatusCode.OK)
                        {
                            string text = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                            if (text != null && text.IndexOf("Microsoft Connect Test", StringComparison.Ordinal) >= 0)
                            {
                                return true;
                            }
                        }
                    }
                    catch
                    {
                        // 尝试下一个探针
                    }
                }
            }
            return false;
        }

        public async Task<ActionResult> LoginAsync(AppConfig config, string plainPassword, bool skipPreCheck, CancellationToken ct)
        {
            ActionResult result = new ActionResult();
            string loginUser = config.EffectiveUsername;
            if (string.IsNullOrWhiteSpace(loginUser) || string.IsNullOrEmpty(plainPassword))
            {
                result.Success = false;
                result.Message = "请先填写学号/账号和密码";
                return result;
            }

            if (!skipPreCheck)
            {
                StatusResult pre = await CheckStatusAsync(config, ct).ConfigureAwait(false);
                if (pre.State == PortalState.Online)
                {
                    result.Success = true;
                    result.AlreadyInTargetState = true;
                    result.Message = "当前已在线，无需重复登录";
                    return result;
                }
            }

            string url = BuildLoginUrl(config, loginUser, plainPassword);

            try
            {
                using (HttpClient client = CreateHttpClient(config.RequestTimeoutSeconds))
                {
                    HttpResponseMessage response = await client.GetAsync(url, ct).ConfigureAwait(false);
                    byte[] raw = await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                    string body = DecodeResponseBytes(raw);

                    string code = ExtractGroup(ResultRegex, body);
                    string msga = ExtractGroup(MsgaRegex, body);
                    string retCode = ExtractGroup(RetCodeRegex, body);

                    if (code == "1")
                    {
                        await Task.Delay(600, ct).ConfigureAwait(false);
                        StatusResult verify = await CheckStatusAsync(config, ct).ConfigureAwait(false);
                        if (verify.State == PortalState.Online)
                        {
                            result.Success = true;
                            result.Message = "校园网登录成功！";
                        }
                        else
                        {
                            result.Success = true;
                            result.Message = "门户已返回登录成功，但状态校验暂未确认，请稍后再检";
                        }
                        return result;
                    }

                    if (code == "0")
                    {
                        result.Success = false;
                        result.Message = TranslateDrComReject(msga, retCode);
                        return result;
                    }

                    // 某些特殊版本不返回 JSONP result，做一次状态复核
                    await Task.Delay(500, ct).ConfigureAwait(false);
                    StatusResult fallbackCheck = await CheckStatusAsync(config, ct).ConfigureAwait(false);
                    if (fallbackCheck.State == PortalState.Online)
                    {
                        result.Success = true;
                        result.Message = "登录成功（状态复核通过）";
                    }
                    else
                    {
                        result.Success = false;
                        result.Message = "门户返回了无法识别的响应，请确认当前连接的是校园网";
                    }
                    return result;
                }
            }
            catch (OperationCanceledException)
            {
                result.Success = false;
                result.Message = "登录请求超时，请确认网线或校园网 Wi-Fi 已连接";
                return result;
            }
            catch (Exception ex)
            {
                result.Success = false;
                result.Message = "登录失败：" + SimplifyError(ex);
                return result;
            }
        }

        public async Task<ActionResult> LogoutAsync(AppConfig config, CancellationToken ct)
        {
            ActionResult result = new ActionResult();
            string baseUrl = BuildBaseUrl(config.PortalHost);
            string logoutPath = NormalizePath(config.LogoutPath, "/drcom/logout");
            string url = string.Format("{0}{1}?callback={2}&jsVersion={3}&v={4}&lang=zh",
                baseUrl,
                logoutPath,
                Uri.EscapeDataString(config.Callback ?? "dr1003"),
                Uri.EscapeDataString(config.JsVersion ?? "4.2.1"),
                Uri.EscapeDataString(config.Version ?? "4822"));

            try
            {
                using (HttpClient client = CreateHttpClient(config.RequestTimeoutSeconds))
                {
                    HttpResponseMessage response = await client.GetAsync(url, ct).ConfigureAwait(false);
                    byte[] raw = await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                    string body = DecodeResponseBytes(raw);
                    string code = ExtractGroup(ResultRegex, body);

                    await Task.Delay(500, ct).ConfigureAwait(false);
                    StatusResult verify = await CheckStatusAsync(config, ct).ConfigureAwait(false);

                    if (verify.State == PortalState.Offline || code == "1")
                    {
                        result.Success = true;
                        result.Message = "已成功注销下线";
                    }
                    else if (verify.State == PortalState.Unreachable)
                    {
                        result.Success = false;
                        result.Message = "无法连接认证服务器，注销失败";
                    }
                    else
                    {
                        result.Success = false;
                        result.Message = "已发送注销请求，但检测到仍处于在线状态";
                    }
                    return result;
                }
            }
            catch (OperationCanceledException)
            {
                result.Success = false;
                result.Message = "注销请求超时，请检查校园网连接";
                return result;
            }
            catch (Exception ex)
            {
                result.Success = false;
                result.Message = "注销失败：" + SimplifyError(ex);
                return result;
            }
        }

        public static string BuildLoginUrl(AppConfig config, string loginUser, string plainPassword)
        {
            string baseUrl = BuildBaseUrl(config.PortalHost);
            string loginPath = NormalizePath(config.LoginPath, "/drcom/login");

            StringBuilder sb = new StringBuilder();
            sb.Append(baseUrl);
            sb.Append(loginPath);
            sb.Append("?callback=").Append(Uri.EscapeDataString(config.Callback ?? "dr1003"));
            sb.Append("&DDDDD=").Append(Uri.EscapeDataString(loginUser ?? ""));
            sb.Append("&upass=").Append(Uri.EscapeDataString(plainPassword ?? ""));
            sb.Append("&0MKKey=").Append(Uri.EscapeDataString(config.MkKey ?? "123456"));
            sb.Append("&R1=").Append(Uri.EscapeDataString(config.R1 ?? "0"));
            sb.Append("&R2=").Append(Uri.EscapeDataString(config.R2 ?? ""));
            sb.Append("&R3=").Append(Uri.EscapeDataString(config.R3 ?? "2"));
            sb.Append("&R6=").Append(Uri.EscapeDataString(config.R6 ?? "0"));
            sb.Append("&para=").Append(Uri.EscapeDataString(config.Para ?? "00"));
            sb.Append("&v6ip=").Append(Uri.EscapeDataString(config.V6Ip ?? ""));
            sb.Append("&terminal_type=").Append(Uri.EscapeDataString(config.TerminalType ?? "1"));
            sb.Append("&lang=").Append(Uri.EscapeDataString(config.Lang ?? "zh-cn"));
            sb.Append("&jsVersion=").Append(Uri.EscapeDataString(config.JsVersion ?? "4.2.1"));
            sb.Append("&v=").Append(Uri.EscapeDataString(config.Version ?? "4822"));
            sb.Append("&lang=zh");
            return sb.ToString();
        }

        private static string ExtractGroup(Regex regex, string input)
        {
            if (string.IsNullOrEmpty(input)) return "";
            Match m = regex.Match(input);
            return m.Success ? m.Groups[1].Value : "";
        }

        private static string TranslateDrComReject(string msga, string retCode)
        {
            string m = (msga ?? "").Trim();
            if (m.IndexOf("ldap auth error", StringComparison.OrdinalIgnoreCase) >= 0 ||
                m.IndexOf("password", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "登录被拒绝：账号或密码错误（" + m + "）";
            }
            if (m.IndexOf("userid error", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "登录被拒绝：账号不存在或运营商选择不对，请尝试切换运营商";
            }
            if (m.IndexOf("bind", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "登录被拒绝：账号绑定限制（" + m + "）";
            }
            if (m.IndexOf("online", StringComparison.OrdinalIgnoreCase) >= 0 ||
                m.IndexOf("limit", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "登录被拒绝：同时在线设备数已达上限，请先下线其他设备";
            }
            if (m.IndexOf("fee", StringComparison.OrdinalIgnoreCase) >= 0 ||
                m.IndexOf("balance", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "登录被拒绝：校园网余额不足或已欠费停机";
            }
            if (!string.IsNullOrEmpty(m))
            {
                return "登录被拒绝：" + m;
            }
            if (retCode == "2")
            {
                return "登录被拒绝：该设备或 IP 已在线";
            }
            if (!string.IsNullOrEmpty(retCode))
            {
                return "登录被拒绝（错误码：" + retCode + "），请检查账号、密码或运营商设置";
            }
            return "登录被拒绝，请检查账号、密码及所选运营商是否正确";
        }

        private static string SimplifyError(Exception ex)
        {
            Exception cur = ex;
            while (cur.InnerException != null)
            {
                cur = cur.InnerException;
            }
            return cur.Message;
        }
    }
}
