using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Serialization;
using Microsoft.Win32;

namespace CampusAutoLogin
{
    public class AppConfig
    {
        // 基本账号配置（默认留空，不在代码中硬编码任何真实凭据）
        public string Username { get; set; }
        public string EncryptedPassword { get; set; }
        public bool RememberPassword { get; set; }

        // 运营商选择：campus / telecom / mobile / unicom / broadnet
        public string OperatorKey { get; set; }

        // 功能开关
        public bool AutoLoginOnStartOrNetwork { get; set; }
        public bool AutoReconnect { get; set; }
        public bool ScheduledLoginEnabled { get; set; }
        public int ScheduledHour { get; set; }
        public int ScheduledMinute { get; set; }
        public bool StartWithWindows { get; set; }
        public bool MinimizeToTrayOnClose { get; set; }

        // 门户与 Dr.COM 协议配置（固定面向 10.1.2.3）
        public string PortalHost { get; set; }
        public string LoginPath { get; set; }
        public string StatusPath { get; set; }
        public string LogoutPath { get; set; }
        public string UserSuffix { get; set; }
        public string Callback { get; set; }
        public string MkKey { get; set; }
        public string R1 { get; set; }
        public string R2 { get; set; }
        public string R3 { get; set; }
        public string R6 { get; set; }
        public string Para { get; set; }
        public string V6Ip { get; set; }
        public string TerminalType { get; set; }
        public string Lang { get; set; }
        public string JsVersion { get; set; }
        public string Version { get; set; }

        // 保活与超时
        public int CheckIntervalSeconds { get; set; }
        public int RequestTimeoutSeconds { get; set; }

        public AppConfig()
        {
            Username = "";
            EncryptedPassword = "";
            RememberPassword = true;
            OperatorKey = "mobile";

            AutoLoginOnStartOrNetwork = true;
            AutoReconnect = true;
            ScheduledLoginEnabled = false;
            ScheduledHour = 6;
            ScheduledMinute = 30;
            StartWithWindows = false;
            MinimizeToTrayOnClose = true;

            PortalHost = "10.1.2.3";
            LoginPath = "/drcom/login";
            StatusPath = "/drcom/chkstatus";
            LogoutPath = "/drcom/logout";
            UserSuffix = "";
            Callback = "dr1003";
            MkKey = "123456";
            R1 = "0";
            R2 = "";
            R3 = "2";
            R6 = "0";
            Para = "00";
            V6Ip = "";
            TerminalType = "1";
            Lang = "zh-cn";
            JsVersion = "4.2.1";
            Version = "4822";

            CheckIntervalSeconds = 60;
            RequestTimeoutSeconds = 8;
        }

        public void ApplyOperator(string operatorKey)
        {
            if (string.IsNullOrWhiteSpace(operatorKey))
            {
                operatorKey = "mobile";
            }

            OperatorKey = operatorKey;
            R1 = "0";
            R2 = "";
            Para = "00";
            JsVersion = "4.2.1";

            if (operatorKey == "campus")
            {
                R3 = "0";
                R6 = "1";
                TerminalType = "2";
                Version = "1224";
            }
            else if (operatorKey == "telecom")
            {
                R3 = "1";
                R6 = "0";
                TerminalType = "1";
                Version = "4822";
            }
            else if (operatorKey == "mobile")
            {
                R3 = "2";
                R6 = "0";
                TerminalType = "1";
                Version = "4822";
            }
            else if (operatorKey == "unicom")
            {
                R3 = "3";
                R6 = "0";
                TerminalType = "1";
                Version = "4822";
            }
            else if (operatorKey == "broadnet")
            {
                R3 = "4";
                R6 = "0";
                TerminalType = "1";
                Version = "6780";
            }
            else
            {
                OperatorKey = "mobile";
                R3 = "2";
                R6 = "0";
                TerminalType = "1";
                Version = "4822";
            }
        }

        public static string GetOperatorDisplayName(string operatorKey)
        {
            if (operatorKey == "campus") return "校园网";
            if (operatorKey == "telecom") return "中国电信";
            if (operatorKey == "mobile") return "中国移动";
            if (operatorKey == "unicom") return "中国联通";
            if (operatorKey == "broadnet") return "中国广电";
            return "中国移动";
        }

        [XmlIgnore]
        public string EffectiveUsername
        {
            get
            {
                string user = (Username ?? "").Trim();
                string suffix = (UserSuffix ?? "").Trim();
                return user + suffix;
            }
        }

        public bool HasSavedCredentials()
        {
            return !string.IsNullOrWhiteSpace(Username) && !string.IsNullOrEmpty(GetPlainPassword());
        }

        public string GetMaskedUsername()
        {
            string u = (Username ?? "").Trim();
            if (u.Length <= 4) return u;
            if (u.Length <= 7) return u.Substring(0, 2) + "***" + u.Substring(u.Length - 2);
            return u.Substring(0, 4) + "****" + u.Substring(u.Length - 2);
        }

        public void SetPlainPassword(string plainPassword)
        {
            if (string.IsNullOrEmpty(plainPassword) || !RememberPassword)
            {
                EncryptedPassword = "";
                return;
            }
            byte[] data = Encoding.UTF8.GetBytes(plainPassword);
            byte[] protectedBytes = ProtectedData.Protect(data, GetEntropy(), DataProtectionScope.CurrentUser);
            EncryptedPassword = Convert.ToBase64String(protectedBytes);
        }

        public string GetPlainPassword()
        {
            if (string.IsNullOrEmpty(EncryptedPassword))
            {
                return "";
            }
            try
            {
                byte[] protectedBytes = Convert.FromBase64String(EncryptedPassword);
                byte[] data = ProtectedData.Unprotect(protectedBytes, GetEntropy(), DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(data);
            }
            catch
            {
                return "";
            }
        }

        private static byte[] GetEntropy()
        {
            return Encoding.UTF8.GetBytes("CampusAutoLogin::DPAPI::v1");
        }

        public static string GetConfigPath()
        {
            string dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "CampusAutoLogin");
            if (!Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }
            return Path.Combine(dir, "config.xml");
        }

        public static AppConfig Load()
        {
            string path = GetConfigPath();
            if (!File.Exists(path))
            {
                AppConfig fresh = new AppConfig();
                fresh.StartWithWindows = StartupManager.IsEnabled();
                return fresh;
            }
            try
            {
                XmlSerializer serializer = new XmlSerializer(typeof(AppConfig));
                using (FileStream fs = File.OpenRead(path))
                {
                    AppConfig cfg = (AppConfig)serializer.Deserialize(fs);
                    cfg.Normalize();
                    cfg.StartWithWindows = StartupManager.IsEnabled();
                    return cfg;
                }
            }
            catch
            {
                AppConfig fallback = new AppConfig();
                fallback.StartWithWindows = StartupManager.IsEnabled();
                return fallback;
            }
        }

        public void Normalize()
        {
            if (string.IsNullOrWhiteSpace(PortalHost)) PortalHost = "10.1.2.3";
            if (string.IsNullOrWhiteSpace(LoginPath)) LoginPath = "/drcom/login";
            if (string.IsNullOrWhiteSpace(StatusPath)) StatusPath = "/drcom/chkstatus";
            if (string.IsNullOrWhiteSpace(LogoutPath)) LogoutPath = "/drcom/logout";
            if (string.IsNullOrWhiteSpace(Callback)) Callback = "dr1003";
            if (string.IsNullOrWhiteSpace(MkKey)) MkKey = "123456";
            if (string.IsNullOrWhiteSpace(Lang)) Lang = "zh-cn";
            if (string.IsNullOrWhiteSpace(JsVersion)) JsVersion = "4.2.1";
            if (CheckIntervalSeconds < 15) CheckIntervalSeconds = 15;
            if (CheckIntervalSeconds > 3600) CheckIntervalSeconds = 3600;
            if (RequestTimeoutSeconds < 3) RequestTimeoutSeconds = 3;
            if (RequestTimeoutSeconds > 30) RequestTimeoutSeconds = 30;
            if (ScheduledHour < 0 || ScheduledHour > 23) ScheduledHour = 6;
            if (ScheduledMinute < 0 || ScheduledMinute > 59) ScheduledMinute = 30;
            ApplyOperator(OperatorKey);
        }

        public void Save()
        {
            Normalize();
            string path = GetConfigPath();
            string tmpPath = path + ".tmp";
            XmlSerializer serializer = new XmlSerializer(typeof(AppConfig));
            using (FileStream fs = File.Create(tmpPath))
            {
                serializer.Serialize(fs, this);
            }
            if (File.Exists(path))
            {
                File.Delete(path);
            }
            File.Move(tmpPath, path);
        }
    }

    public static class StartupManager
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "CampusAutoLogin";

        public static bool IsEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
                {
                    if (key == null) return false;
                    object val = key.GetValue(ValueName);
                    return val != null && !string.IsNullOrWhiteSpace(val.ToString());
                }
            }
            catch
            {
                return false;
            }
        }

        public static bool SetEnabled(bool enable, string exePath, out string error)
        {
            error = "";
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
                {
                    if (key == null)
                    {
                        error = "无法打开当前用户的启动项注册表键";
                        return false;
                    }
                    if (enable)
                    {
                        string command = string.Format("\"{0}\" --silent", exePath);
                        key.SetValue(ValueName, command);
                    }
                    else
                    {
                        if (key.GetValue(ValueName) != null)
                        {
                            key.DeleteValue(ValueName, false);
                        }
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }
    }
}
