using System;
using System.Diagnostics;
using System.Drawing;
using System.Net.NetworkInformation;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace CampusAutoLogin
{
    public class MainForm : Form
    {
        private static readonly string[] OperatorKeys = new string[]
        {
            "campus",
            "telecom",
            "mobile",
            "unicom",
            "broadnet"
        };

        private static readonly string[] OperatorNames = new string[]
        {
            "校园网",
            "中国电信",
            "中国移动",
            "中国联通",
            "中国广电"
        };

        private readonly AppConfig _config;
        private readonly DrComClient _client;
        private readonly bool _startSilent;
        private readonly SemaphoreSlim _opLock = new SemaphoreSlim(1, 1);

        // 状态变量
        private bool _isExiting;
        private bool _shownTrayTip;
        private bool _manualLogoutPaused;
        private bool _loadingUi;
        private bool _loginBoxExpanded;
        private float _dpiScale = 1f;
        private DateTime _nextAutoCheckUtc = DateTime.UtcNow.AddSeconds(60);
        private DateTime _networkDebounceTargetUtc = DateTime.MaxValue;
        private int _consecutiveAutoFailures;
        private string _lastScheduleRunDate = "";

        // 顶部状态控件
        private StatusBadge _statusBadge;
        private Label _subStatusLabel;

        // 账号与操作卡片
        private CardPanel _accountCard;
        private Label _lblCredStatus;
        private RoundedButton _btnToggleCred;
        private Panel _credInputPanel;
        private TextBox _txtUsername;
        private TextBox _txtPassword;
        private Button _btnTogglePwd;
        private RoundedButton _btnSaveCred;
        private Panel _operatorAndActionPanel;
        private ComboBox _cmbOperator;
        private RoundedButton _btnLogin;
        private RoundedButton _btnLogout;
        private RoundedButton _btnCheck;

        // 开关卡片控件
        private CardPanel _toggleCard;
        private ToggleSwitch _swAutoLogin;
        private ToggleSwitch _swAutoReconnect;
        private ToggleSwitch _swScheduled;
        private DateTimePicker _dtpScheduleTime;
        private ToggleSwitch _swStartup;

        // 日志区与底部栏
        private CardPanel _logCard;
        private TextBox _txtLog;
        private LinkLabel _lnkClearLog;
        private LinkLabel _lnkHideToTray;
        private Panel _footerPanel;
        private LinkLabel _lnkCheckUpdate;
        private LinkLabel _lnkAbout;
        private bool _checkingUpdate;
#if DEBUG_DIAG
        private CardPanel _debugCard;
        private RoundedButton _btnCollectDiag;
        private RoundedButton _btnOpenLogFile;
        private ComboBox _cmbDebugR3;
        private TextBox _txtDebugSuffix;
#endif

        // 托盘与定时器
        private NotifyIcon _trayIcon;
        private System.Windows.Forms.Timer _heartbeatTimer;
        private Icon _appIcon;
        private Icon _trayIconCurrent;

        public MainForm(bool startSilent)
        {
            _startSilent = startSilent;
            _config = AppConfig.Load();
            _client = new DrComClient();

            SuspendLayout();
            InitializeWindow();
            BuildLayout();
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            ResumeLayout(false);
            PerformLayout();

            using (Graphics g = CreateGraphics())
            {
                _dpiScale = g.DpiX / 96f;
            }

            BindConfigToUi();
            ApplyLoginBoxVisibility(false);
            InitializeTray();
            InitializeTimersAndEvents();

#if DEBUG_DIAG
            DebugLog.EnsureInitialized();
            AppendLog("【调试诊断版】详细日志将自动写入：" + DebugLog.LogFilePath);
            AppendLog("提示：如联通无法登录，请先点“一键采集门户信息”，再试一次“立即登录”，然后点“打开日志文件”把日志发给开发者（密码已自动脱敏）");
#endif
            AppendLog("程序已就绪（当前运营商：" + AppConfig.GetOperatorDisplayName(_config.OperatorKey) + "）");
        }

        private int S(int px)
        {
            return (int)Math.Round(px * _dpiScale);
        }

        private void InitializeWindow()
        {
#if DEBUG_DIAG
            Text = "校园网自动登录 [调试诊断版]";
#else
            Text = "校园网自动登录";
#endif
            Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Regular);
            BackColor = ThemeColors.PageBg;
            ForeColor = ThemeColors.TextPrimary;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(432, 510);

            _appIcon = AppIconFactory.CreateStatusIcon(null);
            Icon = _appIcon;
        }

        private void BuildLayout()
        {
            int margin = 16;
            int contentWidth = ClientSize.Width - margin * 2;
            int y = 14;

            // 1. 顶部标题与状态胶囊
            Label lblTitle = new Label();
            lblTitle.Text = "校园网自动登录";
            lblTitle.Font = new Font("Microsoft YaHei UI", 13.5f, FontStyle.Bold);
            lblTitle.ForeColor = ThemeColors.TextPrimary;
            lblTitle.AutoSize = true;
            lblTitle.Location = new Point(margin, y);
            Controls.Add(lblTitle);

            _statusBadge = new StatusBadge();
            _statusBadge.Size = new Size(106, 26);
            _statusBadge.Location = new Point(ClientSize.Width - margin - _statusBadge.Width, y + 2);
            _statusBadge.SetState("待检测", ThemeColors.InfoBg, ThemeColors.InfoText, ThemeColors.Primary);
            Controls.Add(_statusBadge);

            y += 30;
            _subStatusLabel = new Label();
            _subStatusLabel.Text = "正在准备检测校园网状态...";
            _subStatusLabel.Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Regular);
            _subStatusLabel.ForeColor = ThemeColors.TextSecondary;
            _subStatusLabel.AutoSize = false;
            _subStatusLabel.Size = new Size(contentWidth, 20);
            _subStatusLabel.Location = new Point(margin, y);
            Controls.Add(_subStatusLabel);

            y += 26;

            // 2. 账号信息（可折叠）+ 运营商选择 + 操作按钮卡片
            _accountCard = new CardPanel();
            _accountCard.Location = new Point(margin, y);
            _accountCard.Size = new Size(contentWidth, 146);
            Controls.Add(_accountCard);

            int pad = 14;

            // 2a. 折叠状态摘要行
            _lblCredStatus = new Label();
            _lblCredStatus.Text = "未有登录信息";
            _lblCredStatus.Font = new Font("Microsoft YaHei UI", 9.2f, FontStyle.Bold);
            _lblCredStatus.ForeColor = ThemeColors.WarnText;
            _lblCredStatus.AutoSize = false;
            _lblCredStatus.Size = new Size(contentWidth - pad * 2 - 118, 28);
            _lblCredStatus.TextAlign = ContentAlignment.MiddleLeft;
            _lblCredStatus.Location = new Point(pad, 12);
            _accountCard.Controls.Add(_lblCredStatus);

            _btnToggleCred = new RoundedButton();
            _btnToggleCred.Text = "填写登录信息";
            _btnToggleCred.Variant = ButtonVariant.Secondary;
            _btnToggleCred.Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Regular);
            _btnToggleCred.Size = new Size(108, 28);
            _btnToggleCred.Location = new Point(contentWidth - pad - _btnToggleCred.Width, 12);
            _btnToggleCred.Click += delegate { ApplyLoginBoxVisibility(!_loginBoxExpanded); };
            _accountCard.Controls.Add(_btnToggleCred);

            // 2b. 可折叠的登录输入框面板（默认隐藏）
            _credInputPanel = new Panel();
            _credInputPanel.BackColor = Color.FromArgb(248, 250, 252);
            _credInputPanel.Location = new Point(pad, 48);
            _credInputPanel.Size = new Size(contentWidth - pad * 2, 114);
            _accountCard.Controls.Add(_credInputPanel);

            int innerW = _credInputPanel.Width;
            int fieldX = 56;
            int fieldW = innerW - fieldX - 10;

            Label lblUser = new Label();
            lblUser.Text = "学号";
            lblUser.Font = new Font("Microsoft YaHei UI", 9f);
            lblUser.ForeColor = ThemeColors.TextPrimary;
            lblUser.AutoSize = true;
            lblUser.Location = new Point(10, 14);
            _credInputPanel.Controls.Add(lblUser);

            _txtUsername = new TextBox();
            _txtUsername.Font = new Font("Microsoft YaHei UI", 9.5f);
            _txtUsername.BorderStyle = BorderStyle.FixedSingle;
            _txtUsername.BackColor = Color.White;
            _txtUsername.Location = new Point(fieldX, 10);
            _txtUsername.Size = new Size(fieldW, 25);
            _credInputPanel.Controls.Add(_txtUsername);

            Label lblPwd = new Label();
            lblPwd.Text = "密码";
            lblPwd.Font = new Font("Microsoft YaHei UI", 9f);
            lblPwd.ForeColor = ThemeColors.TextPrimary;
            lblPwd.AutoSize = true;
            _credInputPanel.Controls.Add(lblPwd);
            lblPwd.Location = new Point(10, 48);

            _txtPassword = new TextBox();
            _txtPassword.Font = new Font("Microsoft YaHei UI", 9.5f);
            _txtPassword.BorderStyle = BorderStyle.FixedSingle;
            _txtPassword.BackColor = Color.White;
            _txtPassword.UseSystemPasswordChar = true;
            _txtPassword.Location = new Point(fieldX, 44);
            _txtPassword.Size = new Size(fieldW - 54, 25);
            _txtPassword.KeyDown += delegate (object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    SaveCredentialsAndCollapse();
                }
            };
            _credInputPanel.Controls.Add(_txtPassword);

            _btnTogglePwd = new Button();
            _btnTogglePwd.Text = "显示";
            _btnTogglePwd.FlatStyle = FlatStyle.Flat;
            _btnTogglePwd.FlatAppearance.BorderColor = ThemeColors.CardBorder;
            _btnTogglePwd.BackColor = Color.White;
            _btnTogglePwd.ForeColor = ThemeColors.TextSecondary;
            _btnTogglePwd.Font = new Font("Microsoft YaHei UI", 8.2f);
            _btnTogglePwd.Cursor = Cursors.Hand;
            _btnTogglePwd.Location = new Point(fieldX + fieldW - 48, 44);
            _btnTogglePwd.Size = new Size(48, 25);
            _btnTogglePwd.Click += delegate
            {
                _txtPassword.UseSystemPasswordChar = !_txtPassword.UseSystemPasswordChar;
                _btnTogglePwd.Text = _txtPassword.UseSystemPasswordChar ? "显示" : "隐藏";
            };
            _credInputPanel.Controls.Add(_btnTogglePwd);

            _btnSaveCred = new RoundedButton();
            _btnSaveCred.Text = "保存登录信息并收起";
            _btnSaveCred.Variant = ButtonVariant.Primary;
            _btnSaveCred.Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold);
            _btnSaveCred.Location = new Point(fieldX, 78);
            _btnSaveCred.Size = new Size(fieldW, 28);
            _btnSaveCred.Click += delegate { SaveCredentialsAndCollapse(); };
            _credInputPanel.Controls.Add(_btnSaveCred);

            // 2c. 运营商选择 + 三个主操作按钮（始终可见，位置随登录框折叠/展开动态调整）
            _operatorAndActionPanel = new Panel();
            _operatorAndActionPanel.BackColor = ThemeColors.CardBg;
            _operatorAndActionPanel.Location = new Point(pad, 48);
            _operatorAndActionPanel.Size = new Size(contentWidth - pad * 2, 86);
            _accountCard.Controls.Add(_operatorAndActionPanel);

            int opPanelW = _operatorAndActionPanel.Width;

            Panel divLine = new Panel();
            divLine.BackColor = Color.FromArgb(241, 245, 249);
            divLine.Location = new Point(0, 0);
            divLine.Size = new Size(opPanelW, 1);
            _operatorAndActionPanel.Controls.Add(divLine);

            Label lblOp = new Label();
            lblOp.Text = "运营商";
            lblOp.Font = new Font("Microsoft YaHei UI", 9.2f, FontStyle.Regular);
            lblOp.ForeColor = ThemeColors.TextPrimary;
            lblOp.AutoSize = true;
            lblOp.Location = new Point(0, 14);
            _operatorAndActionPanel.Controls.Add(lblOp);

            _cmbOperator = new ComboBox();
            _cmbOperator.DropDownStyle = ComboBoxStyle.DropDownList;
            _cmbOperator.Font = new Font("Microsoft YaHei UI", 9.2f);
            _cmbOperator.Location = new Point(56, 10);
            _cmbOperator.Size = new Size(opPanelW - 56, 26);
            for (int i = 0; i < OperatorNames.Length; i++)
            {
                _cmbOperator.Items.Add(OperatorNames[i]);
            }
            _cmbOperator.SelectedIndexChanged += delegate { OnOperatorChanged(); };
            _operatorAndActionPanel.Controls.Add(_cmbOperator);

            int btnY = 46;
            int btnH = 36;
            int gap = 8;
            int loginW = (int)(opPanelW * 0.44);
            int logoutW = (int)(opPanelW * 0.28);
            int checkW = opPanelW - loginW - logoutW - gap * 2;

            _btnLogin = new RoundedButton();
            _btnLogin.Text = "立即登录";
            _btnLogin.Variant = ButtonVariant.Primary;
            _btnLogin.Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold);
            _btnLogin.Location = new Point(0, btnY);
            _btnLogin.Size = new Size(loginW, btnH);
            _btnLogin.Click += delegate { var _ = TriggerLoginAsync(true, "手动点击登录"); };
            _operatorAndActionPanel.Controls.Add(_btnLogin);

            _btnLogout = new RoundedButton();
            _btnLogout.Text = "一键注销";
            _btnLogout.Variant = ButtonVariant.DangerOutline;
            _btnLogout.Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Regular);
            _btnLogout.Location = new Point(loginW + gap, btnY);
            _btnLogout.Size = new Size(logoutW, btnH);
            _btnLogout.Click += delegate { var _ = TriggerLogoutAsync(); };
            _operatorAndActionPanel.Controls.Add(_btnLogout);

            _btnCheck = new RoundedButton();
            _btnCheck.Text = "检测状态";
            _btnCheck.Variant = ButtonVariant.Secondary;
            _btnCheck.Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Regular);
            _btnCheck.Location = new Point(loginW + gap + logoutW + gap, btnY);
            _btnCheck.Size = new Size(checkW, btnH);
            _btnCheck.Click += delegate { var _ = RefreshStatusAsync(true); };
            _operatorAndActionPanel.Controls.Add(_btnCheck);

            y += _accountCard.Height + 12;

            // 3. 功能开关卡片
            _toggleCard = new CardPanel();
            _toggleCard.Location = new Point(margin, y);
            _toggleCard.Size = new Size(contentWidth, 184);
            Controls.Add(_toggleCard);

            _swAutoLogin = AddToggleRow(_toggleCard, 12, "启动 / 连网自动登录", "打开软件或重新连上校园网时自动登录", null);
            AddDivider(_toggleCard, 54, contentWidth);

            _swAutoReconnect = AddToggleRow(_toggleCard, 58, "断线自动重连", "后台定时检测状态，掉线后自动重连", null);
            AddDivider(_toggleCard, 100, contentWidth);

            _dtpScheduleTime = new DateTimePicker();
            _dtpScheduleTime.Format = DateTimePickerFormat.Custom;
            _dtpScheduleTime.CustomFormat = "HH:mm";
            _dtpScheduleTime.ShowUpDown = true;
            _dtpScheduleTime.Font = new Font("Microsoft YaHei UI", 9f);
            _dtpScheduleTime.Size = new Size(68, 24);
            _dtpScheduleTime.ValueChanged += delegate { OnToggleChanged(); };
            _swScheduled = AddToggleRow(_toggleCard, 104, "每日定时登录", "每天到达指定时间自动登录校园网", _dtpScheduleTime);
            AddDivider(_toggleCard, 146, contentWidth);

            _swStartup = AddToggleRow(_toggleCard, 150, "开机自动启动", "开机静默运行在右下角托盘，无需管理员权限", null);

            _swAutoLogin.CheckedChanged += delegate { OnToggleChanged(); };
            _swAutoReconnect.CheckedChanged += delegate { OnToggleChanged(); };
            _swScheduled.CheckedChanged += delegate { OnToggleChanged(); };
            _swStartup.CheckedChanged += delegate { OnStartupSwitchChanged(); };

            y += _toggleCard.Height + 12;

#if DEBUG_DIAG
            // 3.5 调试诊断专用卡片（仅 DEBUG_DIAG 编译版可见）
            _debugCard = new CardPanel();
            _debugCard.BackColor = Color.FromArgb(255, 251, 235);
            _debugCard.Location = new Point(margin, y);
            _debugCard.Size = new Size(contentWidth, 94);
            Controls.Add(_debugCard);

            Label lblDiagTitle = new Label();
            lblDiagTitle.Text = "调试诊断（日志自动脱敏，不含密码）";
            lblDiagTitle.Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold);
            lblDiagTitle.ForeColor = ThemeColors.WarnText;
            lblDiagTitle.AutoSize = true;
            lblDiagTitle.Location = new Point(12, 8);
            _debugCard.Controls.Add(lblDiagTitle);

            int diagBtnW = (contentWidth - 24 - 8) / 2;
            _btnCollectDiag = new RoundedButton();
            _btnCollectDiag.Text = "一键采集门户信息";
            _btnCollectDiag.Variant = ButtonVariant.Primary;
            _btnCollectDiag.Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold);
            _btnCollectDiag.Location = new Point(12, 28);
            _btnCollectDiag.Size = new Size(diagBtnW, 28);
            _btnCollectDiag.Click += delegate { var _ = RunPortalDiagnosticsAsync(); };
            _debugCard.Controls.Add(_btnCollectDiag);

            _btnOpenLogFile = new RoundedButton();
            _btnOpenLogFile.Text = "打开日志文件";
            _btnOpenLogFile.Variant = ButtonVariant.Secondary;
            _btnOpenLogFile.Font = new Font("Microsoft YaHei UI", 8.5f);
            _btnOpenLogFile.Location = new Point(12 + diagBtnW + 8, 28);
            _btnOpenLogFile.Size = new Size(diagBtnW, 28);
            _btnOpenLogFile.Click += delegate { OpenDebugLogInExplorer(); };
            _debugCard.Controls.Add(_btnOpenLogFile);

            Label lblDbgR3 = new Label();
            lblDbgR3.Text = "临时R3";
            lblDbgR3.Font = new Font("Microsoft YaHei UI", 8.2f);
            lblDbgR3.ForeColor = ThemeColors.TextSecondary;
            lblDbgR3.AutoSize = true;
            lblDbgR3.Location = new Point(12, 66);
            _debugCard.Controls.Add(lblDbgR3);

            _cmbDebugR3 = new ComboBox();
            _cmbDebugR3.DropDownStyle = ComboBoxStyle.DropDownList;
            _cmbDebugR3.Font = new Font("Microsoft YaHei UI", 8.2f);
            _cmbDebugR3.Location = new Point(58, 62);
            _cmbDebugR3.Size = new Size(106, 22);
            _cmbDebugR3.Items.Add("默认(随运营商)");
            _cmbDebugR3.Items.Add("0");
            _cmbDebugR3.Items.Add("1");
            _cmbDebugR3.Items.Add("2");
            _cmbDebugR3.Items.Add("3");
            _cmbDebugR3.Items.Add("4");
            _cmbDebugR3.SelectedIndex = 0;
            _debugCard.Controls.Add(_cmbDebugR3);

            Label lblDbgSuf = new Label();
            lblDbgSuf.Text = "临时后缀";
            lblDbgSuf.Font = new Font("Microsoft YaHei UI", 8.2f);
            lblDbgSuf.ForeColor = ThemeColors.TextSecondary;
            lblDbgSuf.AutoSize = true;
            lblDbgSuf.Location = new Point(174, 66);
            _debugCard.Controls.Add(lblDbgSuf);

            _txtDebugSuffix = new TextBox();
            _txtDebugSuffix.Font = new Font("Microsoft YaHei UI", 8.2f);
            _txtDebugSuffix.BorderStyle = BorderStyle.FixedSingle;
            _txtDebugSuffix.Location = new Point(230, 63);
            _txtDebugSuffix.Size = new Size(contentWidth - 242, 21);
            _debugCard.Controls.Add(_txtDebugSuffix);

            y += _debugCard.Height + 10;
#endif

            // 4. 底部简洁运行日志卡片
            _logCard = new CardPanel();
            _logCard.Location = new Point(margin, y);
            _logCard.Size = new Size(contentWidth, 124);
            Controls.Add(_logCard);

            Label lblLogTitle = new Label();
            lblLogTitle.Text = "运行日志";
            lblLogTitle.Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold);
            lblLogTitle.ForeColor = ThemeColors.TextSecondary;
            lblLogTitle.AutoSize = true;
            lblLogTitle.Location = new Point(12, 8);
            _logCard.Controls.Add(lblLogTitle);

            _lnkHideToTray = new LinkLabel();
            _lnkHideToTray.Text = "最小化到托盘";
            _lnkHideToTray.Font = new Font("Microsoft YaHei UI", 8.5f);
            _lnkHideToTray.LinkColor = ThemeColors.Primary;
            _lnkHideToTray.LinkBehavior = LinkBehavior.HoverUnderline;
            _lnkHideToTray.AutoSize = true;
            _lnkHideToTray.Location = new Point(contentWidth - 134, 8);
            _lnkHideToTray.Click += delegate { HideToTray(); };
            _logCard.Controls.Add(_lnkHideToTray);

            _lnkClearLog = new LinkLabel();
            _lnkClearLog.Text = "清空";
            _lnkClearLog.Font = new Font("Microsoft YaHei UI", 8.5f);
            _lnkClearLog.LinkColor = ThemeColors.TextSecondary;
            _lnkClearLog.LinkBehavior = LinkBehavior.HoverUnderline;
            _lnkClearLog.AutoSize = true;
            _lnkClearLog.Location = new Point(contentWidth - 42, 8);
            _lnkClearLog.Click += delegate { _txtLog.Clear(); };
            _logCard.Controls.Add(_lnkClearLog);

            _txtLog = new TextBox();
            _txtLog.Multiline = true;
            _txtLog.ReadOnly = true;
            _txtLog.ScrollBars = ScrollBars.Vertical;
            _txtLog.BorderStyle = BorderStyle.None;
            _txtLog.BackColor = Color.FromArgb(248, 250, 252);
            _txtLog.ForeColor = ThemeColors.TextPrimary;
            _txtLog.Font = new Font("Microsoft YaHei UI", 8.5f);
            _txtLog.Location = new Point(12, 29);
            _txtLog.Size = new Size(contentWidth - 24, 84);
            _logCard.Controls.Add(_txtLog);

            // 5. 底部小字栏（左侧版本，右侧“检查更新”与“关于”）
            _footerPanel = new Panel();
            _footerPanel.BackColor = ThemeColors.PageBg;
            _footerPanel.Location = new Point(margin, _logCard.Bottom + 6);
            _footerPanel.Size = new Size(contentWidth, 22);
            Controls.Add(_footerPanel);

            Label lblVer = new Label();
            lblVer.Text = "v" + AppInfo.CurrentVersion + " · GUAT";
            lblVer.Font = new Font("Microsoft YaHei UI", 8f);
            lblVer.ForeColor = Color.FromArgb(148, 163, 184);
            lblVer.AutoSize = true;
            lblVer.Location = new Point(2, 3);
            _footerPanel.Controls.Add(lblVer);

            _lnkAbout = new LinkLabel();
            _lnkAbout.Text = "关于";
            _lnkAbout.Font = new Font("Microsoft YaHei UI", 8.2f);
            _lnkAbout.LinkColor = ThemeColors.TextSecondary;
            _lnkAbout.ActiveLinkColor = ThemeColors.Primary;
            _lnkAbout.LinkBehavior = LinkBehavior.HoverUnderline;
            _lnkAbout.AutoSize = true;
            _lnkAbout.Location = new Point(contentWidth - 30, 3);
            _lnkAbout.Click += delegate { ShowAboutDialog(); };
            _footerPanel.Controls.Add(_lnkAbout);

            _lnkCheckUpdate = new LinkLabel();
            _lnkCheckUpdate.Text = "检查更新";
            _lnkCheckUpdate.Font = new Font("Microsoft YaHei UI", 8.2f);
            _lnkCheckUpdate.LinkColor = ThemeColors.TextSecondary;
            _lnkCheckUpdate.ActiveLinkColor = ThemeColors.Primary;
            _lnkCheckUpdate.LinkBehavior = LinkBehavior.HoverUnderline;
            _lnkCheckUpdate.AutoSize = true;
            _lnkCheckUpdate.Location = new Point(contentWidth - 96, 3);
            _lnkCheckUpdate.Click += delegate { var _ = CheckForUpdatesAsync(); };
            _footerPanel.Controls.Add(_lnkCheckUpdate);

            ClientSize = new Size(ClientSize.Width, _footerPanel.Bottom + 8);
        }

        private ToggleSwitch AddToggleRow(CardPanel card, int top, string title, string desc, Control middleControl)
        {
            Label lblTitle = new Label();
            lblTitle.Text = title;
            lblTitle.Font = new Font("Microsoft YaHei UI", 9.2f, FontStyle.Bold);
            lblTitle.ForeColor = ThemeColors.TextPrimary;
            lblTitle.AutoSize = true;
            lblTitle.Location = new Point(14, top);
            card.Controls.Add(lblTitle);

            Label lblDesc = new Label();
            lblDesc.Text = desc;
            lblDesc.Font = new Font("Microsoft YaHei UI", 8f, FontStyle.Regular);
            lblDesc.ForeColor = ThemeColors.TextSecondary;
            lblDesc.AutoSize = true;
            lblDesc.Location = new Point(14, top + 19);
            card.Controls.Add(lblDesc);

            ToggleSwitch sw = new ToggleSwitch();
            sw.Location = new Point(card.Width - 14 - sw.Width, top + 6);
            card.Controls.Add(sw);

            if (middleControl != null)
            {
                middleControl.Location = new Point(sw.Left - middleControl.Width - 10, top + 6);
                card.Controls.Add(middleControl);
            }
            return sw;
        }

        private static void AddDivider(CardPanel card, int y, int cardWidth)
        {
            Panel line = new Panel();
            line.BackColor = Color.FromArgb(241, 245, 249);
            line.Location = new Point(14, y);
            line.Size = new Size(cardWidth - 28, 1);
            card.Controls.Add(line);
        }

        private void ApplyLoginBoxVisibility(bool expand)
        {
            _loginBoxExpanded = expand;
            _credInputPanel.Visible = expand;

            int topOfOperator = expand ? (_credInputPanel.Bottom + S(8)) : (_btnToggleCred.Bottom + S(8));
            _operatorAndActionPanel.Top = topOfOperator;
            _accountCard.Height = _operatorAndActionPanel.Bottom + S(10);

            _toggleCard.Top = _accountCard.Bottom + S(12);
#if DEBUG_DIAG
            _debugCard.Top = _toggleCard.Bottom + S(10);
            _logCard.Top = _debugCard.Bottom + S(10);
#else
            _logCard.Top = _toggleCard.Bottom + S(12);
#endif
            _footerPanel.Top = _logCard.Bottom + S(6);
            // 始终保持两个小字按钮紧贴右下角且不重叠
            _lnkAbout.Left = _footerPanel.Width - _lnkAbout.Width;
            _lnkCheckUpdate.Left = _lnkAbout.Left - _lnkCheckUpdate.Width - S(12);
            ClientSize = new Size(ClientSize.Width, _footerPanel.Bottom + S(8));

            UpdateCredentialStatusSummary();
            if (expand)
            {
                _txtUsername.Focus();
            }
        }

        private void UpdateCredentialStatusSummary()
        {
            bool hasCred = HasCredentials();
            if (hasCred)
            {
                _config.Username = (_txtUsername.Text ?? "").Trim();
                _lblCredStatus.Text = "已保存登录信息（" + _config.GetMaskedUsername() + "）";
                _lblCredStatus.ForeColor = ThemeColors.SuccessText;
                _btnToggleCred.Text = _loginBoxExpanded ? "收起登录框" : "修改登录信息";
            }
            else
            {
                _lblCredStatus.Text = "未有登录信息";
                _lblCredStatus.ForeColor = ThemeColors.WarnText;
                _btnToggleCred.Text = _loginBoxExpanded ? "收起登录框" : "填写登录信息";
            }
        }

        private void SaveCredentialsAndCollapse()
        {
            if (string.IsNullOrWhiteSpace(_txtUsername.Text) || string.IsNullOrEmpty(_txtPassword.Text))
            {
                MessageBox.Show("请输入学号和密码后再保存。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            SaveUiToConfig();
            AppendLog("已加密保存登录信息（" + _config.GetMaskedUsername() + "）");
            ApplyLoginBoxVisibility(false);
        }

        private void BindConfigToUi()
        {
            _loadingUi = true;
            try
            {
                _txtUsername.Text = _config.Username ?? "";
                _txtPassword.Text = _config.GetPlainPassword();
                _swAutoLogin.Checked = _config.AutoLoginOnStartOrNetwork;
                _swAutoReconnect.Checked = _config.AutoReconnect;
                _swScheduled.Checked = _config.ScheduledLoginEnabled;
                _dtpScheduleTime.Value = new DateTime(2000, 1, 1, _config.ScheduledHour, _config.ScheduledMinute, 0);
                _dtpScheduleTime.Enabled = _config.ScheduledLoginEnabled;
                _swStartup.Checked = _config.StartWithWindows;

                int opIdx = Array.IndexOf(OperatorKeys, _config.OperatorKey);
                _cmbOperator.SelectedIndex = opIdx >= 0 ? opIdx : 0;
            }
            finally
            {
                _loadingUi = false;
            }
            UpdateCredentialStatusSummary();
        }

        private void SaveUiToConfig()
        {
            _config.Username = (_txtUsername.Text ?? "").Trim();
            _config.RememberPassword = true;
            _config.SetPlainPassword(_txtPassword.Text ?? "");
            _config.AutoLoginOnStartOrNetwork = _swAutoLogin.Checked;
            _config.AutoReconnect = _swAutoReconnect.Checked;
            _config.ScheduledLoginEnabled = _swScheduled.Checked;
            _config.ScheduledHour = _dtpScheduleTime.Value.Hour;
            _config.ScheduledMinute = _dtpScheduleTime.Value.Minute;
            _config.StartWithWindows = _swStartup.Checked;

            int idx = _cmbOperator.SelectedIndex;
            string opKey = (idx >= 0 && idx < OperatorKeys.Length) ? OperatorKeys[idx] : "campus";
            _config.ApplyOperator(opKey);

            _config.Save();
            UpdateCredentialStatusSummary();
        }

        private void OnOperatorChanged()
        {
            if (_loadingUi) return;
            SaveUiToConfig();
            AppendLog("已切换运营商为：" + AppConfig.GetOperatorDisplayName(_config.OperatorKey));
        }

        private void OnToggleChanged()
        {
            if (_loadingUi) return;
            _dtpScheduleTime.Enabled = _swScheduled.Checked;
            SaveUiToConfig();
            if (_swAutoReconnect.Checked)
            {
                _nextAutoCheckUtc = DateTime.UtcNow.AddSeconds(_config.CheckIntervalSeconds);
            }
            if (_swScheduled.Checked)
            {
                AppendLog(string.Format("已开启每日定时登录（每天 {0:D2}:{1:D2}）", _config.ScheduledHour, _config.ScheduledMinute));
            }
        }

        private void OnStartupSwitchChanged()
        {
            if (_loadingUi) return;
            string err;
            bool ok = StartupManager.SetEnabled(_swStartup.Checked, Application.ExecutablePath, out err);
            if (!ok)
            {
                _loadingUi = true;
                _swStartup.Checked = !_swStartup.Checked;
                _loadingUi = false;
                AppendLog("设置开机自启失败：" + err);
                MessageBox.Show("设置开机自启失败：" + err, "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            SaveUiToConfig();
            AppendLog(_swStartup.Checked ? "已开启开机自动启动（开机自动静默到托盘）" : "已关闭开机自动启动");
        }

        private void InitializeTray()
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add("打开主界面", null, delegate { RestoreFromTray(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("立即登录", null, delegate { var _ = TriggerLoginAsync(true, "托盘菜单登录"); });
            menu.Items.Add("一键注销", null, delegate { var _ = TriggerLogoutAsync(); });
            menu.Items.Add("检测状态", null, delegate { var _ = RefreshStatusAsync(true); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("退出程序", null, delegate { ExitApplication(); });

            _trayIcon = new NotifyIcon();
            _trayIconCurrent = AppIconFactory.CreateStatusIcon(ThemeColors.Primary);
            _trayIcon.Icon = _trayIconCurrent;
            _trayIcon.Text = "校园网自动登录";
            _trayIcon.ContextMenuStrip = menu;
            _trayIcon.Visible = true;
            _trayIcon.DoubleClick += delegate { RestoreFromTray(); };
        }

        private void InitializeTimersAndEvents()
        {
            _heartbeatTimer = new System.Windows.Forms.Timer();
            _heartbeatTimer.Interval = 1000;
            _heartbeatTimer.Tick += OnHeartbeatTick;
            _heartbeatTimer.Start();

            NetworkChange.NetworkAvailabilityChanged += OnNetworkChanged;
            NetworkChange.NetworkAddressChanged += OnNetworkChanged;

            Shown += OnMainFormShown;
        }

        private async void OnMainFormShown(object sender, EventArgs e)
        {
            if (_startSilent)
            {
                Hide();
                ShowInTaskbar = false;
            }

            if (_config.AutoLoginOnStartOrNetwork && HasCredentials())
            {
                await TriggerLoginAsync(false, "启动自动登录");
            }
            else
            {
                await RefreshStatusAsync(false);
            }
        }

        private void OnNetworkChanged(object sender, EventArgs e)
        {
            if (_isExiting) return;
            _networkDebounceTargetUtc = DateTime.UtcNow.AddSeconds(3);
        }

        private async void OnHeartbeatTick(object sender, EventArgs e)
        {
            if (_isExiting) return;
            DateTime utcNow = DateTime.UtcNow;
            DateTime localNow = DateTime.Now;

            if (utcNow >= _networkDebounceTargetUtc)
            {
                _networkDebounceTargetUtc = DateTime.MaxValue;
                if (_config.AutoLoginOnStartOrNetwork && !_manualLogoutPaused && HasCredentials())
                {
                    await TriggerLoginAsync(false, "检测到网络恢复");
                }
                else
                {
                    await RefreshStatusAsync(false);
                }
                return;
            }

            if (_config.ScheduledLoginEnabled && HasCredentials())
            {
                string today = localNow.ToString("yyyy-MM-dd");
                if (localNow.Hour == _config.ScheduledHour &&
                    localNow.Minute == _config.ScheduledMinute &&
                    _lastScheduleRunDate != today)
                {
                    _lastScheduleRunDate = today;
                    _manualLogoutPaused = false;
                    await TriggerLoginAsync(false, string.Format("每日定时登录({0:D2}:{1:D2})", _config.ScheduledHour, _config.ScheduledMinute));
                    return;
                }
            }

            if (_config.AutoReconnect && !_manualLogoutPaused && utcNow >= _nextAutoCheckUtc)
            {
                _nextAutoCheckUtc = utcNow.AddSeconds(_config.CheckIntervalSeconds);
                await RunAutoKeepAliveAsync();
            }
        }

        private bool HasCredentials()
        {
            return !string.IsNullOrWhiteSpace(_txtUsername.Text) && !string.IsNullOrEmpty(_txtPassword.Text);
        }

        private async Task RunAutoKeepAliveAsync()
        {
            if (!HasCredentials()) return;
            if (!await _opLock.WaitAsync(0)) return;
            try
            {
                StatusResult st = await _client.CheckStatusAsync(_config, CancellationToken.None);
                ApplyStatusToUi(st);

                if (st.State == PortalState.Online)
                {
                    _consecutiveAutoFailures = 0;
                    return;
                }

                if (st.State == PortalState.Offline)
                {
                    AppendLog("检测到校园网已掉线，正在自动重连...");
                    ActionResult login = await _client.LoginAsync(_config, _txtPassword.Text, true, CancellationToken.None);
                    AppendLog(login.Message);

                    StatusResult after = await _client.CheckStatusAsync(_config, CancellationToken.None);
                    ApplyStatusToUi(after);

                    if (login.Success)
                    {
                        _consecutiveAutoFailures = 0;
                    }
                    else
                    {
                        _consecutiveAutoFailures++;
                        if (_consecutiveAutoFailures >= 5)
                        {
                            _nextAutoCheckUtc = DateTime.UtcNow.AddMinutes(5);
                            _consecutiveAutoFailures = 0;
                            AppendLog("连续自动重连失败 5 次，进入 5 分钟冷却期以避免频繁请求");
                        }
                    }
                }
            }
            finally
            {
                _opLock.Release();
            }
        }

        private async Task RefreshStatusAsync(bool logOutput)
        {
            if (!await _opLock.WaitAsync(0)) return;
            SetBusy(true, "检测中...");
            try
            {
                SaveUiToConfig();
                StatusResult st = await _client.CheckStatusAsync(_config, CancellationToken.None);
                ApplyStatusToUi(st);
                if (logOutput)
                {
                    AppendLog("状态检测：" + st.Message + FormatExtraInfo(st));
                }
            }
            finally
            {
                SetBusy(false, null);
                _opLock.Release();
            }
        }

        private async Task TriggerLoginAsync(bool isManual, string reason)
        {
            if (!await _opLock.WaitAsync(0))
            {
                if (isManual) AppendLog("正在执行上一次操作，请稍候...");
                return;
            }

            if (isManual)
            {
                _manualLogoutPaused = false;
                _consecutiveAutoFailures = 0;
            }

            SaveUiToConfig();
            if (!HasCredentials())
            {
                _opLock.Release();
                if (isManual)
                {
                    ApplyLoginBoxVisibility(true);
                    AppendLog("未有登录信息，请先填写学号和密码");
                    MessageBox.Show("请先填写学号和密码并保存后再登录。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                return;
            }

            if (_loginBoxExpanded)
            {
                ApplyLoginBoxVisibility(false);
            }

            SetBusy(true, "登录中...");
            try
            {
                AppConfig effectiveConfig = BuildEffectiveLoginConfig();
                AppendLog(reason + "（" + AppConfig.GetOperatorDisplayName(effectiveConfig.OperatorKey) + "，R3=" + effectiveConfig.R3 + "）...");
                ActionResult res = await _client.LoginAsync(effectiveConfig, _txtPassword.Text, false, CancellationToken.None);
                AppendLog(res.Message);

                StatusResult st = await _client.CheckStatusAsync(effectiveConfig, CancellationToken.None);
                ApplyStatusToUi(st);
                _nextAutoCheckUtc = DateTime.UtcNow.AddSeconds(_config.CheckIntervalSeconds);
            }
            finally
            {
                SetBusy(false, null);
                _opLock.Release();
            }
        }

        private async Task TriggerLogoutAsync()
        {
            if (!await _opLock.WaitAsync(0))
            {
                AppendLog("正在执行上一次操作，请稍候...");
                return;
            }

            SetBusy(true, "注销中...");
            try
            {
                SaveUiToConfig();
                AppendLog("正在发送注销下线请求...");
                ActionResult res = await _client.LogoutAsync(_config, CancellationToken.None);
                AppendLog(res.Message);
                if (res.Success)
                {
                    _manualLogoutPaused = true;
                    if (_config.AutoReconnect)
                    {
                        AppendLog("已暂停自动重连（点击“立即登录”后自动恢复）");
                    }
                }
                StatusResult st = await _client.CheckStatusAsync(_config, CancellationToken.None);
                ApplyStatusToUi(st);
            }
            finally
            {
                SetBusy(false, null);
                _opLock.Release();
            }
        }

        private void SetBusy(bool busy, string badgeText)
        {
            _btnLogin.Enabled = !busy;
            _btnLogout.Enabled = !busy;
            _btnCheck.Enabled = !busy;
            _cmbOperator.Enabled = !busy;
            if (busy && !string.IsNullOrEmpty(badgeText))
            {
                _statusBadge.SetState(badgeText, ThemeColors.InfoBg, ThemeColors.InfoText, ThemeColors.Primary);
            }
        }

        private void ApplyStatusToUi(StatusResult st)
        {
            Color trayDot;
            if (st.State == PortalState.Online)
            {
                _statusBadge.SetState("已在线", ThemeColors.SuccessBg, ThemeColors.SuccessText, ThemeColors.SuccessText);
                trayDot = ThemeColors.SuccessText;
                _trayIcon.Text = "校园网自动登录 - 已在线";
            }
            else if (st.State == PortalState.Offline)
            {
                _statusBadge.SetState("未登录", ThemeColors.WarnBg, ThemeColors.WarnText, ThemeColors.WarnText);
                trayDot = ThemeColors.WarnText;
                _trayIcon.Text = "校园网自动登录 - 未登录";
            }
            else
            {
                _statusBadge.SetState("未连接门户", ThemeColors.DangerBg, ThemeColors.DangerText, ThemeColors.DangerText);
                trayDot = ThemeColors.DangerText;
                _trayIcon.Text = "校园网自动登录 - 无法连接认证服务器";
            }

            string extra = FormatExtraInfo(st);
            UpdateSubtitle(string.IsNullOrEmpty(extra) ? st.Message : (st.Message + extra));

            Icon nextIcon = AppIconFactory.CreateStatusIcon(trayDot);
            Icon oldIcon = _trayIconCurrent;
            _trayIconCurrent = nextIcon;
            _trayIcon.Icon = nextIcon;
            if (oldIcon != null) oldIcon.Dispose();
        }

        private static string FormatExtraInfo(StatusResult st)
        {
            if (st == null) return "";
            if (!string.IsNullOrEmpty(st.Account) && !string.IsNullOrEmpty(st.ClientIp))
            {
                return string.Format("（账号 {0} / IP {1}）", st.Account, st.ClientIp);
            }
            if (!string.IsNullOrEmpty(st.ClientIp))
            {
                return string.Format("（IP {0}）", st.ClientIp);
            }
            return "";
        }

        private void UpdateSubtitle(string text)
        {
            _subStatusLabel.Text = text;
        }

        private void AppendLog(string message)
        {
            if (IsDisposed) return;
            if (InvokeRequired)
            {
                BeginInvoke(new Action<string>(AppendLog), message);
                return;
            }
            string line = string.Format("[{0}] {1}", DateTime.Now.ToString("HH:mm:ss"), message);
            DebugLog.WriteLine("[UI] " + message);
            if (_txtLog.TextLength > 12000)
            {
                _txtLog.Text = _txtLog.Text.Substring(_txtLog.TextLength - 6000);
            }
            _txtLog.AppendText(line + Environment.NewLine);
            _txtLog.SelectionStart = _txtLog.TextLength;
            _txtLog.ScrollToCaret();
        }

        private AppConfig BuildEffectiveLoginConfig()
        {
#if DEBUG_DIAG
            AppConfig copy = new AppConfig();
            copy.Username = _config.Username;
            copy.PortalHost = _config.PortalHost;
            copy.LoginPath = _config.LoginPath;
            copy.StatusPath = _config.StatusPath;
            copy.LogoutPath = _config.LogoutPath;
            copy.Callback = _config.Callback;
            copy.MkKey = _config.MkKey;
            copy.Lang = _config.Lang;
            copy.JsVersion = _config.JsVersion;
            copy.V6Ip = _config.V6Ip;
            copy.RequestTimeoutSeconds = _config.RequestTimeoutSeconds;
            copy.ApplyOperator(_config.OperatorKey);

            if (_cmbDebugR3 != null && _cmbDebugR3.SelectedIndex > 0)
            {
                copy.R3 = _cmbDebugR3.SelectedItem.ToString();
                DebugLog.WriteLine("[DebugOverride] 临时覆盖 R3=" + copy.R3);
            }
            if (_txtDebugSuffix != null && !string.IsNullOrWhiteSpace(_txtDebugSuffix.Text))
            {
                copy.UserSuffix = _txtDebugSuffix.Text.Trim();
                DebugLog.WriteLine("[DebugOverride] 临时覆盖账号后缀='" + copy.UserSuffix + "'");
            }
            return copy;
#else
            return _config;
#endif
        }

#if DEBUG_DIAG
        private async Task RunPortalDiagnosticsAsync()
        {
            if (!await _opLock.WaitAsync(0))
            {
                AppendLog("正在执行上一次操作，请稍候...");
                return;
            }
            SetBusy(true, "采集中...");
            _btnCollectDiag.Enabled = false;
            try
            {
                SaveUiToConfig();
                AppendLog("正在采集门户 10.1.2.3 页面与运营商参数定义，请稍候...");
                string summary = await PortalDiagnostics.CollectPortalSnapshotAsync(_config, CancellationToken.None);
                AppendLog(summary);
                MessageBox.Show(
                    summary + "\n\n日志文件位置：\n" + DebugLog.LogFilePath + "\n\n可点击“打开日志文件”直接把该文件发给开发者排查（密码已自动脱敏）。",
                    "门户诊断采集完成",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            finally
            {
                _btnCollectDiag.Enabled = true;
                SetBusy(false, null);
                _opLock.Release();
            }
        }

        private void OpenDebugLogInExplorer()
        {
            try
            {
                string logPath = DebugLog.LogFilePath;
                Process.Start("explorer.exe", "/select,\"" + logPath + "\"");
            }
            catch (Exception ex)
            {
                MessageBox.Show("无法打开日志目录：" + ex.Message + "\n日志路径：" + DebugLog.LogFilePath,
                    "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }
#endif

        public void RestoreFromTray()
        {
            Show();
            ShowInTaskbar = true;
            WindowState = FormWindowState.Normal;
            Activate();
        }

        private void OpenExternalUrl(string url)
        {
            try
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show("无法自动打开浏览器，请手动访问：\n" + url + "\n\n错误信息：" + ex.Message,
                    "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        private void ShowAboutDialog()
        {
            using (Form dlg = new Form())
            {
                dlg.SuspendLayout();
                dlg.Text = "关于 " + AppInfo.AppName;
                dlg.Font = new Font("Microsoft YaHei UI", 9f);
                dlg.BackColor = Color.White;
                dlg.ForeColor = ThemeColors.TextPrimary;
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.ClientSize = new Size(390, 284);
                dlg.Icon = _appIcon;

                PictureBox pic = new PictureBox();
                pic.Size = new Size(40, 40);
                pic.Location = new Point(20, 18);
                pic.SizeMode = PictureBoxSizeMode.StretchImage;
                pic.Image = _appIcon.ToBitmap();
                dlg.Controls.Add(pic);

                Label lblName = new Label();
                lblName.Text = AppInfo.AppName + " (" + AppInfo.EnglishName + ")";
                lblName.Font = new Font("Microsoft YaHei UI", 11f, FontStyle.Bold);
                lblName.AutoSize = true;
                lblName.Location = new Point(70, 18);
                dlg.Controls.Add(lblName);

                Label lblVersion = new Label();
                lblVersion.Text = "版本 v" + AppInfo.CurrentVersion + "  ·  MIT License";
                lblVersion.Font = new Font("Microsoft YaHei UI", 8.5f);
                lblVersion.ForeColor = ThemeColors.TextSecondary;
                lblVersion.AutoSize = true;
                lblVersion.Location = new Point(70, 42);
                dlg.Controls.Add(lblVersion);

                Panel sep = new Panel();
                sep.BackColor = ThemeColors.CardBorder;
                sep.Location = new Point(20, 72);
                sep.Size = new Size(350, 1);
                dlg.Controls.Add(sep);

                Label lblDesc = new Label();
                lblDesc.Text = "专为 " + AppInfo.SchoolName + " 校园网环境打造的轻量级 Windows 自动登录工具。\n\n" +
                    "• 单文件零依赖，支持五大运营商快速切换\n" +
                    "• 支持启动/连网自动登录、断线重连、定时登录与开机静默自启\n" +
                    "• 密码经 Windows DPAPI 本机加密保存，不上传任何数据";
                lblDesc.Font = new Font("Microsoft YaHei UI", 8.8f);
                lblDesc.ForeColor = ThemeColors.TextPrimary;
                lblDesc.Location = new Point(20, 84);
                lblDesc.Size = new Size(350, 102);
                dlg.Controls.Add(lblDesc);

                Label lblRepoTitle = new Label();
                lblRepoTitle.Text = "GitHub 开源仓库：";
                lblRepoTitle.Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold);
                lblRepoTitle.ForeColor = ThemeColors.TextSecondary;
                lblRepoTitle.AutoSize = true;
                lblRepoTitle.Location = new Point(20, 192);
                dlg.Controls.Add(lblRepoTitle);

                LinkLabel lnkRepo = new LinkLabel();
                lnkRepo.Text = AppInfo.RepoUrl;
                lnkRepo.Font = new Font("Microsoft YaHei UI", 8.8f);
                lnkRepo.LinkColor = ThemeColors.Primary;
                lnkRepo.ActiveLinkColor = ThemeColors.PrimaryHover;
                lnkRepo.LinkBehavior = LinkBehavior.HoverUnderline;
                lnkRepo.AutoSize = true;
                lnkRepo.Location = new Point(20, 212);
                lnkRepo.Click += delegate { OpenExternalUrl(AppInfo.RepoUrl); };
                dlg.Controls.Add(lnkRepo);

                RoundedButton btnClose = new RoundedButton();
                btnClose.Text = "关闭";
                btnClose.Variant = ButtonVariant.Secondary;
                btnClose.Font = new Font("Microsoft YaHei UI", 8.8f);
                btnClose.Size = new Size(84, 30);
                btnClose.Location = new Point(286, 240);
                btnClose.Click += delegate { dlg.Close(); };
                dlg.Controls.Add(btnClose);

                dlg.AcceptButton = btnClose;
                dlg.CancelButton = btnClose;
                dlg.AutoScaleDimensions = new SizeF(96F, 96F);
                dlg.AutoScaleMode = AutoScaleMode.Dpi;
                dlg.ResumeLayout(false);
                dlg.PerformLayout();

                dlg.ShowDialog(this);
            }
        }

        private async Task CheckForUpdatesAsync()
        {
            if (_checkingUpdate) return;
            _checkingUpdate = true;
            _lnkCheckUpdate.Enabled = false;
            _lnkCheckUpdate.Text = "检查中...";
            _lnkCheckUpdate.Left = _lnkAbout.Left - _lnkCheckUpdate.Width - S(12);
            AppendLog("正在连接 GitHub 检查最新版本...");

            try
            {
                UpdateCheckResult res = await UpdateChecker.CheckLatestAsync(CancellationToken.None);
                AppendLog("更新检查：" + res.Message);

                if (res.Success && res.HasUpdate)
                {
                    DialogResult dr = MessageBox.Show(
                        res.Message + "\n\n是否立即打开 GitHub Release 页面下载最新版本？",
                        "发现新版本",
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Information);
                    if (dr == DialogResult.Yes)
                    {
                        OpenExternalUrl(res.ReleaseUrl);
                    }
                }
                else if (res.Success)
                {
                    MessageBox.Show(res.Message, "检查更新", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                else
                {
                    DialogResult dr = MessageBox.Show(
                        res.Message + "\n\n是否直接打开 GitHub Releases 页面手动查看？",
                        "检查更新",
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Warning);
                    if (dr == DialogResult.Yes)
                    {
                        OpenExternalUrl(AppInfo.ReleasesUrl);
                    }
                }
            }
            finally
            {
                _checkingUpdate = false;
                _lnkCheckUpdate.Text = "检查更新";
                _lnkCheckUpdate.Enabled = true;
                _lnkCheckUpdate.Left = _lnkAbout.Left - _lnkCheckUpdate.Width - S(12);
            }
        }

        private void HideToTray()
        {
            SaveUiToConfig();
            Hide();
            ShowInTaskbar = false;
            if (!_shownTrayTip)
            {
                _shownTrayTip = true;
                _trayIcon.ShowBalloonTip(2500, "校园网自动登录", "程序已在右下角托盘继续运行，双击图标可重新打开。", ToolTipIcon.Info);
            }
        }

        private void ExitApplication()
        {
            _isExiting = true;
            SaveUiToConfig();
            _heartbeatTimer.Stop();
            NetworkChange.NetworkAvailabilityChanged -= OnNetworkChanged;
            NetworkChange.NetworkAddressChanged -= OnNetworkChanged;
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            if (_trayIconCurrent != null) _trayIconCurrent.Dispose();
            if (_appIcon != null) _appIcon.Dispose();
            Application.Exit();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_isExiting && e.CloseReason == CloseReason.UserClosing && _config.MinimizeToTrayOnClose)
            {
                e.Cancel = true;
                HideToTray();
                return;
            }
            base.OnFormClosing(e);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Program.ShowMainWindowMessage)
            {
                RestoreFromTray();
                return;
            }
            base.WndProc(ref m);
        }
    }
}
