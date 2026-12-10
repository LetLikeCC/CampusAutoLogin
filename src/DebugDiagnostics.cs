using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace CampusAutoLogin
{
    public static class DebugLog
    {
        private static readonly object SyncRoot = new object();
        private static readonly Regex PasswordParamRegex = new Regex("([?&]upass=)[^&]*", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static string _logFilePath = "";

        public static bool IsDebugBuild
        {
            get
            {
#if DEBUG_DIAG
                return true;
#else
                return false;
#endif
            }
        }

        public static string LogFilePath
        {
            get
            {
                EnsureInitialized();
                return _logFilePath;
            }
        }

        public static void EnsureInitialized()
        {
#if DEBUG_DIAG
            if (!string.IsNullOrEmpty(_logFilePath)) return;
            lock (SyncRoot)
            {
                if (!string.IsNullOrEmpty(_logFilePath)) return;
                string fileName = "CampusAutoLogin_debug_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".log";
                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                string candidate = Path.Combine(baseDir, fileName);
                try
                {
                    File.WriteAllText(candidate, "", new UTF8Encoding(false));
                    _logFilePath = candidate;
                }
                catch
                {
                    string fallbackDir = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                        "CampusAutoLogin_Logs");
                    try
                    {
                        Directory.CreateDirectory(fallbackDir);
                        _logFilePath = Path.Combine(fallbackDir, fileName);
                        File.WriteAllText(_logFilePath, "", new UTF8Encoding(false));
                    }
                    catch
                    {
                        _logFilePath = Path.Combine(Path.GetTempPath(), fileName);
                        File.WriteAllText(_logFilePath, "", new UTF8Encoding(false));
                    }
                }
                WriteSection("SESSION START");
                WriteLine("AppVersion: v" + AppInfo.CurrentVersion + " (DEBUG_DIAG)");
                WriteLine("OS: " + Environment.OSVersion.VersionString + " (64bit=" + Environment.Is64BitOperatingSystem + ")");
                WriteLine("LogFile: " + _logFilePath);
                WriteNetworkSummary();
            }
#endif
        }

        public static string RedactUrl(string url)
        {
            if (string.IsNullOrEmpty(url)) return "";
            return PasswordParamRegex.Replace(url, "$1***REDACTED***");
        }

        public static void WriteSection(string title)
        {
#if DEBUG_DIAG
            WriteRaw(Environment.NewLine + "==================== " + title + " ====================" + Environment.NewLine);
#endif
        }

        public static void WriteLine(string message)
        {
#if DEBUG_DIAG
            EnsureInitialized();
            string line = string.Format("[{0}] {1}{2}",
                DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff"),
                message ?? "",
                Environment.NewLine);
            WriteRaw(line);
#endif
        }

        public static void WriteBlock(string label, string content)
        {
#if DEBUG_DIAG
            EnsureInitialized();
            StringBuilder sb = new StringBuilder();
            sb.AppendFormat("[{0}] --- {1} (len={2}) ---{3}",
                DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff"),
                label,
                content == null ? 0 : content.Length,
                Environment.NewLine);
            if (!string.IsNullOrEmpty(content))
            {
                sb.AppendLine(content);
            }
            sb.AppendLine("--- END " + label + " ---");
            WriteRaw(sb.ToString());
#endif
        }

        private static void WriteRaw(string text)
        {
#if DEBUG_DIAG
            lock (SyncRoot)
            {
                if (string.IsNullOrEmpty(_logFilePath)) return;
                try
                {
                    File.AppendAllText(_logFilePath, text, new UTF8Encoding(false));
                }
                catch
                {
                    // 日志写入失败不应影响主流程
                }
            }
#endif
        }

        public static void WriteNetworkSummary()
        {
#if DEBUG_DIAG
            try
            {
                IWebProxy sysProxy = WebRequest.GetSystemWebProxy();
                Uri testUri = new Uri("http://10.1.2.3/");
                Uri proxyUri = sysProxy != null ? sysProxy.GetProxy(testUri) : null;
                bool proxyBypassed = sysProxy != null && sysProxy.IsBypassed(testUri);
                WriteLine("SystemProxyForPortal: proxy=" + (proxyUri == null ? "null" : proxyUri.ToString()) + ", bypassed=" + proxyBypassed);

                NetworkInterface[] nics = NetworkInterface.GetAllNetworkInterfaces();
                for (int i = 0; i < nics.Length; i++)
                {
                    NetworkInterface nic = nics[i];
                    if (nic.OperationalStatus != OperationalStatus.Up) continue;
                    if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;

                    IPInterfaceProperties props = nic.GetIPProperties();
                    List<string> ips = new List<string>();
                    foreach (UnicastIPAddressInformation ua in props.UnicastAddresses)
                    {
                        if (ua.Address.AddressFamily == AddressFamily.InterNetwork ||
                            ua.Address.AddressFamily == AddressFamily.InterNetworkV6)
                        {
                            ips.Add(ua.Address.ToString());
                        }
                    }
                    List<string> gws = new List<string>();
                    foreach (GatewayIPAddressInformation gw in props.GatewayAddresses)
                    {
                        gws.Add(gw.Address.ToString());
                    }
                    List<string> dnsList = new List<string>();
                    foreach (IPAddress dns in props.DnsAddresses)
                    {
                        dnsList.Add(dns.ToString());
                    }
                    WriteLine(string.Format("NIC UP: {0} ({1}) | IP=[{2}] | GW=[{3}] | DNS=[{4}]",
                        nic.Name,
                        nic.NetworkInterfaceType,
                        string.Join(", ", ips.ToArray()),
                        string.Join(", ", gws.ToArray()),
                        string.Join(", ", dnsList.ToArray())));
                }
            }
            catch (Exception ex)
            {
                WriteLine("WriteNetworkSummary error: " + ex.Message);
            }
#endif
        }
    }

#if DEBUG_DIAG
    public static class PortalDiagnostics
    {
        private static readonly Regex ScriptSrcRegex = new Regex("<script[^>]+src=[\"']([^\"']+)[\"']", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RefreshUrlRegex = new Regex("url\\s*=\\s*[\"']?([^\"'>\\s]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex KeywordLineRegex = new Regex(
            "(联通|电信|移动|广电|校园网|unicom|telecom|cmcc|mobile|broadnet|ISP_select|R3|R6|DDDDD|drcom/login|0MKKey|terminal_type|@\\w+|<option|<select)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static async Task<string> CollectPortalSnapshotAsync(AppConfig config, CancellationToken ct)
        {
            DebugLog.WriteSection("PORTAL DIAGNOSTICS SNAPSHOT");
            DebugLog.WriteLine(string.Format("CurrentConfig: PortalHost={0}, Operator={1} ({2}), R3={3}, R6={4}, TerminalType={5}, v={6}, UserSuffix='{7}'",
                config.PortalHost,
                config.OperatorKey,
                AppConfig.GetOperatorDisplayName(config.OperatorKey),
                config.R3,
                config.R6,
                config.TerminalType,
                config.Version,
                config.UserSuffix ?? ""));
            DebugLog.WriteNetworkSummary();

            HttpClientHandler handler = new HttpClientHandler();
            handler.UseProxy = false;
            handler.Proxy = null;
            handler.AllowAutoRedirect = false;

            int matchedSnippets = 0;
            int inspectedPages = 0;

            using (HttpClient client = new HttpClient(handler, true))
            {
                client.Timeout = TimeSpan.FromSeconds(Math.Max(config.RequestTimeoutSeconds, 8));
                client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) CampusAutoLogin-Debug/" + AppInfo.CurrentVersion);

                // 1. 探测 captive portal 204（看是否被网关 302 劫持到真实认证页 URL）
                await ProbeUrlAsync(client, "Captive204", "http://connect.rom.miui.com/generate_204", ct).ConfigureAwait(false);

                // 2. 探测 /drcom/chkstatus
                string baseUrl = BuildBaseUrl(config.PortalHost);
                string chkUrl = baseUrl + "/drcom/chkstatus?callback=" + Uri.EscapeDataString(config.Callback ?? "dr1003");
                await ProbeUrlAsync(client, "ChkStatus", chkUrl, ct).ConfigureAwait(false);

                // 3. 抓取门户首页并追踪最多 2 次同源重定向（如 / -> /a79.htm）
                List<string> discoveredScripts = new List<string>();
                string currentUrl = baseUrl + "/";
                for (int hop = 0; hop < 3; hop++)
                {
                    ProbeOutcome outcome = await ProbeUrlAsync(client, "PortalHome_Hop" + hop, currentUrl, ct).ConfigureAwait(false);
                    if (!outcome.Reached) break;
                    inspectedPages++;

                    if (!string.IsNullOrEmpty(outcome.Body))
                    {
                        matchedSnippets += LogInterestingLines("PortalHome_Hop" + hop, outcome.Body);
                        ExtractScriptUrls(currentUrl, outcome.Body, discoveredScripts);
                    }

                    string nextUrl = null;
                    if (!string.IsNullOrEmpty(outcome.RedirectLocation))
                    {
                        nextUrl = ResolveUrl(currentUrl, outcome.RedirectLocation);
                    }
                    else if (!string.IsNullOrEmpty(outcome.Body))
                    {
                        Match m = RefreshUrlRegex.Match(outcome.Body);
                        if (m.Success)
                        {
                            string candidate = ResolveUrl(currentUrl, m.Groups[1].Value);
                            if (!string.Equals(candidate, currentUrl, StringComparison.OrdinalIgnoreCase))
                            {
                                nextUrl = candidate;
                            }
                        }
                    }

                    if (string.IsNullOrEmpty(nextUrl)) break;
                    currentUrl = nextUrl;
                }

                // 4. 抓取门户首页引用的同源 JS 文件（最多 8 个），提取运营商选项与登录拼接逻辑
                int fetchedJs = 0;
                for (int i = 0; i < discoveredScripts.Count && fetchedJs < 8; i++)
                {
                    string jsUrl = discoveredScripts[i];
                    if (!IsSameHost(baseUrl, jsUrl)) continue;
                    fetchedJs++;
                    ProbeOutcome jsOut = await ProbeUrlAsync(client, "PortalJS_" + fetchedJs, jsUrl, ct).ConfigureAwait(false);
                    if (jsOut.Reached && !string.IsNullOrEmpty(jsOut.Body))
                    {
                        matchedSnippets += LogInterestingLines("PortalJS_" + fetchedJs, jsOut.Body);
                    }
                }
            }

            string summary = string.Format("门户诊断采集完成：已检查 {0} 个页面，提取 {1} 处关键配置片段，已写入日志文件。",
                inspectedPages, matchedSnippets);
            DebugLog.WriteLine(summary);
            return summary;
        }

        private class ProbeOutcome
        {
            public bool Reached;
            public int StatusCode;
            public string RedirectLocation;
            public string Body;
        }

        private static async Task<ProbeOutcome> ProbeUrlAsync(HttpClient client, string tag, string url, CancellationToken ct)
        {
            ProbeOutcome result = new ProbeOutcome();
            Stopwatch sw = Stopwatch.StartNew();
            DebugLog.WriteLine(string.Format("[{0}] GET {1}", tag, DebugLog.RedactUrl(url)));
            try
            {
                HttpResponseMessage resp = await client.GetAsync(url, ct).ConfigureAwait(false);
                sw.Stop();
                result.Reached = true;
                result.StatusCode = (int)resp.StatusCode;
                if (resp.Headers.Location != null)
                {
                    result.RedirectLocation = resp.Headers.Location.ToString();
                }

                byte[] raw = await resp.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                string body = DecodeSmart(raw);
                result.Body = body;

                string contentType = resp.Content.Headers.ContentType != null
                    ? resp.Content.Headers.ContentType.ToString()
                    : "";
                DebugLog.WriteLine(string.Format("[{0}] HTTP {1} ({2} ms) Content-Type='{3}' Location='{4}' BodyBytes={5}",
                    tag,
                    result.StatusCode,
                    sw.ElapsedMilliseconds,
                    contentType,
                    result.RedirectLocation ?? "",
                    raw.Length));

                if (tag == "ChkStatus" || tag == "Captive204" || raw.Length <= 4096)
                {
                    DebugLog.WriteBlock(tag + "_RAW", Truncate(body, 4096));
                }
                else
                {
                    DebugLog.WriteBlock(tag + "_HEAD", Truncate(body, 2000));
                }
            }
            catch (Exception ex)
            {
                sw.Stop();
                DebugLog.WriteLine(string.Format("[{0}] ERROR ({1} ms): {2}", tag, sw.ElapsedMilliseconds, ex.ToString()));
            }
            return result;
        }

        private static int LogInterestingLines(string tag, string body)
        {
            if (string.IsNullOrEmpty(body)) return 0;
            string[] lines = body.Replace("\r\n", "\n").Split('\n');
            StringBuilder sb = new StringBuilder();
            int count = 0;
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0) continue;
                if (KeywordLineRegex.IsMatch(line))
                {
                    count++;
                    if (count <= 80)
                    {
                        sb.AppendFormat("L{0}: {1}{2}", i + 1, Truncate(line, 400), Environment.NewLine);
                    }
                }
            }
            if (count > 0)
            {
                DebugLog.WriteBlock(tag + "_KEYWORDS (total=" + count + ")", sb.ToString());
            }
            return count;
        }

        private static void ExtractScriptUrls(string pageUrl, string html, List<string> target)
        {
            MatchCollection matches = ScriptSrcRegex.Matches(html);
            for (int i = 0; i < matches.Count; i++)
            {
                string src = matches[i].Groups[1].Value.Trim();
                string resolved = ResolveUrl(pageUrl, src);
                if (!string.IsNullOrEmpty(resolved) && !target.Contains(resolved))
                {
                    target.Add(resolved);
                }
            }
        }

        private static string ResolveUrl(string baseUrl, string relativeOrAbs)
        {
            Uri baseUri;
            Uri resolved;
            if (Uri.TryCreate(baseUrl, UriKind.Absolute, out baseUri) &&
                Uri.TryCreate(baseUri, relativeOrAbs, out resolved))
            {
                return resolved.ToString();
            }
            return "";
        }

        private static bool IsSameHost(string baseUrl, string candidateUrl)
        {
            Uri u1, u2;
            if (Uri.TryCreate(baseUrl, UriKind.Absolute, out u1) &&
                Uri.TryCreate(candidateUrl, UriKind.Absolute, out u2))
            {
                return string.Equals(u1.Host, u2.Host, StringComparison.OrdinalIgnoreCase);
            }
            return false;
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

        private static string DecodeSmart(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0) return "";
            string utf8 = Encoding.UTF8.GetString(bytes);
            if (utf8.IndexOf('\uFFFD') >= 0)
            {
                try
                {
                    return Encoding.GetEncoding(936).GetString(bytes);
                }
                catch
                {
                    return utf8;
                }
            }
            return utf8;
        }

        private static string Truncate(string s, int maxLen)
        {
            if (string.IsNullOrEmpty(s) || s.Length <= maxLen) return s ?? "";
            return s.Substring(0, maxLen) + "...(truncated)";
        }
    }
#endif
}
