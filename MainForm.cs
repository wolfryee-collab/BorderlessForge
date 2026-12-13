using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Security.Principal;
using System.Windows.Forms;

namespace BorderlessForge
{
    public class MainForm : Form
    {
        // Colors
        private readonly Color ColBg = Color.FromArgb(18, 19, 24);
        private readonly Color ColCard = Color.FromArgb(26, 28, 36);
        private readonly Color ColCardBorder = Color.FromArgb(42, 45, 58);
        private readonly Color ColAccent = Color.FromArgb(88, 101, 242);
        private readonly Color ColAccentHover = Color.FromArgb(105, 118, 255);
        private readonly Color ColSuccess = Color.FromArgb(46, 204, 113);
        private readonly Color ColSuccessHover = Color.FromArgb(56, 224, 128);
        private readonly Color ColDanger = Color.FromArgb(237, 66, 69);
        private readonly Color ColText = Color.FromArgb(240, 242, 248);
        private readonly Color ColSubText = Color.FromArgb(155, 160, 178);
        private readonly Color ColInput = Color.FromArgb(16, 17, 22);

        // Header controls
        private Label _lblAppTitle;
        private Label _lblAppSubtitle;
        private Button _btnAdminBadge;
        private Button _btnHelp;

        // Navigation
        private Panel _tabBar;
        private Button _btnTabQuickLaunch;
        private Button _btnTabWindows;
        private Button _btnTabRules;
        private Button _btnTabSettings;
        private Panel _panelContent;

        // Tab Panels
        private Panel _tabQuickLaunchPanel;
        private Panel _tabWindowsPanel;
        private Panel _tabRulesPanel;
        private Panel _tabSettingsPanel;

        // Quick Launch tab controls
        private Label _lblForegroundInfo;
        private Label _lblActiveBorderlessCount;
        private Button _btnRestoreAll;
        private Button _btnQuickRestoreFg;
        private TextBox _txtExePath;
        private TextBox _txtExeArgs;
        private ComboBox _cmbQuickMonitor;
        private Button _btnLaunchGame;
        private Button _btnCreateShortcut;
        private Label _lblLaunchStatus;
        private FlowLayoutPanel _pnlRecentGames;

        // Windows list tab controls
        private ListView _lvWindows;
        private TextBox _txtSearchWindow;
        private Button _btnRefreshWindows;
        private Button _btnMakeSelectedBorderless;
        private Button _btnRestoreSelected;
        private Button _btnAddSelectedToRules;

        // Rules tab controls
        private ListBox _lbRules;
        private TextBox _txtNewRule;
        private Button _btnAddRule;
        private Button _btnBrowseRuleExe;
        private Button _btnRemoveRule;
        private CheckBox _chkAutoWatcherEnable;

        // Settings tab controls - Hotkey 1
        private CheckBox _chkHk1Ctrl;
        private CheckBox _chkHk1Alt;
        private CheckBox _chkHk1Shift;
        private CheckBox _chkHk1Win;
        private ComboBox _cmbHk1Key;
        private Button _btnCaptureHk1;
        private Label _lblHk1Preview;

        // Settings tab controls - Hotkey 2
        private CheckBox _chkHk2Enabled;
        private CheckBox _chkHk2Ctrl;
        private CheckBox _chkHk2Alt;
        private CheckBox _chkHk2Shift;
        private CheckBox _chkHk2Win;
        private ComboBox _cmbHk2Key;
        private Button _btnCaptureHk2;
        private Label _lblHk2Preview;

        private Button _btnSaveHotkeys;
        private Label _lblHotkeySaveStatus;

        // Other settings
        private CheckBox _chkPlaySound;
        private CheckBox _chkShowOsd;
        private CheckBox _chkStartWithWindows;
        private CheckBox _chkStartMinimized;
        private CheckBox _chkCloseToTray;
        private CheckBox _chkForceTopMost;
        private CheckBox _chkAutoCheckUpdates;
        private ComboBox _cmbDefaultMonitor;
        private Button _btnRestartAdminSettings;
        private Button _btnCheckUpdatesSettings;
        private Button _btnUpdateHeaderBadge;
        private Label _lblUpdateStatus;
        private ReleaseUpdateInfo _pendingUpdate;

        // Tray & Background
        private NotifyIcon _trayIcon;
        private ContextMenuStrip _trayMenu;
        private GlobalHotkeyReceiver _hotkeyReceiver;
        private Timer _fgPollTimer;
        private Timer _windowsRefreshTimer;
        private IntPtr _lastFgHwnd = IntPtr.Zero;

        private bool _isClosingToTray = true;
        private bool _startHidden = false;
        private bool _capturingHk1 = false;
        private bool _capturingHk2 = false;

        public MainForm(bool startMinimized = false)
        {
            _startHidden = startMinimized;

            InitializeComponent();

            // Create dedicated persistent message-only window for hotkeys (never destroyed on minimize/hide)
            _hotkeyReceiver = new GlobalHotkeyReceiver();
            _hotkeyReceiver.HotkeyPressed += OnGlobalHotkeyTriggered;

            ApplySettingsToUi();
            RegisterGlobalHotkeys();
            RefreshMonitorLists();
            RefreshRecentGamesButtons();

            if (!_startHidden)
            {
                RefreshWindowsList();
            }

            AutoWatcher.IsEnabled = true;
            AutoWatcher.Start();

            // Background timer to poll foreground window (only active when form is visible)
            _fgPollTimer = new Timer();
            _fgPollTimer.Interval = 750;
            _fgPollTimer.Tick += (s, e) => UpdateForegroundWindowDisplay();
            if (!_startHidden)
            {
                _fgPollTimer.Start();
            }

            // Auto-refresh windows tab ONLY when tab 1 is open and window is visible
            _windowsRefreshTimer = new Timer();
            _windowsRefreshTimer.Interval = 3000;
            _windowsRefreshTimer.Tick += (s, e) =>
            {
                if (Visible && _tabWindowsPanel.Visible && WindowState != FormWindowState.Minimized)
                {
                    RefreshWindowsList();
                }
            };

            if (_startHidden)
            {
                Opacity = 0;
                ShowInTaskbar = false;
                Win32.TrimProcessMemory();
            }

            if (ConfigManager.Current.AutoCheckUpdates)
            {
                TriggerUpdateCheck(true);
            }
        }

        protected override void SetVisibleCore(bool value)
        {
            if (_startHidden)
            {
                // Keep hidden on initial startup without destroying or recreating any hotkey handles
                base.SetVisibleCore(false);
                return;
            }
            base.SetVisibleCore(value);
        }

        private static Icon LoadAppIcon(int preferredSize)
        {
            // 1. Load directly from embedded manifest resource inside BorderlessForge.exe (always works for standalone portable .exe!)
            try
            {
                var asm = System.Reflection.Assembly.GetExecutingAssembly();
                using (Stream s = asm.GetManifestResourceStream("app.ico"))
                {
                    if (s != null)
                    {
                        using (Icon full = new Icon(s))
                        {
                            return new Icon(full, new Size(preferredSize, preferredSize));
                        }
                    }
                }
            }
            catch {}

            // 2. Fallback: extract Win32 icon resource embedded into PE header (/win32icon)
            try
            {
                Icon assoc = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (assoc != null) return assoc;
            }
            catch {}

            // 3. Fallback: local app.ico file next to .exe
            try
            {
                string icoPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "app.ico");
                if (File.Exists(icoPath))
                {
                    return new Icon(icoPath, preferredSize, preferredSize);
                }
            }
            catch {}

            return SystemIcons.Application;
        }

        private void InitializeComponent()
        {
            Text = "BorderlessForge v" + AutoUpdater.CurrentVersionString + " — Полноэкранное окно для любых игр";
            Width = 860;
            Height = 650;
            MinimumSize = new Size(800, 580);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = ColBg;
            ForeColor = ColText;
            Font = new Font("Segoe UI", 9f, FontStyle.Regular);
            KeyPreview = true;
            KeyDown += OnFormKeyDown;

            try { Icon = LoadAppIcon(32); } catch {}

            // Top Header Panel
            Panel pnlHeader = new Panel
            {
                Dock = DockStyle.Top,
                Height = 65,
                BackColor = Color.FromArgb(14, 15, 19),
                Padding = new Padding(20, 10, 20, 10)
            };
            pnlHeader.Paint += (s, pe) =>
            {
                using (Pen p = new Pen(ColCardBorder))
                {
                    pe.Graphics.DrawLine(p, 0, pnlHeader.Height - 1, pnlHeader.Width, pnlHeader.Height - 1);
                }
            };

            _lblAppTitle = new Label
            {
                Text = "BorderlessForge  v" + AutoUpdater.CurrentVersionString,
                Font = new Font("Segoe UI", 14.5f, FontStyle.Bold),
                ForeColor = Color.White,
                AutoSize = true,
                Location = new Point(18, 10)
            };

            _lblAppSubtitle = new Label
            {
                Text = "Универсальный режим \"Полноэкранное окно\" для любых игр",
                Font = new Font("Segoe UI", 8.5f),
                ForeColor = ColSubText,
                AutoSize = true,
                Location = new Point(20, 38)
            };

            // Update Notification Badge in Header (hidden until an update is found)
            _btnUpdateHeaderBadge = CreateStyledButton("⬆ Обновить", Color.FromArgb(30, 56, 40), ColSuccess, 130, 32);
            _btnUpdateHeaderBadge.Location = new Point(Width - 505, 16);
            _btnUpdateHeaderBadge.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _btnUpdateHeaderBadge.Visible = false;
            _btnUpdateHeaderBadge.Click += (s, e) => PromptAndInstallUpdate(_pendingUpdate);

            // Help Button
            _btnHelp = CreateStyledButton("❓ Как пользоваться", Color.FromArgb(36, 40, 56), ColAccent, 155, 32);
            _btnHelp.Location = new Point(Width - 365, 16);
            _btnHelp.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _btnHelp.Click += (s, e) => ShowHelpDialog();

            // Admin Badge Button
            bool isAdmin = IsRunningAsAdmin();
            _btnAdminBadge = CreateStyledButton(
                isAdmin ? "🛡️ Администратор" : "🛡️ Запустить от Админа",
                isAdmin ? Color.FromArgb(35, 45, 40) : Color.FromArgb(45, 30, 30),
                isAdmin ? ColSuccess : ColDanger,
                180, 32
            );
            _btnAdminBadge.Location = new Point(Width - 200, 16);
            _btnAdminBadge.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            if (!isAdmin)
            {
                _btnAdminBadge.Click += (s, e) => RestartAsAdmin();
            }

            pnlHeader.Controls.Add(_lblAppTitle);
            pnlHeader.Controls.Add(_lblAppSubtitle);
            pnlHeader.Controls.Add(_btnUpdateHeaderBadge);
            pnlHeader.Controls.Add(_btnHelp);
            pnlHeader.Controls.Add(_btnAdminBadge);

            // Tab Bar
            _tabBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 44,
                BackColor = Color.FromArgb(17, 18, 23),
                Padding = new Padding(18, 4, 18, 0)
            };
            _tabBar.Paint += (s, pe) =>
            {
                using (Pen p = new Pen(ColCardBorder))
                {
                    pe.Graphics.DrawLine(p, 0, _tabBar.Height - 1, _tabBar.Width, _tabBar.Height - 1);
                }
            };

            _btnTabQuickLaunch = CreateTabButton("🚀 Быстрый запуск", 0);
            _btnTabWindows = CreateTabButton("🎮 Окна приложений", 1);
            _btnTabRules = CreateTabButton("⭐ Авто-правила", 2);
            _btnTabSettings = CreateTabButton("⚙ Настройки", 3);

            _tabBar.Controls.Add(_btnTabQuickLaunch);
            _tabBar.Controls.Add(_btnTabWindows);
            _tabBar.Controls.Add(_btnTabRules);
            _tabBar.Controls.Add(_btnTabSettings);

            // Content Panel (Hosts tabs)
            _panelContent = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = ColBg,
                Padding = new Padding(18, 12, 18, 12)
            };

            BuildQuickLaunchTab();
            BuildWindowsTab();
            BuildRulesTab();
            BuildSettingsTab();

            _panelContent.Controls.Add(_tabQuickLaunchPanel);
            _panelContent.Controls.Add(_tabWindowsPanel);
            _panelContent.Controls.Add(_tabRulesPanel);
            _panelContent.Controls.Add(_tabSettingsPanel);

            Controls.Add(_panelContent);
            Controls.Add(_tabBar);
            Controls.Add(pnlHeader);

            SwitchTab(0);
            SetupSystemTray();

            FormClosing += OnFormClosingHandler;
            Resize += (s, e) =>
            {
                if (WindowState == FormWindowState.Minimized)
                {
                    if (_fgPollTimer != null) _fgPollTimer.Stop();
                    if (_windowsRefreshTimer != null) _windowsRefreshTimer.Stop();
                    Win32.TrimProcessMemory();
                }
                else
                {
                    if (_fgPollTimer != null) _fgPollTimer.Start();
                    if (_tabWindowsPanel != null && _tabWindowsPanel.Visible)
                    {
                        if (_windowsRefreshTimer != null) _windowsRefreshTimer.Start();
                    }
                }
            };
        }

        private void ShowHelpDialog()
        {
            using (HelpDialog dlg = new HelpDialog())
            {
                dlg.ShowDialog(this);
            }
        }

        #region TAB BUILDERS

        private void BuildQuickLaunchTab()
        {
            _tabQuickLaunchPanel = new Panel { Dock = DockStyle.Fill, Visible = true, AutoScroll = true };

            // Card 1: Window Restoration and Hotkey Guidance
            Panel cardFg = CreateCardPanel(50, 120);
            cardFg.Dock = DockStyle.Top;

            Label lblFgTitle = new Label
            {
                Text = "⚡ ВОССТАНОВЛЕНИЕ ОКОН И ГОРЯЧИЕ КЛАВИШИ",
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                ForeColor = ColAccent,
                Location = new Point(16, 12),
                AutoSize = true
            };

            _lblForegroundInfo = new Label
            {
                Text = "🎮 Чтобы развернуть игру без рамок, нажмите горячую клавишу внутри игры",
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                ForeColor = Color.White,
                Location = new Point(16, 32),
                Size = new Size(680, 22),
                AutoEllipsis = true
            };

            _lblActiveBorderlessCount = new Label
            {
                Text = "Сейчас в режиме Borderless: 0 окон",
                Font = new Font("Segoe UI", 8.5f),
                ForeColor = ColSubText,
                Location = new Point(16, 54),
                AutoSize = true
            };

            _btnRestoreAll = CreateStyledButton("↩ Восстановить все окна", Color.FromArgb(48, 54, 76), Color.White, 220, 36);
            _btnRestoreAll.Location = new Point(16, 74);
            _btnRestoreAll.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            _btnRestoreAll.Click += (s, e) =>
            {
                int count = WindowController.RestoreAllWindows();
                RefreshWindowsList();
                UpdateBorderlessCountDisplay();
                if (count > 0)
                {
                    MessageBox.Show(
                        string.Format("Успешно восстановлено окон: {0}.\nВсе окна возвращены в нормальный оконный режим с рамками.", count),
                        "Окна восстановлены",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information
                    );
                }
                else
                {
                    MessageBox.Show(
                        "Сейчас нет окон, находящихся в режиме Borderless.",
                        "Информация",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information
                    );
                }
            };

            _btnQuickRestoreFg = CreateStyledButton("↩ Восстановить последнее активное", Color.FromArgb(36, 38, 48), ColText, 250, 36);
            _btnQuickRestoreFg.Location = new Point(245, 74);
            _btnQuickRestoreFg.Click += (s, e) =>
            {
                IntPtr fg = Win32.GetForegroundWindow();
                uint currentPid = (uint)Process.GetCurrentProcess().Id;
                uint fgPid;
                Win32.GetWindowThreadProcessId(fg, out fgPid);

                if (fg != IntPtr.Zero && fgPid != currentPid)
                {
                    WindowController.RestoreWindow(fg);
                    RefreshWindowsList();
                    UpdateBorderlessCountDisplay();
                }
                else
                {
                    var tracked = WindowController.TrackedWindows;
                    if (tracked.Count > 0)
                    {
                        var enumerator = tracked.GetEnumerator();
                        if (enumerator.MoveNext())
                        {
                            WindowController.RestoreWindow(enumerator.Current.Handle);
                            RefreshWindowsList();
                            UpdateBorderlessCountDisplay();
                        }
                    }
                }
            };

            cardFg.Controls.Add(lblFgTitle);
            cardFg.Controls.Add(_lblForegroundInfo);
            cardFg.Controls.Add(_lblActiveBorderlessCount);
            cardFg.Controls.Add(_btnRestoreAll);
            cardFg.Controls.Add(_btnQuickRestoreFg);

            // Card 2: Launch Game from Executable
            Panel spacer = new Panel { Dock = DockStyle.Top, Height = 12 };

            Panel cardLaunch = CreateCardPanel(50, 240);
            cardLaunch.Dock = DockStyle.Top;

            Label lblLaunchTitle = new Label
            {
                Text = "🚀 ЗАПУСТИТЬ ИГРУ / ПРИЛОЖЕНИЕ В БОРДЕРЛЕССЕ",
                Font = new Font("Segoe UI", 8f, FontStyle.Bold),
                ForeColor = ColSuccess,
                Location = new Point(16, 12),
                AutoSize = true
            };

            Label lblPath = new Label
            {
                Text = "Путь к игре (.exe) или ярлыку:",
                Font = new Font("Segoe UI", 8.5f),
                ForeColor = ColSubText,
                Location = new Point(16, 34),
                AutoSize = true
            };

            _txtExePath = new TextBox
            {
                Location = new Point(16, 54),
                Width = 590,
                Height = 28,
                BackColor = ColInput,
                ForeColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Segoe UI", 9.5f)
            };
            _txtExePath.AllowDrop = true;
            _txtExePath.DragEnter += (s, e) =>
            {
                if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy;
            };
            _txtExePath.DragDrop += (s, e) =>
            {
                string[] files = (string[])e.Data.GetData(DataFormats.FileDrop);
                if (files != null && files.Length > 0) _txtExePath.Text = files[0];
            };

            Button btnBrowse = CreateStyledButton("📁 Обзор...", Color.FromArgb(36, 38, 48), ColText, 100, 28);
            btnBrowse.Location = new Point(614, 53);
            btnBrowse.Click += (s, e) =>
            {
                using (OpenFileDialog ofd = new OpenFileDialog())
                {
                    ofd.Title = "Выберите исполняемый файл игры";
                    ofd.Filter = "Исполняемые файлы (*.exe;*.lnk;*.bat)|*.exe;*.lnk;*.bat|Все файлы (*.*)|*.*";
                    if (ofd.ShowDialog() == DialogResult.OK)
                    {
                        _txtExePath.Text = ofd.FileName;
                    }
                }
            };

            Label lblArgs = new Label
            {
                Text = "Параметры запуска (необязательно):",
                Font = new Font("Segoe UI", 8.5f),
                ForeColor = ColSubText,
                Location = new Point(16, 88),
                AutoSize = true
            };

            _txtExeArgs = new TextBox
            {
                Location = new Point(16, 108),
                Width = 360,
                Height = 28,
                BackColor = ColInput,
                ForeColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Segoe UI", 9.5f)
            };

            Label lblMon = new Label
            {
                Text = "Целевой монитор:",
                Font = new Font("Segoe UI", 8.5f),
                ForeColor = ColSubText,
                Location = new Point(390, 88),
                AutoSize = true
            };

            _cmbQuickMonitor = new ComboBox
            {
                Location = new Point(390, 108),
                Width = 216,
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = ColInput,
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 9f)
            };

            _btnLaunchGame = CreateStyledButton("🚀 Запустить в Borderless", ColSuccess, Color.White, 230, 36);
            _btnLaunchGame.Location = new Point(16, 146);
            _btnLaunchGame.Font = new Font("Segoe UI", 10f, FontStyle.Bold);
            _btnLaunchGame.Click += OnLaunchGameClicked;

            _btnCreateShortcut = CreateStyledButton("➕ Создать ярлык на рабочем столе", Color.FromArgb(36, 38, 48), ColText, 260, 36);
            _btnCreateShortcut.Location = new Point(255, 146);
            _btnCreateShortcut.Click += OnCreateShortcutClicked;

            _lblLaunchStatus = new Label
            {
                Text = "Статус: Ожидание действия (выберите игру или перетащите файл)",
                Font = new Font("Segoe UI", 8.5f),
                ForeColor = ColSubText,
                Location = new Point(16, 192),
                AutoSize = true
            };

            cardLaunch.Controls.Add(lblLaunchTitle);
            cardLaunch.Controls.Add(lblPath);
            cardLaunch.Controls.Add(_txtExePath);
            cardLaunch.Controls.Add(btnBrowse);
            cardLaunch.Controls.Add(lblArgs);
            cardLaunch.Controls.Add(_txtExeArgs);
            cardLaunch.Controls.Add(lblMon);
            cardLaunch.Controls.Add(_cmbQuickMonitor);
            cardLaunch.Controls.Add(_btnLaunchGame);
            cardLaunch.Controls.Add(_btnCreateShortcut);
            cardLaunch.Controls.Add(_lblLaunchStatus);

            // Card 3: Recent Games
            Panel spacer2 = new Panel { Dock = DockStyle.Top, Height = 12 };

            Panel cardRecent = CreateCardPanel(50, 95);
            cardRecent.Dock = DockStyle.Top;

            Label lblRecentTitle = new Label
            {
                Text = "🕒 НЕДАВНО ЗАПУЩЕННЫЕ ИГРЫ",
                Font = new Font("Segoe UI", 8f, FontStyle.Bold),
                ForeColor = ColSubText,
                Location = new Point(16, 10),
                AutoSize = true
            };

            _pnlRecentGames = new FlowLayoutPanel
            {
                Location = new Point(16, 30),
                Size = new Size(740, 50),
                AutoScroll = true,
                WrapContents = false,
                BackColor = Color.Transparent
            };

            cardRecent.Controls.Add(lblRecentTitle);
            cardRecent.Controls.Add(_pnlRecentGames);

            _tabQuickLaunchPanel.Controls.Add(cardRecent);
            _tabQuickLaunchPanel.Controls.Add(spacer2);
            _tabQuickLaunchPanel.Controls.Add(cardLaunch);
            _tabQuickLaunchPanel.Controls.Add(spacer);
            _tabQuickLaunchPanel.Controls.Add(cardFg);
        }

        private void BuildWindowsTab()
        {
            _tabWindowsPanel = new Panel { Dock = DockStyle.Fill, Visible = false };

            Panel topBar = new Panel { Dock = DockStyle.Top, Height = 42 };

            _txtSearchWindow = new TextBox
            {
                Location = new Point(0, 6),
                Width = 260,
                Height = 28,
                BackColor = ColInput,
                ForeColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Segoe UI", 9.5f)
            };
            _txtSearchWindow.TextChanged += (s, e) => FilterWindowsList();

            Label lblSearch = new Label
            {
                Text = "🔍 Поиск игры...",
                ForeColor = ColSubText,
                Location = new Point(268, 10),
                AutoSize = true
            };

            _btnRefreshWindows = CreateStyledButton("🔄 Обновить", Color.FromArgb(36, 38, 48), ColText, 95, 30);
            _btnRefreshWindows.Location = new Point(Width - 520, 5);
            _btnRefreshWindows.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _btnRefreshWindows.Click += (s, e) => RefreshWindowsList();

            _btnMakeSelectedBorderless = CreateStyledButton("⛶ Выбранное во весь экран", ColAccent, Color.White, 165, 30);
            _btnMakeSelectedBorderless.Location = new Point(Width - 415, 5);
            _btnMakeSelectedBorderless.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _btnMakeSelectedBorderless.Click += (s, e) => ToggleSelectedWindow(true);

            _btnRestoreSelected = CreateStyledButton("↩ Восстановить", Color.FromArgb(36, 38, 48), ColText, 110, 30);
            _btnRestoreSelected.Location = new Point(Width - 240, 5);
            _btnRestoreSelected.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _btnRestoreSelected.Click += (s, e) => ToggleSelectedWindow(false);

            Button btnRestoreAllTab2 = CreateStyledButton("↩ Восстановить ВСЕ", Color.FromArgb(48, 54, 76), Color.White, 140, 30);
            btnRestoreAllTab2.Location = new Point(Width - 120, 5);
            btnRestoreAllTab2.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnRestoreAllTab2.Click += (s, e) =>
            {
                int count = WindowController.RestoreAllWindows();
                RefreshWindowsList();
                if (count > 0)
                {
                    MessageBox.Show(string.Format("Восстановлено окон: {0}", count), "Окна восстановлены", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            };

            topBar.Controls.Add(_txtSearchWindow);
            topBar.Controls.Add(lblSearch);
            topBar.Controls.Add(_btnRefreshWindows);
            topBar.Controls.Add(_btnMakeSelectedBorderless);
            topBar.Controls.Add(_btnRestoreSelected);
            topBar.Controls.Add(btnRestoreAllTab2);

            _lvWindows = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                MultiSelect = false,
                GridLines = false,
                BackColor = ColCard,
                ForeColor = ColText,
                BorderStyle = BorderStyle.None,
                Font = new Font("Segoe UI", 9.5f),
                HeaderStyle = ColumnHeaderStyle.Nonclickable
            };

            _lvWindows.Columns.Add("Приложение (Окно)", 340);
            _lvWindows.Columns.Add("Процесс", 130);
            _lvWindows.Columns.Add("PID", 65);
            _lvWindows.Columns.Add("Разрешение", 100);
            _lvWindows.Columns.Add("Статус", 110);

            _lvWindows.DoubleClick += (s, e) => ToggleSelectedWindow(null);

            Panel bottomBar = new Panel { Dock = DockStyle.Bottom, Height = 40, Padding = new Padding(0, 6, 0, 0) };

            _btnAddSelectedToRules = CreateStyledButton("⭐ Добавить выбранный процесс в Авто-список", Color.FromArgb(36, 38, 48), ColText, 320, 28);
            _btnAddSelectedToRules.Click += (s, e) =>
            {
                if (_lvWindows.SelectedItems.Count > 0)
                {
                    WindowInfo info = _lvWindows.SelectedItems[0].Tag as WindowInfo;
                    if (info != null)
                    {
                        AddAutoRule(info.ProcessName + ".exe");
                        MessageBox.Show(
                            string.Format("Процесс '{0}.exe' добавлен в Авто-правила!\nТеперь он будет разворачиваться автоматически.", info.ProcessName),
                            "Авто-правило добавлено",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Information
                        );
                    }
                }
            };

            Label lblHintDblClick = new Label
            {
                Text = "Двойной клик по строке мгновенно разворачивает или восстанавливает окно.",
                ForeColor = ColSubText,
                Font = new Font("Segoe UI", 8.5f),
                Location = new Point(335, 12),
                AutoSize = true
            };

            bottomBar.Controls.Add(_btnAddSelectedToRules);
            bottomBar.Controls.Add(lblHintDblClick);

            _tabWindowsPanel.Controls.Add(_lvWindows);
            _tabWindowsPanel.Controls.Add(topBar);
            _tabWindowsPanel.Controls.Add(bottomBar);
        }

        private void BuildRulesTab()
        {
            _tabRulesPanel = new Panel { Dock = DockStyle.Fill, Visible = false };

            Panel cardRules = CreateCardPanel(50, 430);
            cardRules.Dock = DockStyle.Fill;

            Label lblTitle = new Label
            {
                Text = "⭐ АВТО-ПРАВИЛА ДЛЯ ЛЮБИМЫХ ИГР",
                Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                ForeColor = ColAccent,
                Location = new Point(16, 14),
                AutoSize = true
            };

            Label lblDesc = new Label
            {
                Text = "Игры из этого списка будут автоматически разворачиваться в полноэкранное окно сразу после запуска,\nбез необходимости нажимать горячие клавиши.",
                Font = new Font("Segoe UI", 8.5f),
                ForeColor = ColSubText,
                Location = new Point(16, 36),
                AutoSize = true
            };

            _chkAutoWatcherEnable = new CheckBox
            {
                Text = "Включить фоновое авто-отслеживание",
                Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                ForeColor = ColSuccess,
                Checked = true,
                Location = new Point(16, 75),
                AutoSize = true
            };
            _chkAutoWatcherEnable.CheckedChanged += (s, e) =>
            {
                AutoWatcher.IsEnabled = _chkAutoWatcherEnable.Checked;
            };

            _lbRules = new ListBox
            {
                Location = new Point(16, 105),
                Size = new Size(420, 260),
                BackColor = ColInput,
                ForeColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Segoe UI", 10f)
            };

            Label lblAddPrompt = new Label
            {
                Text = "Имя исполняемого файла игры (например, hl2.exe):",
                Font = new Font("Segoe UI", 8.5f),
                ForeColor = ColSubText,
                Location = new Point(450, 105),
                AutoSize = true
            };

            _txtNewRule = new TextBox
            {
                Location = new Point(450, 126),
                Width = 240,
                Height = 28,
                BackColor = ColInput,
                ForeColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Segoe UI", 9.5f)
            };

            _btnAddRule = CreateStyledButton("➕ Добавить", ColAccent, Color.White, 115, 30);
            _btnAddRule.Location = new Point(450, 162);
            _btnAddRule.Click += (s, e) =>
            {
                if (!string.IsNullOrEmpty(_txtNewRule.Text.Trim()))
                {
                    AddAutoRule(_txtNewRule.Text.Trim());
                    _txtNewRule.Clear();
                }
            };

            _btnBrowseRuleExe = CreateStyledButton("📁 Выбрать .exe...", Color.FromArgb(36, 38, 48), ColText, 118, 30);
            _btnBrowseRuleExe.Location = new Point(572, 162);
            _btnBrowseRuleExe.Click += (s, e) =>
            {
                using (OpenFileDialog ofd = new OpenFileDialog())
                {
                    ofd.Title = "Выберите .exe игры для авто-списка";
                    ofd.Filter = "Исполняемые файлы (*.exe)|*.exe|Все файлы (*.*)|*.*";
                    if (ofd.ShowDialog() == DialogResult.OK)
                    {
                        string fn = Path.GetFileName(ofd.FileName);
                        AddAutoRule(fn);
                    }
                }
            };

            _btnRemoveRule = CreateStyledButton("➖ Удалить выбранное", ColDanger, Color.White, 160, 30);
            _btnRemoveRule.Location = new Point(450, 204);
            _btnRemoveRule.Click += (s, e) =>
            {
                if (_lbRules.SelectedItem != null)
                {
                    string item = _lbRules.SelectedItem.ToString();
                    ConfigManager.Current.AutoRules.Remove(item);
                    ConfigManager.Save();
                    RefreshRulesList();
                }
            };

            cardRules.Controls.Add(lblTitle);
            cardRules.Controls.Add(lblDesc);
            cardRules.Controls.Add(_chkAutoWatcherEnable);
            cardRules.Controls.Add(_lbRules);
            cardRules.Controls.Add(lblAddPrompt);
            cardRules.Controls.Add(_txtNewRule);
            cardRules.Controls.Add(_btnAddRule);
            cardRules.Controls.Add(_btnBrowseRuleExe);
            cardRules.Controls.Add(_btnRemoveRule);

            _tabRulesPanel.Controls.Add(cardRules);
        }

        private void BuildSettingsTab()
        {
            _tabSettingsPanel = new Panel { Dock = DockStyle.Fill, Visible = false, AutoScroll = true };

            Panel cardSettings = CreateCardPanel(50, 650);
            cardSettings.Dock = DockStyle.Top;

            Label lblTitle = new Label
            {
                Text = "⚙ НАСТРОЙКИ ГОРЯЧИХ КЛАВИШ И ПРИЛОЖЕНИЯ",
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                ForeColor = ColAccent,
                Location = new Point(16, 14),
                AutoSize = true
            };

            // Section 1: Primary Hotkey
            Label lblSecHk1 = new Label
            {
                Text = "1. ОСНОВНАЯ ГОРЯЧАЯ КЛАВИША",
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                ForeColor = ColText,
                Location = new Point(16, 42),
                AutoSize = true
            };

            _chkHk1Ctrl = new CheckBox { Text = "Ctrl", Location = new Point(20, 66), AutoSize = true, ForeColor = ColText };
            _chkHk1Alt = new CheckBox { Text = "Alt", Location = new Point(75, 66), AutoSize = true, ForeColor = ColText };
            _chkHk1Shift = new CheckBox { Text = "Shift", Location = new Point(125, 66), AutoSize = true, ForeColor = ColText };
            _chkHk1Win = new CheckBox { Text = "Win", Location = new Point(185, 66), AutoSize = true, ForeColor = ColText };

            Label lblPlus1 = new Label { Text = "+", Location = new Point(240, 66), AutoSize = true, ForeColor = ColSubText, Font = new Font("Segoe UI", 10f, FontStyle.Bold) };

            _cmbHk1Key = new ComboBox
            {
                Location = new Point(260, 64),
                Width = 130,
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = ColInput,
                ForeColor = Color.White
            };
            PopulateKeysCombo(_cmbHk1Key);

            _btnCaptureHk1 = CreateStyledButton("⌨ Захватить нажатие", Color.FromArgb(36, 40, 56), ColAccent, 160, 27);
            _btnCaptureHk1.Location = new Point(400, 63);
            _btnCaptureHk1.Click += (s, e) =>
            {
                _capturingHk1 = true;
                _capturingHk2 = false;
                _btnCaptureHk1.Text = "Нажмите клавиши...";
                _btnCaptureHk1.BackColor = ColAccent;
                _btnCaptureHk1.ForeColor = Color.White;
            };

            _lblHk1Preview = new Label
            {
                Text = "Текущая: [ Alt + F11 ]",
                Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                ForeColor = ColSuccess,
                Location = new Point(570, 67),
                AutoSize = true
            };

            cardSettings.Controls.Add(lblSecHk1);
            cardSettings.Controls.Add(_chkHk1Ctrl);
            cardSettings.Controls.Add(_chkHk1Alt);
            cardSettings.Controls.Add(_chkHk1Shift);
            cardSettings.Controls.Add(_chkHk1Win);
            cardSettings.Controls.Add(lblPlus1);
            cardSettings.Controls.Add(_cmbHk1Key);
            cardSettings.Controls.Add(_btnCaptureHk1);
            cardSettings.Controls.Add(_lblHk1Preview);

            // Section 2: Secondary Hotkey
            Label lblSecHk2 = new Label
            {
                Text = "2. ДОПОЛНИТЕЛЬНАЯ ГОРЯЧАЯ КЛАВИША",
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                ForeColor = ColText,
                Location = new Point(16, 108),
                AutoSize = true
            };

            _chkHk2Enabled = new CheckBox
            {
                Text = "Включить",
                Location = new Point(20, 132),
                AutoSize = true,
                ForeColor = ColSuccess,
                Font = new Font("Segoe UI", 9f, FontStyle.Bold)
            };

            _chkHk2Ctrl = new CheckBox { Text = "Ctrl", Location = new Point(105, 132), AutoSize = true, ForeColor = ColText };
            _chkHk2Alt = new CheckBox { Text = "Alt", Location = new Point(155, 132), AutoSize = true, ForeColor = ColText };
            _chkHk2Shift = new CheckBox { Text = "Shift", Location = new Point(205, 132), AutoSize = true, ForeColor = ColText };
            _chkHk2Win = new CheckBox { Text = "Win", Location = new Point(265, 132), AutoSize = true, ForeColor = ColText };

            Label lblPlus2 = new Label { Text = "+", Location = new Point(320, 132), AutoSize = true, ForeColor = ColSubText, Font = new Font("Segoe UI", 10f, FontStyle.Bold) };

            _cmbHk2Key = new ComboBox
            {
                Location = new Point(340, 130),
                Width = 130,
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = ColInput,
                ForeColor = Color.White
            };
            PopulateKeysCombo(_cmbHk2Key);

            _btnCaptureHk2 = CreateStyledButton("⌨ Захватить нажатие", Color.FromArgb(36, 40, 56), ColAccent, 160, 27);
            _btnCaptureHk2.Location = new Point(480, 129);
            _btnCaptureHk2.Click += (s, e) =>
            {
                _capturingHk2 = true;
                _capturingHk1 = false;
                _btnCaptureHk2.Text = "Нажмите клавиши...";
                _btnCaptureHk2.BackColor = ColAccent;
                _btnCaptureHk2.ForeColor = Color.White;
            };

            _lblHk2Preview = new Label
            {
                Text = "Текущая: [ Ctrl + Alt + F ]",
                Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                ForeColor = ColSuccess,
                Location = new Point(650, 133),
                AutoSize = true
            };

            _btnSaveHotkeys = CreateStyledButton("💾 Применить и сохранить горячие клавиши", ColAccent, Color.White, 310, 32);
            _btnSaveHotkeys.Location = new Point(20, 168);
            _btnSaveHotkeys.Click += OnSaveHotkeysClicked;

            _lblHotkeySaveStatus = new Label
            {
                Text = "",
                Font = new Font("Segoe UI", 9f),
                ForeColor = ColSuccess,
                Location = new Point(340, 175),
                AutoSize = true
            };

            cardSettings.Controls.Add(lblSecHk2);
            cardSettings.Controls.Add(_chkHk2Enabled);
            cardSettings.Controls.Add(_chkHk2Ctrl);
            cardSettings.Controls.Add(_chkHk2Alt);
            cardSettings.Controls.Add(_chkHk2Shift);
            cardSettings.Controls.Add(_chkHk2Win);
            cardSettings.Controls.Add(lblPlus2);
            cardSettings.Controls.Add(_cmbHk2Key);
            cardSettings.Controls.Add(_btnCaptureHk2);
            cardSettings.Controls.Add(_lblHk2Preview);
            cardSettings.Controls.Add(_btnSaveHotkeys);
            cardSettings.Controls.Add(_lblHotkeySaveStatus);

            // Section 3: Audio & OSD
            Label lblSecFeedback = new Label
            {
                Text = "ОПОВЕЩЕНИЯ И ОБРАТНАЯ СВЯЗЬ",
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                ForeColor = ColSubText,
                Location = new Point(16, 218),
                AutoSize = true
            };

            _chkPlaySound = new CheckBox
            {
                Text = "Звуковой сигнал при переключении режима",
                ForeColor = ColText,
                Location = new Point(20, 240),
                AutoSize = true
            };
            _chkPlaySound.CheckedChanged += (s, e) =>
            {
                ConfigManager.Current.PlaySound = _chkPlaySound.Checked;
                ConfigManager.Save();
            };

            _chkShowOsd = new CheckBox
            {
                Text = "Всплывающее OSD-уведомление поверх игры при нажатии клавиши",
                ForeColor = ColText,
                Location = new Point(20, 264),
                AutoSize = true
            };
            _chkShowOsd.CheckedChanged += (s, e) =>
            {
                ConfigManager.Current.ShowNotification = _chkShowOsd.Checked;
                ConfigManager.Save();
            };

            // Section 4: System & Startup
            Label lblSecSys = new Label
            {
                Text = "СИСТЕМА И ЗАПУСК",
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                ForeColor = ColSubText,
                Location = new Point(16, 302),
                AutoSize = true
            };

            _chkStartWithWindows = new CheckBox
            {
                Text = "Запускать BorderlessForge вместе с Windows",
                ForeColor = ColText,
                Location = new Point(20, 324),
                AutoSize = true
            };
            _chkStartWithWindows.CheckedChanged += (s, e) =>
            {
                ConfigManager.SetAutostart(_chkStartWithWindows.Checked);
            };

            _chkStartMinimized = new CheckBox
            {
                Text = "Запускать свернутым в трей",
                ForeColor = ColText,
                Location = new Point(20, 348),
                AutoSize = true
            };
            _chkStartMinimized.CheckedChanged += (s, e) =>
            {
                ConfigManager.Current.StartMinimized = _chkStartMinimized.Checked;
                ConfigManager.Save();
            };

            _chkCloseToTray = new CheckBox
            {
                Text = "Сворачивать в трей при нажатии на крестик (закрытие окна)",
                ForeColor = ColText,
                Checked = true,
                Location = new Point(20, 372),
                AutoSize = true
            };

            _chkForceTopMost = new CheckBox
            {
                Text = "Режим \"Поверх всех окон\" (Force TopMost — для упрямых игр)",
                ForeColor = ColText,
                Location = new Point(20, 396),
                AutoSize = true
            };
            _chkForceTopMost.CheckedChanged += (s, e) =>
            {
                ConfigManager.Current.ForceTopMost = _chkForceTopMost.Checked;
                ConfigManager.Save();
            };

            Label lblMon = new Label
            {
                Text = "Монитор по умолчанию для игр:",
                Font = new Font("Segoe UI", 8.5f),
                ForeColor = ColText,
                Location = new Point(20, 430),
                AutoSize = true
            };

            _cmbDefaultMonitor = new ComboBox
            {
                Location = new Point(230, 427),
                Width = 240,
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = ColInput,
                ForeColor = Color.White
            };
            _cmbDefaultMonitor.SelectedIndexChanged += (s, e) =>
            {
                ConfigManager.Current.TargetMonitorIndex = _cmbDefaultMonitor.SelectedIndex - 1;
                ConfigManager.Save();
            };

            _btnRestartAdminSettings = CreateStyledButton("🛡️ Перезапустить с правами Администратора", Color.FromArgb(40, 42, 55), ColAccent, 320, 32);
            _btnRestartAdminSettings.Location = new Point(20, 466);
            _btnRestartAdminSettings.Click += (s, e) => RestartAsAdmin();

            // Section 5: Auto-Update
            Label lblSecUpdates = new Label
            {
                Text = "ОБНОВЛЕНИЯ (GITHUB RELEASES)",
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                ForeColor = ColSubText,
                Location = new Point(16, 514),
                AutoSize = true
            };

            _chkAutoCheckUpdates = new CheckBox
            {
                Text = "Автоматически проверять наличие новых версий при запуске",
                ForeColor = ColText,
                Location = new Point(20, 536),
                AutoSize = true
            };
            _chkAutoCheckUpdates.CheckedChanged += (s, e) =>
            {
                ConfigManager.Current.AutoCheckUpdates = _chkAutoCheckUpdates.Checked;
                ConfigManager.Save();
            };

            _btnCheckUpdatesSettings = CreateStyledButton("🔄 Проверить обновления", Color.FromArgb(36, 40, 56), ColSuccess, 210, 32);
            _btnCheckUpdatesSettings.Location = new Point(20, 566);
            _btnCheckUpdatesSettings.Click += (s, e) => TriggerUpdateCheck(false);

            _lblUpdateStatus = new Label
            {
                Text = "Текущая версия: v" + AutoUpdater.CurrentVersionString,
                Font = new Font("Segoe UI", 9f),
                ForeColor = ColSubText,
                Location = new Point(242, 573),
                AutoSize = true
            };

            cardSettings.Controls.Add(lblTitle);
            cardSettings.Controls.Add(lblSecFeedback);
            cardSettings.Controls.Add(_chkPlaySound);
            cardSettings.Controls.Add(_chkShowOsd);
            cardSettings.Controls.Add(lblSecSys);
            cardSettings.Controls.Add(_chkStartWithWindows);
            cardSettings.Controls.Add(_chkStartMinimized);
            cardSettings.Controls.Add(_chkCloseToTray);
            cardSettings.Controls.Add(_chkForceTopMost);
            cardSettings.Controls.Add(lblMon);
            cardSettings.Controls.Add(_cmbDefaultMonitor);
            cardSettings.Controls.Add(_btnRestartAdminSettings);
            cardSettings.Controls.Add(lblSecUpdates);
            cardSettings.Controls.Add(_chkAutoCheckUpdates);
            cardSettings.Controls.Add(_btnCheckUpdatesSettings);
            cardSettings.Controls.Add(_lblUpdateStatus);

            _tabSettingsPanel.Controls.Add(cardSettings);
        }

        private void PopulateKeysCombo(ComboBox cmb)
        {
            cmb.Items.Clear();
            Keys[] keys = new Keys[]
            {
                Keys.F1, Keys.F2, Keys.F3, Keys.F4, Keys.F5, Keys.F6,
                Keys.F7, Keys.F8, Keys.F9, Keys.F10, Keys.F11, Keys.F12,
                Keys.A, Keys.B, Keys.C, Keys.D, Keys.E, Keys.F, Keys.G, Keys.H,
                Keys.I, Keys.J, Keys.K, Keys.L, Keys.M, Keys.N, Keys.O, Keys.P,
                Keys.Q, Keys.R, Keys.S, Keys.T, Keys.U, Keys.V, Keys.W, Keys.X, Keys.Y, Keys.Z,
                Keys.D0, Keys.D1, Keys.D2, Keys.D3, Keys.D4, Keys.D5, Keys.D6, Keys.D7, Keys.D8, Keys.D9,
                Keys.Enter, Keys.Space, Keys.Tab, Keys.Back, Keys.Insert, Keys.Delete,
                Keys.Home, Keys.End, Keys.PageUp, Keys.PageDown, Keys.Escape,
                Keys.Oemtilde, Keys.OemMinus, Keys.Oemplus
            };

            foreach (var k in keys)
            {
                cmb.Items.Add(new KeyItem(k));
            }
        }

        private class KeyItem
        {
            public Keys Key { get; private set; }
            public KeyItem(Keys k) { Key = k; }
            public override string ToString()
            {
                switch (Key)
                {
                    case Keys.D0: return "0";
                    case Keys.D1: return "1";
                    case Keys.D2: return "2";
                    case Keys.D3: return "3";
                    case Keys.D4: return "4";
                    case Keys.D5: return "5";
                    case Keys.D6: return "6";
                    case Keys.D7: return "7";
                    case Keys.D8: return "8";
                    case Keys.D9: return "9";
                    case Keys.Oemtilde: return "~ (Тильда)";
                    case Keys.OemMinus: return "- (Минус)";
                    case Keys.Oemplus: return "= (Плюс)";
                    default: return Key.ToString();
                }
            }
        }

        private void OnFormKeyDown(object sender, KeyEventArgs e)
        {
            if (_capturingHk1)
            {
                if (IsPureModifier(e.KeyCode)) return;

                _chkHk1Ctrl.Checked = e.Control;
                _chkHk1Alt.Checked = e.Alt;
                _chkHk1Shift.Checked = e.Shift;
                SelectKeyInCombo(_cmbHk1Key, e.KeyCode);

                _capturingHk1 = false;
                _btnCaptureHk1.Text = "⌨ Захватить нажатие";
                _btnCaptureHk1.BackColor = Color.FromArgb(36, 40, 56);
                _btnCaptureHk1.ForeColor = ColAccent;
                UpdateHotkeyPreviews();
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
            else if (_capturingHk2)
            {
                if (IsPureModifier(e.KeyCode)) return;

                _chkHk2Ctrl.Checked = e.Control;
                _chkHk2Alt.Checked = e.Alt;
                _chkHk2Shift.Checked = e.Shift;
                SelectKeyInCombo(_cmbHk2Key, e.KeyCode);

                _capturingHk2 = false;
                _btnCaptureHk2.Text = "⌨ Захватить нажатие";
                _btnCaptureHk2.BackColor = Color.FromArgb(36, 40, 56);
                _btnCaptureHk2.ForeColor = ColAccent;
                UpdateHotkeyPreviews();
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
        }

        private bool IsPureModifier(Keys k)
        {
            return k == Keys.ControlKey || k == Keys.LControlKey || k == Keys.RControlKey ||
                   k == Keys.Menu || k == Keys.Alt ||
                   k == Keys.ShiftKey || k == Keys.LShiftKey || k == Keys.RShiftKey ||
                   k == Keys.LWin || k == Keys.RWin;
        }

        private void SelectKeyInCombo(ComboBox cmb, Keys k)
        {
            for (int i = 0; i < cmb.Items.Count; i++)
            {
                KeyItem ki = cmb.Items[i] as KeyItem;
                if (ki != null && ki.Key == k)
                {
                    cmb.SelectedIndex = i;
                    return;
                }
            }
        }

        private void OnSaveHotkeysClicked(object sender, EventArgs e)
        {
            // Save Primary
            KeyItem k1 = _cmbHk1Key.SelectedItem as KeyItem;
            ConfigManager.Current.PrimaryHotkey.Ctrl = _chkHk1Ctrl.Checked;
            ConfigManager.Current.PrimaryHotkey.Alt = _chkHk1Alt.Checked;
            ConfigManager.Current.PrimaryHotkey.Shift = _chkHk1Shift.Checked;
            ConfigManager.Current.PrimaryHotkey.Win = _chkHk1Win.Checked;
            if (k1 != null) ConfigManager.Current.PrimaryHotkey.KeyCode = (int)k1.Key;

            // Save Secondary
            KeyItem k2 = _cmbHk2Key.SelectedItem as KeyItem;
            ConfigManager.Current.SecondaryHotkey.Enabled = _chkHk2Enabled.Checked;
            ConfigManager.Current.SecondaryHotkey.Ctrl = _chkHk2Ctrl.Checked;
            ConfigManager.Current.SecondaryHotkey.Alt = _chkHk2Alt.Checked;
            ConfigManager.Current.SecondaryHotkey.Shift = _chkHk2Shift.Checked;
            ConfigManager.Current.SecondaryHotkey.Win = _chkHk2Win.Checked;
            if (k2 != null) ConfigManager.Current.SecondaryHotkey.KeyCode = (int)k2.Key;

            ConfigManager.Save();
            RegisterGlobalHotkeys();
            UpdateHotkeyPreviews();

            if (_hotkeyReceiver != null && !_hotkeyReceiver.PrimaryRegistered && ConfigManager.Current.PrimaryHotkey.Enabled)
            {
                _lblHotkeySaveStatus.ForeColor = ColDanger;
                _lblHotkeySaveStatus.Text = "⚠️ Комбинация занята другой программой! Выберите другую.";
            }
            else
            {
                _lblHotkeySaveStatus.ForeColor = ColSuccess;
                _lblHotkeySaveStatus.Text = "✅ Горячие клавиши успешно сохранены и активны!";
            }

            Timer clearTimer = new Timer();
            clearTimer.Interval = 3000;
            clearTimer.Tick += (ts, te) =>
            {
                _lblHotkeySaveStatus.Text = "";
                clearTimer.Stop();
                clearTimer.Dispose();
            };
            clearTimer.Start();
        }

        private void UpdateHotkeyPreviews()
        {
            _lblHk1Preview.Text = "Текущая: [ " + ConfigManager.Current.PrimaryHotkey.ToDisplayString() + " ]";
            _lblHk2Preview.Text = "Текущая: [ " + ConfigManager.Current.SecondaryHotkey.ToDisplayString() + " ]";
            if (_lblForegroundInfo != null)
            {
                _lblForegroundInfo.Text = "🎮 Горячая клавиша для игр: " + ConfigManager.Current.PrimaryHotkey.ToDisplayString() + " (нажмите внутри игры)";
            }
        }

        #endregion

        #region TAB SWITCHING & UI HELPERS

        private Button CreateTabButton(string text, int tabIndex)
        {
            Button btn = new Button
            {
                Text = text,
                Width = 150,
                Height = 36,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                ForeColor = ColSubText,
                BackColor = Color.Transparent,
                Cursor = Cursors.Hand,
                TextAlign = ContentAlignment.MiddleCenter,
                Location = new Point(18 + tabIndex * 155, 4)
            };
            btn.FlatAppearance.BorderSize = 0;
            btn.FlatAppearance.MouseOverBackColor = Color.FromArgb(28, 30, 38);
            btn.Click += (s, e) => SwitchTab(tabIndex);
            return btn;
        }

        private void SwitchTab(int tabIndex)
        {
            if (_tabQuickLaunchPanel != null) _tabQuickLaunchPanel.Visible = (tabIndex == 0);
            if (_tabWindowsPanel != null) _tabWindowsPanel.Visible = (tabIndex == 1);
            if (_tabRulesPanel != null) _tabRulesPanel.Visible = (tabIndex == 2);
            if (_tabSettingsPanel != null) _tabSettingsPanel.Visible = (tabIndex == 3);

            if (_btnTabQuickLaunch != null) UpdateButtonTabStyle(_btnTabQuickLaunch, tabIndex == 0);
            if (_btnTabWindows != null) UpdateButtonTabStyle(_btnTabWindows, tabIndex == 1);
            if (_btnTabRules != null) UpdateButtonTabStyle(_btnTabRules, tabIndex == 2);
            if (_btnTabSettings != null) UpdateButtonTabStyle(_btnTabSettings, tabIndex == 3);

            if (tabIndex == 1)
            {
                RefreshWindowsList();
                if (_windowsRefreshTimer != null) _windowsRefreshTimer.Start();
            }
            else
            {
                if (_windowsRefreshTimer != null) _windowsRefreshTimer.Stop();
            }

            if (tabIndex == 2)
            {
                RefreshRulesList();
            }
        }

        private void UpdateButtonTabStyle(Button btn, bool isActive)
        {
            if (isActive)
            {
                btn.ForeColor = Color.White;
                btn.BackColor = Color.FromArgb(32, 34, 44);
            }
            else
            {
                btn.ForeColor = ColSubText;
                btn.BackColor = Color.Transparent;
            }
        }

        private Panel CreateCardPanel(int x, int h)
        {
            Panel p = new Panel
            {
                Height = h,
                BackColor = ColCard,
                Padding = new Padding(16)
            };
            p.Paint += (s, pe) =>
            {
                using (Pen pen = new Pen(ColCardBorder, 1))
                {
                    pe.Graphics.DrawRectangle(pen, 0, 0, p.Width - 1, p.Height - 1);
                }
            };
            return p;
        }

        private Button CreateStyledButton(string text, Color bg, Color fg, int w, int h)
        {
            Button btn = new Button
            {
                Text = text,
                Width = w,
                Height = h,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                ForeColor = fg,
                BackColor = bg,
                Cursor = Cursors.Hand,
                TextAlign = ContentAlignment.MiddleCenter
            };
            btn.FlatAppearance.BorderSize = 0;
            btn.FlatAppearance.MouseOverBackColor = ControlPaint.Light(bg, 0.2f);
            return btn;
        }

        #endregion

        #region EVENT HANDLERS & LOGIC

        private void UpdateForegroundWindowDisplay()
        {
            try
            {
                if (!_tabQuickLaunchPanel.Visible || WindowState == FormWindowState.Minimized) return;

                UpdateBorderlessCountDisplay();

                IntPtr fg = Win32.GetForegroundWindow();
                if (fg == _lastFgHwnd) return;
                _lastFgHwnd = fg;

                uint currentPid = (uint)Process.GetCurrentProcess().Id;
                uint fgPid;
                Win32.GetWindowThreadProcessId(fg, out fgPid);

                if (fg != IntPtr.Zero && fgPid != currentPid)
                {
                    string title = Win32.GetWindowTitle(fg);
                    string proc = WindowController.GetProcessName(fg);
                    bool isBorder = WindowController.IsBorderless(fg);

                    string statusTag = isBorder ? " [🟢 BORDERLESS]" : " [Обычное окно]";
                    string display = string.IsNullOrEmpty(title) ? proc : string.Format("{0} ({1})", title, proc);
                    _lblForegroundInfo.Text = "Внешнее активное окно: " + display + statusTag;
                }
                else
                {
                    string hk = (ConfigManager.Current != null && ConfigManager.Current.PrimaryHotkey != null) 
                        ? ConfigManager.Current.PrimaryHotkey.ToDisplayString() 
                        : "Ctrl + Alt + F";
                    _lblForegroundInfo.Text = "🎮 Горячая клавиша для игр: " + hk + " (нажмите внутри любой игры)";
                }
            }
            catch {}
        }

        private void UpdateBorderlessCountDisplay()
        {
            if (_lblActiveBorderlessCount != null)
            {
                int c = WindowController.TrackedCount;
                _lblActiveBorderlessCount.Text = string.Format("Сейчас в режиме Borderless: {0} {1}", c, c == 1 ? "окно" : (c >= 2 && c <= 4 ? "окна" : "окон"));
            }
        }

        private void RefreshMonitorLists()
        {
            _cmbQuickMonitor.Items.Clear();
            _cmbDefaultMonitor.Items.Clear();

            _cmbQuickMonitor.Items.Add("Автоматически (текущий)");
            _cmbDefaultMonitor.Items.Add("Автоматически (где окно)");

            for (int i = 0; i < Screen.AllScreens.Length; i++)
            {
                Screen s = Screen.AllScreens[i];
                string name = string.Format("Монитор {0} ({1}x{2}){3}",
                    i + 1, s.Bounds.Width, s.Bounds.Height, s.Primary ? " [Основной]" : "");
                _cmbQuickMonitor.Items.Add(name);
                _cmbDefaultMonitor.Items.Add(name);
            }

            _cmbQuickMonitor.SelectedIndex = 0;

            int savedMon = ConfigManager.Current.TargetMonitorIndex + 1;
            if (savedMon >= 0 && savedMon < _cmbDefaultMonitor.Items.Count)
            {
                _cmbDefaultMonitor.SelectedIndex = savedMon;
            }
            else
            {
                _cmbDefaultMonitor.SelectedIndex = 0;
            }
        }

        private void RefreshRecentGamesButtons()
        {
            _pnlRecentGames.Controls.Clear();
            var recent = ConfigManager.Current.RecentGames;
            if (recent == null || recent.Count == 0)
            {
                Label lblEmpty = new Label
                {
                    Text = "Нет недавних игр. Выберите .exe файл выше и нажмите 'Запустить'.",
                    ForeColor = ColSubText,
                    AutoSize = true,
                    Location = new Point(4, 8)
                };
                _pnlRecentGames.Controls.Add(lblEmpty);
                return;
            }

            foreach (var path in recent)
            {
                string p = path;
                string name = Path.GetFileNameWithoutExtension(p);
                Button btn = CreateStyledButton("🎮 " + name, Color.FromArgb(32, 34, 44), ColText, 140, 32);
                btn.Click += (s, e) =>
                {
                    _txtExePath.Text = p;
                };
                _pnlRecentGames.Controls.Add(btn);
            }
        }

        private void OnLaunchGameClicked(object sender, EventArgs e)
        {
            string exe = _txtExePath.Text.Trim();
            if (string.IsNullOrEmpty(exe))
            {
                MessageBox.Show("Пожалуйста, укажите путь к файлу игры (.exe).", "Внимание", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            int monIndex = _cmbQuickMonitor.SelectedIndex - 1;
            _lblLaunchStatus.Text = "Статус: Запуск процесса...";
            _btnLaunchGame.Enabled = false;

            QuickLauncher.LaunchAndBorderlessAsync(
                exe,
                _txtExeArgs.Text.Trim(),
                monIndex,
                status =>
                {
                    BeginInvoke(new Action(() =>
                    {
                        _lblLaunchStatus.Text = "Статус: " + status;
                    }));
                },
                (success, message) =>
                {
                    BeginInvoke(new Action(() =>
                    {
                        _btnLaunchGame.Enabled = true;
                        _lblLaunchStatus.Text = "Статус: " + message;
                        RefreshRecentGamesButtons();
                        RefreshWindowsList();
                    }));
                }
            );
        }

        private void OnCreateShortcutClicked(object sender, EventArgs e)
        {
            string exe = _txtExePath.Text.Trim();
            if (string.IsNullOrEmpty(exe))
            {
                MessageBox.Show("Укажите путь к исполняемому файлу игры, чтобы создать ярлык на рабочем столе.", "Внимание", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string err;
            if (QuickLauncher.CreateDesktopShortcut(exe, out err))
            {
                MessageBox.Show(
                    "Ярлык успешно создан на рабочем столе!\nПри запуске через этот ярлык игра сразу откроется в режиме Fullscreen Window.",
                    "Ярлык готов",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information
                );
            }
            else
            {
                MessageBox.Show("Не удалось создать ярлык: " + err, "Ошибка", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private List<WindowInfo> _cachedWindows = new List<WindowInfo>();

        private void RefreshWindowsList()
        {
            try
            {
                _cachedWindows = WindowController.GetOpenWindows();
                FilterWindowsList();
            }
            catch {}
        }

        private void FilterWindowsList()
        {
            _lvWindows.BeginUpdate();
            _lvWindows.Items.Clear();

            string query = (_txtSearchWindow.Text ?? "").Trim().ToLowerInvariant();

            foreach (var win in _cachedWindows)
            {
                if (!string.IsNullOrEmpty(query))
                {
                    if (!win.Title.ToLowerInvariant().Contains(query) &&
                        !win.ProcessName.ToLowerInvariant().Contains(query))
                    {
                        continue;
                    }
                }

                ListViewItem item = new ListViewItem(win.Title);
                item.SubItems.Add(win.ProcessName + ".exe");
                item.SubItems.Add(win.ProcessId.ToString());
                item.SubItems.Add(string.Format("{0}x{1}", win.Rect.Width, win.Rect.Height));
                item.SubItems.Add(win.IsBorderless ? "🟢 Borderless" : "⬜ Обычное");
                item.Tag = win;

                if (win.IsBorderless)
                {
                    item.BackColor = Color.FromArgb(20, 40, 28);
                }

                _lvWindows.Items.Add(item);
            }

            _lvWindows.EndUpdate();
        }

        private void ToggleSelectedWindow(bool? forceState)
        {
            if (_lvWindows.SelectedItems.Count == 0) return;
            WindowInfo info = _lvWindows.SelectedItems[0].Tag as WindowInfo;
            if (info == null) return;

            if (forceState.HasValue)
            {
                if (forceState.Value)
                    WindowController.MakeBorderless(info.Handle, ConfigManager.Current.TargetMonitorIndex);
                else
                    WindowController.RestoreWindow(info.Handle);
            }
            else
            {
                WindowController.ToggleWindow(info.Handle);
            }

            RefreshWindowsList();
        }

        private void RefreshRulesList()
        {
            _lbRules.Items.Clear();
            var rules = ConfigManager.Current.AutoRules;
            if (rules != null)
            {
                foreach (var r in rules)
                {
                    _lbRules.Items.Add(r);
                }
            }
        }

        private void AddAutoRule(string exeName)
        {
            if (string.IsNullOrEmpty(exeName)) return;
            string clean = exeName.Trim().ToLowerInvariant();
            if (!clean.EndsWith(".exe")) clean += ".exe";

            if (!ConfigManager.Current.AutoRules.Contains(clean))
            {
                ConfigManager.Current.AutoRules.Add(clean);
                ConfigManager.Save();
                RefreshRulesList();
            }
        }

        private void ApplySettingsToUi()
        {
            var s = ConfigManager.Current;
            _chkPlaySound.Checked = s.PlaySound;
            _chkShowOsd.Checked = s.ShowNotification;
            _chkStartWithWindows.Checked = s.StartWithWindows;
            _chkStartMinimized.Checked = s.StartMinimized;
            _chkForceTopMost.Checked = s.ForceTopMost;
            if (_chkAutoCheckUpdates != null) _chkAutoCheckUpdates.Checked = s.AutoCheckUpdates;

            // Load Primary Hotkey
            _chkHk1Ctrl.Checked = s.PrimaryHotkey.Ctrl;
            _chkHk1Alt.Checked = s.PrimaryHotkey.Alt;
            _chkHk1Shift.Checked = s.PrimaryHotkey.Shift;
            _chkHk1Win.Checked = s.PrimaryHotkey.Win;
            SelectKeyInCombo(_cmbHk1Key, (Keys)s.PrimaryHotkey.KeyCode);

            // Load Secondary Hotkey
            _chkHk2Enabled.Checked = s.SecondaryHotkey.Enabled;
            _chkHk2Ctrl.Checked = s.SecondaryHotkey.Ctrl;
            _chkHk2Alt.Checked = s.SecondaryHotkey.Alt;
            _chkHk2Shift.Checked = s.SecondaryHotkey.Shift;
            _chkHk2Win.Checked = s.SecondaryHotkey.Win;
            SelectKeyInCombo(_cmbHk2Key, (Keys)s.SecondaryHotkey.KeyCode);

            UpdateHotkeyPreviews();
        }

        #endregion

        #region HOTKEYS & TRAY

        private void RegisterGlobalHotkeys()
        {
            if (_hotkeyReceiver != null)
            {
                _hotkeyReceiver.RegisterConfiguredHotkeys();
            }
        }

        private void OnGlobalHotkeyTriggered()
        {
            IntPtr fg = Win32.GetForegroundWindow();
            if (fg != IntPtr.Zero && fg != Handle)
            {
                WindowController.ToggleWindow(fg);
                if (Visible && _tabWindowsPanel.Visible && WindowState != FormWindowState.Minimized)
                {
                    RefreshWindowsList();
                }
                if (Visible && _tabQuickLaunchPanel.Visible && WindowState != FormWindowState.Minimized)
                {
                    UpdateBorderlessCountDisplay();
                }
            }
        }

        private void SetupSystemTray()
        {
            _trayMenu = new ContextMenuStrip();
            _trayMenu.BackColor = ColCard;
            _trayMenu.ForeColor = ColText;

            _trayMenu.Items.Add("↩ Восстановить все окна", null, (s, e) =>
            {
                WindowController.RestoreAllWindows();
                RefreshWindowsList();
            });

            _trayMenu.Items.Add("↩ Восстановить активное окно", null, (s, e) =>
            {
                IntPtr fg = Win32.GetForegroundWindow();
                uint currentPid = (uint)Process.GetCurrentProcess().Id;
                uint fgPid;
                Win32.GetWindowThreadProcessId(fg, out fgPid);
                if (fg != IntPtr.Zero && fgPid != currentPid)
                {
                    WindowController.RestoreWindow(fg);
                    RefreshWindowsList();
                }
            });

            _trayMenu.Items.Add(new ToolStripSeparator());

            _trayMenu.Items.Add("🖥️ Открыть BorderlessForge", null, (s, e) =>
            {
                ShowFromTray();
            });

            _trayMenu.Items.Add("📖 Справка и инструкция", null, (s, e) =>
            {
                ShowHelpDialog();
            });

            _trayMenu.Items.Add("⚙ Настройки горячих клавиш", null, (s, e) =>
            {
                ShowFromTray();
                SwitchTab(3);
            });

            _trayMenu.Items.Add("🔄 Проверить обновления (v" + AutoUpdater.CurrentVersionString + ")", null, (s, e) =>
            {
                TriggerUpdateCheck(false);
            });

            _trayMenu.Items.Add(new ToolStripSeparator());

            _trayMenu.Items.Add("❌ Выход", null, (s, e) =>
            {
                _isClosingToTray = false;
                Close();
            });

            _trayIcon = new NotifyIcon
            {
                Text = "BorderlessForge v" + AutoUpdater.CurrentVersionString + " — Fullscreen Window Utility",
                ContextMenuStrip = _trayMenu,
                Icon = LoadAppIcon(16),
                Visible = true
            };

            _trayIcon.DoubleClick += (s, e) => ShowFromTray();
            _trayIcon.BalloonTipClicked += (s, e) =>
            {
                if (_pendingUpdate != null && _pendingUpdate.IsUpdateAvailable)
                {
                    ShowFromTray();
                    PromptAndInstallUpdate(_pendingUpdate);
                }
            };
        }

        public void ShowFromTray()
        {
            _startHidden = false;
            Opacity = 1.0;
            ShowInTaskbar = true;
            Show();
            WindowState = FormWindowState.Normal;
            BringToFront();
            Activate();

            if (_fgPollTimer != null) _fgPollTimer.Start();
            if (_tabWindowsPanel != null && _tabWindowsPanel.Visible)
            {
                RefreshWindowsList();
                if (_windowsRefreshTimer != null) _windowsRefreshTimer.Start();
            }
            UpdateBorderlessCountDisplay();
        }

        private void OnFormClosingHandler(object sender, FormClosingEventArgs e)
        {
            if (_isClosingToTray && _chkCloseToTray.Checked && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                if (_fgPollTimer != null) _fgPollTimer.Stop();
                if (_windowsRefreshTimer != null) _windowsRefreshTimer.Stop();
                Hide();
                Win32.TrimProcessMemory();
                if (ConfigManager.Current.ShowNotification)
                {
                    _trayIcon.ShowBalloonTip(
                        2000,
                        "BorderlessForge",
                        "Приложение свернуто в трей и готово к работе. Нажмите горячую клавишу в любой игре.",
                        ToolTipIcon.Info
                    );
                }
            }
            else
            {
                if (_hotkeyReceiver != null)
                {
                    _hotkeyReceiver.Dispose();
                    _hotkeyReceiver = null;
                }

                if (_trayIcon != null)
                {
                    _trayIcon.Visible = false;
                    _trayIcon.Dispose();
                }
            }
        }

        #endregion

        #region ADMIN PRIVILEGES

        public static bool IsRunningAsAdmin()
        {
            try
            {
                WindowsIdentity identity = WindowsIdentity.GetCurrent();
                WindowsPrincipal principal = new WindowsPrincipal(identity);
                return principal.IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch
            {
                return false;
            }
        }

        public static void RestartAsAdmin()
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = Application.ExecutablePath,
                    UseShellExecute = true,
                    Verb = "runas"
                };
                Process.Start(psi);
                Application.Exit();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Не удалось получить права администратора: " + ex.Message, "Отмена", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        #endregion

        #region AUTO-UPDATER

        private void TriggerUpdateCheck(bool silentIfUpToDate)
        {
            if (_lblUpdateStatus != null && !silentIfUpToDate)
            {
                _lblUpdateStatus.ForeColor = ColSubText;
                _lblUpdateStatus.Text = "Проверка обновлений на GitHub...";
            }
            if (_btnCheckUpdatesSettings != null && !silentIfUpToDate)
            {
                _btnCheckUpdatesSettings.Enabled = false;
            }

            AutoUpdater.CheckForUpdatesAsync((info, err) =>
            {
                if (IsDisposed) return;
                try
                {
                    BeginInvoke(new Action(() =>
                    {
                        if (_btnCheckUpdatesSettings != null) _btnCheckUpdatesSettings.Enabled = true;

                        if (err != null || info == null)
                        {
                            if (!silentIfUpToDate)
                            {
                                if (_lblUpdateStatus != null)
                                {
                                    _lblUpdateStatus.ForeColor = ColDanger;
                                    _lblUpdateStatus.Text = "Ошибка проверки: " + (err ?? "нет ответа");
                                }
                                MessageBox.Show("Не удалось проверить обновления:\n" + err, "BorderlessForge", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            }
                            return;
                        }

                        if (info.IsUpdateAvailable)
                        {
                            _pendingUpdate = info;
                            if (_btnUpdateHeaderBadge != null)
                            {
                                _btnUpdateHeaderBadge.Text = "⬆ Обновить v" + info.LatestVersionString;
                                _btnUpdateHeaderBadge.Visible = true;
                            }
                            if (_lblUpdateStatus != null)
                            {
                                _lblUpdateStatus.ForeColor = ColSuccess;
                                _lblUpdateStatus.Text = "Доступна новая версия: v" + info.LatestVersionString + "!";
                            }

                            if (silentIfUpToDate && (!Visible || WindowState == FormWindowState.Minimized))
                            {
                                if (_trayIcon != null)
                                {
                                    _trayIcon.ShowBalloonTip(
                                        4500,
                                        "Доступно обновление BorderlessForge v" + info.LatestVersionString,
                                        "Нажмите на это уведомление, чтобы автоматически скачать и установить новую версию.",
                                        ToolTipIcon.Info
                                    );
                                }
                            }
                            else
                            {
                                PromptAndInstallUpdate(info);
                            }
                        }
                        else
                        {
                            if (_lblUpdateStatus != null)
                            {
                                _lblUpdateStatus.ForeColor = ColSuccess;
                                _lblUpdateStatus.Text = "✅ Установлена актуальная версия (v" + AutoUpdater.CurrentVersionString + ")";
                            }
                            if (!silentIfUpToDate)
                            {
                                MessageBox.Show(
                                    "У вас установлена самая последняя версия BorderlessForge (v" + AutoUpdater.CurrentVersionString + ").",
                                    "Обновлений нет",
                                    MessageBoxButtons.OK,
                                    MessageBoxIcon.Information
                                );
                            }
                        }
                    }));
                }
                catch {}
            });
        }

        private void PromptAndInstallUpdate(ReleaseUpdateInfo info)
        {
            if (info == null) return;

            string notesPreview = info.ReleaseNotes ?? "";
            if (notesPreview.Length > 500) notesPreview = notesPreview.Substring(0, 500) + "...";

            string msg = string.Format(
                "Доступна новая версия BorderlessForge: v{0} (текущая: v{1}).\n\n{2}\n\nСкачать обновление и автоматически перезапустить приложение сейчас?",
                info.LatestVersionString,
                AutoUpdater.CurrentVersionString,
                string.IsNullOrEmpty(notesPreview) ? info.ReleaseTitle : notesPreview
            );

            DialogResult dr = MessageBox.Show(
                this,
                msg,
                "Доступно обновление BorderlessForge v" + info.LatestVersionString,
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Information
            );

            if (dr != DialogResult.Yes) return;

            if (string.IsNullOrEmpty(info.ExeDownloadUrl))
            {
                Process.Start(info.HtmlUrl);
                return;
            }

            if (_btnUpdateHeaderBadge != null) _btnUpdateHeaderBadge.Enabled = false;
            if (_btnCheckUpdatesSettings != null) _btnCheckUpdatesSettings.Enabled = false;

            AutoUpdater.DownloadAndInstallAsync(
                info,
                statusText =>
                {
                    try
                    {
                        BeginInvoke(new Action(() =>
                        {
                            if (_lblUpdateStatus != null)
                            {
                                _lblUpdateStatus.ForeColor = ColAccent;
                                _lblUpdateStatus.Text = statusText;
                            }
                            if (_btnUpdateHeaderBadge != null)
                            {
                                _btnUpdateHeaderBadge.Text = "⏳ Скачивание...";
                            }
                        }));
                    }
                    catch {}
                },
                errorText =>
                {
                    try
                    {
                        BeginInvoke(new Action(() =>
                        {
                            if (_btnUpdateHeaderBadge != null)
                            {
                                _btnUpdateHeaderBadge.Enabled = true;
                                _btnUpdateHeaderBadge.Text = "⬆ Обновить v" + info.LatestVersionString;
                            }
                            if (_btnCheckUpdatesSettings != null) _btnCheckUpdatesSettings.Enabled = true;
                            if (_lblUpdateStatus != null)
                            {
                                _lblUpdateStatus.ForeColor = ColDanger;
                                _lblUpdateStatus.Text = errorText;
                            }
                            MessageBox.Show(errorText, "Ошибка автообновления", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        }));
                    }
                    catch {}
                },
                () =>
                {
                    try
                    {
                        BeginInvoke(new Action(() =>
                        {
                            _isClosingToTray = false;
                            Close();
                            Application.Exit();
                        }));
                    }
                    catch {}
                }
            );
        }

        #endregion
    }
}
