using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Win32.SyncCenter;

namespace Win32.SyncCenter.Demo
{
    internal sealed class ItemRowInfo
    {
        public HandlerSnapshot Handler;
        public ItemSnapshot Item;
    }

    internal sealed class MainForm : Form
    {
        private readonly Panel _headerPanel;
        private readonly Label _headerTitle;
        private readonly Label _headerSubtitle;
        private readonly ToolStrip _toolbar;
        private readonly ToolStripButton _btnRefresh;
        private readonly ToolStripButton _btnSelectAll;
        private readonly ToolStripButton _btnSync;
        private readonly ToolStripButton _btnStop;
        private readonly ToolStripButton _btnOpenMobsync;
        private readonly ToolStripButton _btnWatchExternal;
        private readonly ListView _itemList;
        private readonly ListView _handlerList;
        private readonly TabControl _tabs;
        private readonly TabPage _tabItems;
        private readonly TabPage _tabExternal;
        private readonly TabPage _tabHistory;
        private readonly TabPage _tabDiagnostics;
        private readonly TabPage _tabSettings;
        private readonly NotifyIcon _trayIcon;
        private readonly ContextMenuStrip _trayMenu;
        private readonly ToolStripMenuItem _trayShow;
        private readonly ToolStripMenuItem _traySyncAll;
        private readonly ToolStripMenuItem _trayExit;
        private readonly CheckBox _chkAutoSync;
        private readonly NumericUpDown _numAutoMinutes;
        private readonly CheckBox _chkScheduledSync;
        private readonly NumericUpDown _numScheduledMinutes;
        private readonly TextBox _txtScheduledPassword;
        private readonly CheckBox _chkShowBalloon;
        private readonly CheckBox _chkMinimizeToTray;
        private readonly Button _btnSaveSettings;
        private readonly Label _settingsStatusLabel;
        private readonly System.Windows.Forms.Timer _autoSyncTimer;
        private readonly ListView _externalList;
        private readonly Label _externalInfoLabel;
        private readonly ProgressBar _externalProgressBar;
        private readonly ListView _historyList;
        private readonly Label _historyInfoLabel;
        private readonly Button _btnClearHistory;
        private readonly ContextMenuStrip _contextMenu;
        private readonly ToolStripMenuItem _ctxSync;
        private readonly ToolStripMenuItem _ctxSyncHandler;
        private readonly ToolStripMenuItem _ctxStop;
        private readonly ToolStripMenuItem _ctxStopHandler;
        private readonly ToolStripMenuItem _ctxProperties;
        private readonly ToolStripMenuItem _ctxRefresh;
        private readonly TextBox _detailsBox;
        private readonly TextBox _handlerDetailsBox;
        private readonly TextBox _logBox;
        private readonly SplitContainer _mainSplit;
        private readonly SplitContainer _rightSplit;
        private readonly SplitContainer _diagSplit;
        private readonly StatusStrip _statusStrip;
        private readonly ToolStripStatusLabel _statusLabel;
        private readonly ToolStripProgressBar _progressBar;
        private readonly ImageList _imageList;
        private readonly System.Windows.Forms.Timer _pollTimer;

        private List<HandlerSnapshot> _snapshots = new List<HandlerSnapshot>();
        private readonly Dictionary<string, ListViewItem> _itemRows = new Dictionary<string, ListViewItem>();
        private bool _busy;
        private bool _syncing;
        private bool _suppressEvents;
        private SyncRunner _runner;
        private ModernSyncRunner _modernRunner;
        private Thread _workerThread;
        private ManualResetEvent _externalStop;
        private Thread _externalThread;
        private ExternalSyncState _lastCompletedExternal;
        private bool _externalWasCompletion;
        private int _genericImageIndex;
        private string _syncStartedLocal;
        private AppSettings _settings;
        private bool _exiting;

        public MainForm()
        {
            _settings = SettingsStore.Load();
            Icon = SystemIcons.Application;
            Text = "同步中心 — XpSyncCenter (POC)";
            Font = SystemFonts.MessageBoxFont;
            ClientSize = new Size(1080, 720);
            MinimumSize = new Size(860, 560);
            StartPosition = FormStartPosition.CenterScreen;

            _imageList = new ImageList();
            _imageList.ImageSize = new Size(16, 16);
            _imageList.ColorDepth = ColorDepth.Depth32Bit;
            _imageList.Images.Add(IconUtil.GetFallbackBitmap());
            _genericImageIndex = _imageList.Images.Count - 1;

            _headerPanel = new Panel();
            _headerPanel.Dock = DockStyle.Fill;
            _headerPanel.BackColor = SystemColors.Window;
            _headerTitle = new Label();
            _headerTitle.Text = "同步中心";
            _headerTitle.Font = new Font(SystemFonts.MessageBoxFont.FontFamily, 14F, FontStyle.Bold);
            _headerTitle.AutoSize = true;
            _headerTitle.Location = new Point(14, 9);
            _headerSubtitle = new Label();
            _headerSubtitle.Text = "统一同步中心（XP–10）— " + SyncCenter.BackendName;
            _headerSubtitle.AutoSize = true;
            _headerSubtitle.ForeColor = SystemColors.GrayText;
            _headerSubtitle.Location = new Point(17, 38);
            _headerPanel.Controls.Add(_headerTitle);
            _headerPanel.Controls.Add(_headerSubtitle);

            _detailsBox = new TextBox();
            _detailsBox.Dock = DockStyle.Fill;
            _detailsBox.Multiline = true;
            _detailsBox.ReadOnly = true;
            _detailsBox.ScrollBars = ScrollBars.Vertical;
            _detailsBox.WordWrap = true;
            _detailsBox.Text = "选择同步项查看详情。";

            _logBox = new TextBox();
            _logBox.Dock = DockStyle.Fill;
            _logBox.Multiline = true;
            _logBox.ReadOnly = true;
            _logBox.ScrollBars = ScrollBars.Both;
            _logBox.WordWrap = false;

            _rightSplit = new SplitContainer();
            _rightSplit.Dock = DockStyle.Fill;
            _rightSplit.Orientation = Orientation.Horizontal;
            _rightSplit.Panel1.Controls.Add(_detailsBox);
            _rightSplit.Panel2.Controls.Add(_logBox);

            _itemList = new ListView();
            _itemList.Dock = DockStyle.Fill;
            _itemList.View = View.Details;
            _itemList.CheckBoxes = true;
            _itemList.FullRowSelect = true;
            _itemList.HideSelection = false;
            _itemList.MultiSelect = false;
            _itemList.ShowItemToolTips = true;
            _itemList.SmallImageList = _imageList;
            _itemList.Columns.Add("同步项", 250);
            _itemList.Columns.Add("处理器", 140);
            _itemList.Columns.Add("上次同步", 145);
            _itemList.Columns.Add("状态", 150);
            _itemList.Columns.Add("进度", 75);
            _itemList.SelectedIndexChanged += ItemList_SelectedIndexChanged;
            _itemList.MouseDown += ItemList_MouseDown;
            _itemList.DoubleClick += ItemList_DoubleClick;

            _contextMenu = new ContextMenuStrip();
            _ctxSync = new ToolStripMenuItem("同步此项");
            _ctxSyncHandler = new ToolStripMenuItem("同步此处理器");
            _ctxStop = new ToolStripMenuItem("停止此项");
            _ctxStopHandler = new ToolStripMenuItem("停止此处理器");
            _ctxProperties = new ToolStripMenuItem("属性...");
            _ctxRefresh = new ToolStripMenuItem("刷新");
            _ctxSync.Click += delegate { SyncSelectedItem(); };
            _ctxSyncHandler.Click += delegate { SyncSelectedHandler(); };
            _ctxStop.Click += delegate { StopSelectedItem(); };
            _ctxStopHandler.Click += delegate { StopSelectedHandler(); };
            _ctxProperties.Click += delegate { ShowPropertiesForSelected(); };
            _ctxRefresh.Click += delegate { BeginRefresh(); };
            _contextMenu.Items.Add(_ctxSync);
            _contextMenu.Items.Add(_ctxSyncHandler);
            _contextMenu.Items.Add(new ToolStripSeparator());
            _contextMenu.Items.Add(_ctxStop);
            _contextMenu.Items.Add(_ctxStopHandler);
            _contextMenu.Items.Add(new ToolStripSeparator());
            _contextMenu.Items.Add(_ctxProperties);
            _contextMenu.Items.Add(new ToolStripSeparator());
            _contextMenu.Items.Add(_ctxRefresh);
            _contextMenu.Opening += ContextMenu_Opening;
            _itemList.ContextMenuStrip = _contextMenu;

            _handlerList = new ListView();
            _handlerList.Dock = DockStyle.Fill;
            _handlerList.View = View.Details;
            _handlerList.FullRowSelect = true;
            _handlerList.HideSelection = false;
            _handlerList.MultiSelect = false;
            _handlerList.ShowItemToolTips = true;
            _handlerList.Columns.Add("处理器", 220);
            _handlerList.Columns.Add("同步项", 70);
            _handlerList.Columns.Add("状态", 320);
            _handlerList.Columns.Add("CLSID", 260);
            _handlerList.SelectedIndexChanged += HandlerList_SelectedIndexChanged;

            _handlerDetailsBox = new TextBox();
            _handlerDetailsBox.Dock = DockStyle.Fill;
            _handlerDetailsBox.Multiline = true;
            _handlerDetailsBox.ReadOnly = true;
            _handlerDetailsBox.ScrollBars = ScrollBars.Vertical;
            _handlerDetailsBox.WordWrap = true;
            _handlerDetailsBox.Text = "选择处理器查看诊断信息。";

            _diagSplit = new SplitContainer();
            _diagSplit.Dock = DockStyle.Fill;
            _diagSplit.Orientation = Orientation.Horizontal;
            _diagSplit.Panel1.Controls.Add(_handlerList);
            _diagSplit.Panel2.Controls.Add(_handlerDetailsBox);

            _mainSplit = new SplitContainer();
            _mainSplit.Dock = DockStyle.Fill;
            _mainSplit.Orientation = Orientation.Vertical;
            _mainSplit.Panel1.Controls.Add(_itemList);
            _mainSplit.Panel2.Controls.Add(_rightSplit);

            _tabItems = new TabPage("同步项");
            _tabItems.Controls.Add(_mainSplit);

            _tabExternal = new TabPage("外部 SyncMgr");
            _externalInfoLabel = new Label();
            _externalInfoLabel.Dock = DockStyle.Fill;
            _externalInfoLabel.TextAlign = ContentAlignment.MiddleLeft;
            _externalInfoLabel.Padding = new Padding(6);
            _externalInfoLabel.Text = "未检测到外部 mobsync 同步窗口。";
            _externalList = new ListView();
            _externalList.Dock = DockStyle.Fill;
            _externalList.View = View.Details;
            _externalList.FullRowSelect = true;
            _externalList.GridLines = true;
            _externalList.HideSelection = false;
            _externalList.Columns.Add("同步项", 190);
            _externalList.Columns.Add("状态 / 上次同步", 140);
            _externalList.Columns.Add("说明", 220);
            _externalProgressBar = new ProgressBar();
            _externalProgressBar.Dock = DockStyle.Fill;
            _externalProgressBar.Minimum = 0;
            _externalProgressBar.Maximum = 100;
            _externalProgressBar.Value = 0;
            _externalProgressBar.Margin = new Padding(6, 2, 6, 4);
            _externalProgressBar.Visible = false;
            var extPanel = new TableLayoutPanel();
            extPanel.Dock = DockStyle.Fill;
            extPanel.ColumnCount = 1;
            extPanel.RowCount = 3;
            extPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            extPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 96F));
            extPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 22F));
            extPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            extPanel.Controls.Add(_externalInfoLabel, 0, 0);
            extPanel.Controls.Add(_externalProgressBar, 0, 1);
            extPanel.Controls.Add(_externalList, 0, 2);
            _tabExternal.Controls.Add(extPanel);

            _tabHistory = new TabPage("同步历史");
            _historyInfoLabel = new Label();
            _historyInfoLabel.Dock = DockStyle.Fill;
            _historyInfoLabel.TextAlign = ContentAlignment.MiddleLeft;
            _historyInfoLabel.Padding = new Padding(6);
            _historyInfoLabel.Text = "历史记录保存在: " + SyncHistoryStore.GetStoragePath();
            _btnClearHistory = new Button();
            _btnClearHistory.Text = "清空历史";
            _btnClearHistory.Dock = DockStyle.Right;
            _btnClearHistory.Width = 90;
            _btnClearHistory.Click += delegate { ClearHistory(); };
            var historyTop = new Panel();
            historyTop.Dock = DockStyle.Fill;
            historyTop.Controls.Add(_btnClearHistory);
            historyTop.Controls.Add(_historyInfoLabel);
            _historyList = new ListView();
            _historyList.Dock = DockStyle.Fill;
            _historyList.View = View.Details;
            _historyList.FullRowSelect = true;
            _historyList.GridLines = true;
            _historyList.HideSelection = false;
            _historyList.ShowItemToolTips = true;
            _historyList.Columns.Add("时间", 135);
            _historyList.Columns.Add("来源", 95);
            _historyList.Columns.Add("处理器", 130);
            _historyList.Columns.Add("同步项", 180);
            _historyList.Columns.Add("状态", 80);
            _historyList.Columns.Add("说明", 320);
            var historyPanel = new TableLayoutPanel();
            historyPanel.Dock = DockStyle.Fill;
            historyPanel.ColumnCount = 1;
            historyPanel.RowCount = 2;
            historyPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            historyPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 34F));
            historyPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            historyPanel.Controls.Add(historyTop, 0, 0);
            historyPanel.Controls.Add(_historyList, 0, 1);
            _tabHistory.Controls.Add(historyPanel);

            _tabDiagnostics = new TabPage("处理器");
            _tabDiagnostics.Controls.Add(_diagSplit);

            _tabSettings = new TabPage("选项");
            _chkAutoSync = new CheckBox();
            _chkAutoSync.Text = "启用自动同步（仅在程序运行期间生效）";
            _chkAutoSync.AutoSize = true;
            _numAutoMinutes = new NumericUpDown();
            _numAutoMinutes.Minimum = 1;
            _numAutoMinutes.Maximum = 1440;
            _numAutoMinutes.Value = 30;
            _numAutoMinutes.Width = 70;
            _chkScheduledSync = new CheckBox();
            _chkScheduledSync.Text = "启用系统计划同步（程序关闭后仍按间隔运行）";
            _chkScheduledSync.AutoSize = true;
            _numScheduledMinutes = new NumericUpDown();
            _numScheduledMinutes.Minimum = 1;
            _numScheduledMinutes.Maximum = 1439;
            _numScheduledMinutes.Value = 30;
            _numScheduledMinutes.Width = 70;
            _txtScheduledPassword = new TextBox();
            _txtScheduledPassword.UseSystemPasswordChar = true;
            _txtScheduledPassword.Width = 160;
            _txtScheduledPassword.Text = "";
            _chkShowBalloon = new CheckBox();
            _chkShowBalloon.Text = "同步完成后显示气泡通知";
            _chkShowBalloon.AutoSize = true;
            _chkMinimizeToTray = new CheckBox();
            _chkMinimizeToTray.Text = "关闭窗口时最小化到通知区域";
            _chkMinimizeToTray.AutoSize = true;
            _btnSaveSettings = new Button();
            _btnSaveSettings.Text = "保存设置";
            _btnSaveSettings.AutoSize = true;
            _btnSaveSettings.Click += delegate { SaveSettings(); };
            _settingsStatusLabel = new Label();
            _settingsStatusLabel.AutoSize = true;
            _settingsStatusLabel.Text = "设置保存在用户配置目录。";
            var settingsLayout = new TableLayoutPanel();
            settingsLayout.Dock = DockStyle.Fill;
            settingsLayout.Padding = new Padding(14);
            settingsLayout.ColumnCount = 2;
            settingsLayout.RowCount = 9;
            settingsLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            settingsLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            settingsLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            settingsLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            settingsLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            settingsLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            settingsLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            settingsLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            settingsLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            settingsLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            settingsLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            settingsLayout.Controls.Add(_chkAutoSync, 0, 0);
            settingsLayout.SetColumnSpan(_chkAutoSync, 2);
            var intervalLabel = new Label();
            intervalLabel.Text = "自动同步间隔（分钟）:";
            intervalLabel.AutoSize = true;
            intervalLabel.Anchor = AnchorStyles.Left;
            settingsLayout.Controls.Add(intervalLabel, 0, 1);
            settingsLayout.Controls.Add(_numAutoMinutes, 1, 1);
            settingsLayout.Controls.Add(_chkScheduledSync, 0, 2);
            settingsLayout.SetColumnSpan(_chkScheduledSync, 2);
            var scheduledIntervalLabel = new Label();
            scheduledIntervalLabel.Text = "计划同步间隔（分钟）:";
            scheduledIntervalLabel.AutoSize = true;
            scheduledIntervalLabel.Anchor = AnchorStyles.Left;
            settingsLayout.Controls.Add(scheduledIntervalLabel, 0, 3);
            settingsLayout.Controls.Add(_numScheduledMinutes, 1, 3);
            var scheduledPasswordLabel = new Label();
            scheduledPasswordLabel.Text = "Windows 登录密码（仅用于注册计划任务）:";
            scheduledPasswordLabel.AutoSize = true;
            scheduledPasswordLabel.Anchor = AnchorStyles.Left;
            settingsLayout.Controls.Add(scheduledPasswordLabel, 0, 4);
            settingsLayout.Controls.Add(_txtScheduledPassword, 1, 4);
            settingsLayout.Controls.Add(_chkShowBalloon, 0, 5);
            settingsLayout.SetColumnSpan(_chkShowBalloon, 2);
            settingsLayout.Controls.Add(_chkMinimizeToTray, 0, 6);
            settingsLayout.SetColumnSpan(_chkMinimizeToTray, 2);
            var savePanel = new FlowLayoutPanel();
            savePanel.AutoSize = true;
            savePanel.Dock = DockStyle.Fill;
            savePanel.Controls.Add(_btnSaveSettings);
            savePanel.Controls.Add(_settingsStatusLabel);
            settingsLayout.Controls.Add(savePanel, 0, 7);
            settingsLayout.SetColumnSpan(savePanel, 2);
            var settingsNote = new Label();
            settingsNote.AutoSize = true;
            settingsNote.MaximumSize = new Size(850, 0);
            settingsNote.Text = "自动同步会同步所有已枚举的同步项，不弹出确认框。系统计划同步通过 Windows 任务计划程序按间隔运行 XpSyncCenter.exe --scheduled-sync，关闭本程序后仍生效；启用或修改计划任务时需要填写当前 Windows 用户的登录密码，密码只交给任务计划程序，不会写入本程序设置。若启用“关闭窗口时最小化到通知区域”，程序会继续在通知区域运行；右键托盘图标可显示窗口、同步全部或退出。";
            settingsLayout.Controls.Add(settingsNote, 0, 8);
            settingsLayout.SetColumnSpan(settingsNote, 2);
            _tabSettings.Controls.Add(settingsLayout);

            _tabs = new TabControl();
            _tabs.Dock = DockStyle.Fill;
            _tabs.TabPages.Add(_tabItems);
            _tabs.TabPages.Add(_tabExternal);
            _tabs.TabPages.Add(_tabHistory);
            _tabs.TabPages.Add(_tabDiagnostics);
            _tabs.TabPages.Add(_tabSettings);

            _toolbar = new ToolStrip();
            _toolbar.GripStyle = ToolStripGripStyle.Hidden;
            _btnRefresh = new ToolStripButton("刷新");
            _btnSelectAll = new ToolStripButton("全选");
            _btnSync = new ToolStripButton("开始同步");
            _btnStop = new ToolStripButton("停止");
            _btnStop.Enabled = false;
            _btnOpenMobsync = new ToolStripButton("打开系统同步中心");
            _btnWatchExternal = new ToolStripButton("监视外部 SyncMgr");
            _btnWatchExternal.CheckOnClick = true;
            _btnWatchExternal.Checked = true;
            _btnWatchExternal.ToolTipText = "轮询 mobsync.exe 的 SyncMgr 窗口，读取外部同步的进度与状态";
            _btnWatchExternal.CheckedChanged += delegate { if (_btnWatchExternal.Checked) StartExternalMonitor(); else StopExternalMonitor(); };
            _btnRefresh.Click += delegate { BeginRefresh(); };
            _btnSelectAll.Click += delegate { SelectAllItems(true); };
            _btnSync.Click += delegate { BeginSync(); };
            _btnStop.Click += delegate { StopSync(); };
            _btnOpenMobsync.Click += delegate { OpenMobsync(); };
            _toolbar.Items.Add(_btnRefresh);
            _toolbar.Items.Add(_btnSelectAll);
            _toolbar.Items.Add(new ToolStripSeparator());
            _toolbar.Items.Add(_btnSync);
            _toolbar.Items.Add(_btnStop);
            _toolbar.Items.Add(new ToolStripSeparator());
            _toolbar.Items.Add(_btnOpenMobsync);
            _toolbar.Items.Add(new ToolStripSeparator());
            _toolbar.Items.Add(_btnWatchExternal);
            _toolbar.Dock = DockStyle.Fill;

            _trayMenu = new ContextMenuStrip();
            _trayShow = new ToolStripMenuItem("显示同步中心");
            _traySyncAll = new ToolStripMenuItem("同步全部");
            _trayExit = new ToolStripMenuItem("退出");
            _trayShow.Click += delegate { ShowFromTray(); };
            _traySyncAll.Click += delegate { SyncAllFromTray(); };
            _trayExit.Click += delegate { ExitFromTray(); };
            _trayMenu.Items.Add(_trayShow);
            _trayMenu.Items.Add(_traySyncAll);
            _trayMenu.Items.Add(new ToolStripSeparator());
            _trayMenu.Items.Add(_trayExit);
            _trayIcon = new NotifyIcon();
            _trayIcon.Icon = SystemIcons.Application;
            _trayIcon.Text = "同步中心";
            _trayIcon.ContextMenuStrip = _trayMenu;
            _trayIcon.DoubleClick += delegate { ShowFromTray(); };
            _trayIcon.Visible = true;

            _statusStrip = new StatusStrip();
            _statusLabel = new ToolStripStatusLabel("就绪");
            _statusLabel.Spring = true;
            _statusLabel.TextAlign = ContentAlignment.MiddleLeft;
            _progressBar = new ToolStripProgressBar();
            _progressBar.Minimum = 0;
            _progressBar.Maximum = 100;
            _progressBar.Size = new Size(260, 16);
            _statusStrip.Items.Add(_statusLabel);
            _statusStrip.Items.Add(_progressBar);
            _statusStrip.Dock = DockStyle.Fill;

            var root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.ColumnCount = 1;
            root.RowCount = 4;
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 66F));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.Controls.Add(_headerPanel, 0, 0);
            root.Controls.Add(_toolbar, 0, 1);
            root.Controls.Add(_tabs, 0, 2);
            root.Controls.Add(_statusStrip, 0, 3);
            Controls.Add(root);

            _pollTimer = new System.Windows.Forms.Timer();
            _pollTimer.Interval = 250;
            _pollTimer.Tick += PollTimer_Tick;

            _autoSyncTimer = new System.Windows.Forms.Timer();
            _autoSyncTimer.Tick += AutoSyncTimer_Tick;

            Shown += MainForm_Shown;
            FormClosing += MainForm_FormClosing;
            ApplySettingsToControls();
            ApplyAutoSyncTimer();
            RefreshHistoryView();
            UpdateButtons();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                StopExternalMonitor();
                if (_externalStop != null) { _externalStop.Dispose(); _externalStop = null; }
                _pollTimer.Dispose();
                _autoSyncTimer.Stop();
                _autoSyncTimer.Dispose();
                if (_trayIcon != null) { _trayIcon.Visible = false; _trayIcon.Dispose(); }
                if (_trayMenu != null) _trayMenu.Dispose();
                _imageList.Dispose();
            }
            base.Dispose(disposing);
        }

        private void MainForm_Shown(object sender, EventArgs e)
        {
            try
            {
                if (_mainSplit.Width > 200) _mainSplit.SplitterDistance = (int)(_mainSplit.Width * 0.62);
                if (_rightSplit.Height > 200) _rightSplit.SplitterDistance = (int)(_rightSplit.Height * 0.45);
                if (_diagSplit.Height > 200) _diagSplit.SplitterDistance = (int)(_diagSplit.Height * 0.45);
            }
            catch { }
            BeginRefresh();
            if (_btnWatchExternal.Checked) StartExternalMonitor();
            ApplyAutoSyncTimer();
        }

        private void MainForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            if (!_exiting && _settings != null && _settings.MinimizeToTray)
            {
                e.Cancel = true;
                Hide();
                if (_settings.ShowBalloon && _trayIcon != null)
                {
                    try { _trayIcon.ShowBalloonTip(2000, "同步中心", "同步中心仍在通知区域运行。", ToolTipIcon.Info); } catch { }
                }
                return;
            }
            if (_syncing)
            {
                DialogResult result = MessageBox.Show(this, "同步仍在进行中，确定退出吗？", "同步中心", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                if (result != DialogResult.Yes)
                {
                    e.Cancel = true;
                    return;
                }
                if (_runner != null) _runner.RequestCancelAll();
                if (_modernRunner != null) _modernRunner.RequestCancelAll();
            }
            StopExternalMonitor();
            _pollTimer.Stop();
            _autoSyncTimer.Stop();
        }

        private void UpdateButtons()
        {
            _btnRefresh.Enabled = !_busy;
            _btnSelectAll.Enabled = !_busy;
            _btnSync.Enabled = !_busy && HasAnySyncableItem();
            _btnStop.Enabled = _syncing;
            _btnOpenMobsync.Enabled = !_syncing;
        }

        private void ApplySettingsToControls()
        {
            _chkAutoSync.Checked = _settings.AutoSyncEnabled;
            _numAutoMinutes.Value = _settings.AutoSyncMinutes;
            _chkScheduledSync.Checked = _settings.ScheduledSyncEnabled;
            _numScheduledMinutes.Value = _settings.ScheduledSyncMinutes;
            _txtScheduledPassword.Text = "";
            _chkShowBalloon.Checked = _settings.ShowBalloon;
            _chkMinimizeToTray.Checked = _settings.MinimizeToTray;
        }

        private void ApplyAutoSyncTimer()
        {
            _autoSyncTimer.Stop();
            if (_settings == null || !_settings.AutoSyncEnabled) return;
            int minutes = _settings.AutoSyncMinutes;
            if (minutes < 1) minutes = 1;
            if (minutes > 1440) minutes = 1440;
            _autoSyncTimer.Interval = minutes * 60000;
            _autoSyncTimer.Start();
        }

        private void SaveSettings()
        {
            bool oldScheduled = _settings != null && _settings.ScheduledSyncEnabled;
            int oldScheduledMinutes = _settings != null ? _settings.ScheduledSyncMinutes : 0;
            bool wantScheduled = _chkScheduledSync.Checked;
            int scheduledMinutes = (int)_numScheduledMinutes.Value;
            string password = _txtScheduledPassword.Text ?? "";
            bool applyTask = false;
            if (!wantScheduled)
            {
                if (oldScheduled) applyTask = true;
            }
            else if (!oldScheduled)
            {
                if (password.Length == 0)
                {
                    _settingsStatusLabel.Text = "启用系统计划同步需要填写 Windows 登录密码。";
                    PostLog("未创建系统计划同步任务: 需要填写 Windows 登录密码。");
                    return;
                }
                applyTask = true;
            }
            else if (scheduledMinutes != oldScheduledMinutes)
            {
                if (password.Length == 0)
                {
                    _settingsStatusLabel.Text = "修改系统计划同步间隔需要重新填写 Windows 登录密码。";
                    PostLog("未修改系统计划同步任务: 需要填写 Windows 登录密码。");
                    return;
                }
                applyTask = true;
            }
            else if (password.Length > 0)
            {
                applyTask = true;
            }

            string taskMessage = "";
            if (applyTask)
            {
                if (!TaskSchedulerHelper.Apply(wantScheduled, scheduledMinutes, password, out taskMessage))
                {
                    _settingsStatusLabel.Text = taskMessage;
                    PostLog("系统计划同步任务设置失败: " + taskMessage);
                    return;
                }
                _txtScheduledPassword.Text = "";
            }

            var s = new AppSettings();
            s.AutoSyncEnabled = _chkAutoSync.Checked;
            s.AutoSyncMinutes = (int)_numAutoMinutes.Value;
            s.ScheduledSyncEnabled = wantScheduled;
            s.ScheduledSyncMinutes = scheduledMinutes;
            s.ShowBalloon = _chkShowBalloon.Checked;
            s.MinimizeToTray = _chkMinimizeToTray.Checked;
            _settings = s;
            bool ok = SettingsStore.Save(s);
            string status = ok ? "设置已保存。" : "设置保存失败。";
            if (!string.IsNullOrEmpty(taskMessage)) status += " " + taskMessage;
            _settingsStatusLabel.Text = status;
            PostLog("设置已" + (ok ? "保存。" : "保存失败。") + (string.IsNullOrEmpty(taskMessage) ? "" : " " + taskMessage));
            ApplyAutoSyncTimer();
        }

        private void ShowFromTray()
        {
            Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
            BringToFront();
        }

        private void ExitFromTray()
        {
            _exiting = true;
            Close();
        }

        private List<SyncJob> BuildJobsForAllItems(out int totalItems)
        {
            var jobs = new List<SyncJob>();
            totalItems = 0;
            foreach (HandlerSnapshot h in _snapshots)
            {
                foreach (ItemSnapshot item in h.Items)
                {
                    var job = new SyncJob();
                    job.Handler = h;
                    job.Items.Add(item);
                    jobs.Add(job);
                    totalItems++;
                }
            }
            return jobs;
        }

        private void SyncAllFromTray()
        {
            if (_busy || _syncing) return;
            int totalItems;
            List<SyncJob> jobs = BuildJobsForAllItems(out totalItems);
            if (totalItems == 0)
            {
                ShowFromTray();
                BeginRefresh();
                return;
            }
            PostLog("从通知区域开始同步全部同步项。");
            StartSyncJobs(jobs, totalItems, false);
        }

        private void AutoSyncTimer_Tick(object sender, EventArgs e)
        {
            if (_settings == null || !_settings.AutoSyncEnabled) return;
            if (_busy || _syncing) return;
            int totalItems;
            List<SyncJob> jobs = BuildJobsForAllItems(out totalItems);
            if (totalItems == 0)
            {
                BeginRefresh();
                return;
            }
            PostLog("自动同步开始：共 " + totalItems + " 个同步项。");
            StartSyncJobs(jobs, totalItems, false);
        }

        private void NotifySyncCompletion(SyncHistorySession session, bool external)
        {
            if (session == null || _settings == null || !_settings.ShowBalloon || _trayIcon == null) return;
            string title = external ? "外部同步完成" : "同步完成";
            ToolTipIcon icon = ToolTipIcon.Info;
            if (!string.IsNullOrEmpty(session.Outcome) && session.Outcome.IndexOf("失败") >= 0)
            {
                title = external ? "外部同步部分失败" : "同步部分失败";
                icon = ToolTipIcon.Warning;
            }
            string text = string.IsNullOrEmpty(session.Summary) ? (session.Outcome ?? "同步结束") : session.Summary;
            if (text.Length > 250) text = text.Substring(0, 247) + "...";
            try { _trayIcon.ShowBalloonTip(3000, title, text, icon); } catch { }
        }

        private bool HasAnySyncableItem()
        {
            foreach (HandlerSnapshot h in _snapshots)
            {
                if (h.Items.Count > 0) return true;
            }
            return false;
        }

        private void BeginRefresh()
        {
            if (_busy) return;
            _busy = true;
            UpdateButtons();
            _statusLabel.Text = "正在枚举同步处理器与同步项…";
            PostLog("开始刷新同步项列表。");

            var worker = new Thread(delegate ()
            {
                List<HandlerSnapshot> snaps = null;
                Exception error = null;
                try
                {
                    snaps = SyncCenter.EnumerateAll(PostLog);
                }
                catch (Exception ex)
                {
                    error = ex;
                }
                PostUi(delegate ()
                {
                    if (error != null)
                    {
                        PostLog("刷新失败: " + error.GetType().Name + ": " + error.Message);
                    }
                    else
                    {
                        ApplySnapshots(snaps);
                        int itemCount = 0;
                        int failCount = 0;
                        foreach (HandlerSnapshot h in snaps)
                        {
                            itemCount += h.Items.Count;
                            if (!string.IsNullOrEmpty(h.Error)) failCount++;
                        }
                        PostLog("刷新完成：处理器 " + snaps.Count + " 个，同步项 " + itemCount + " 个" + (failCount > 0 ? "，其中 " + failCount + " 个处理器有错误。" : "。"));
                    }
                    _busy = false;
                    _statusLabel.Text = "就绪";
                    UpdateButtons();
                });
            });
            worker.SetApartmentState(ApartmentState.STA);
            worker.IsBackground = true;
            worker.Name = "EnumerateSyncHandlers";
            worker.Start();
        }

        private void ApplySnapshots(List<HandlerSnapshot> snapshots)
        {
            _snapshots = snapshots ?? new List<HandlerSnapshot>();
            BuildItemList();
            BuildHandlerList();
            UpdateButtons();
        }

        private static string RowKey(string handlerName, string itemKey)
        {
            return (handlerName ?? "") + "|" + (itemKey ?? "");
        }

        private void BuildItemList()
        {
            _suppressEvents = true;
            _itemList.BeginUpdate();
            try
            {
                _itemList.Items.Clear();
                _itemRows.Clear();
                _imageList.Images.Clear();
                _imageList.Images.Add(IconUtil.GetFallbackBitmap());
                _genericImageIndex = _imageList.Images.Count - 1;
                foreach (HandlerSnapshot h in _snapshots)
                {
                    int handlerImage = _genericImageIndex;
                    if (h.Icon != null)
                    {
                        try { _imageList.Images.Add(h.Icon); handlerImage = _imageList.Images.Count - 1; }
                        catch { handlerImage = _genericImageIndex; }
                    }
                    foreach (ItemSnapshot item in h.Items)
                    {
                        int itemImage = handlerImage;
                        if (item.Icon != null)
                        {
                            try { _imageList.Images.Add(item.Icon); itemImage = _imageList.Images.Count - 1; }
                            catch { itemImage = handlerImage; }
                        }
                        var lvi = new ListViewItem(item.Name, itemImage);
                        lvi.SubItems.Add(h.Name);
                        lvi.SubItems.Add(item.HasLastUpdateFlag ? item.LastUpdateDisplay : "(未提供)");
                        lvi.SubItems.Add("就绪");
                        lvi.SubItems.Add("");
                        lvi.Checked = item.State == (uint)SYNCMGRITEMSTATE.CHECKED;
                        var info = new ItemRowInfo();
                        info.Handler = h;
                        info.Item = item;
                        lvi.Tag = info;
                        lvi.ToolTipText = "ItemID: " + item.DisplayId + Environment.NewLine + "Flags: " + item.FlagsText + Environment.NewLine + "LastUpdate: " + item.LastUpdateDisplay;
                        _itemRows[RowKey(h.Name, item.Key)] = lvi;
                        _itemList.Items.Add(lvi);
                    }
                }
                if (_itemList.Items.Count > 0)
                {
                    _itemList.Items[0].Selected = true;
                    _itemList.Items[0].Focused = true;
                    var firstInfo = _itemList.Items[0].Tag as ItemRowInfo;
                    if (firstInfo != null) _detailsBox.Text = BuildItemDetails(firstInfo.Item, firstInfo.Handler);
                }
                else
                {
                    _detailsBox.Text = "没有可显示的同步项。可到“处理器”标签页查看处理器状态和错误。";
                }
            }
            finally
            {
                _itemList.EndUpdate();
                _suppressEvents = false;
            }
        }

        private void BuildHandlerList()
        {
            _handlerList.BeginUpdate();
            try
            {
                _handlerList.Items.Clear();
                foreach (HandlerSnapshot h in _snapshots)
                {
                    var lvi = new ListViewItem(h.Name);
                    lvi.SubItems.Add(h.Items.Count.ToString());
                    lvi.SubItems.Add(string.IsNullOrEmpty(h.Error) ? "正常" : h.Error);
                    lvi.SubItems.Add(h.ClsidText);
                    lvi.Tag = h;
                    lvi.ToolTipText = "CLSID: " + h.ClsidText + Environment.NewLine + (string.IsNullOrEmpty(h.Error) ? "初始化标志: " + h.InitFlagsText : "错误: " + h.Error);
                    _handlerList.Items.Add(lvi);
                }
                if (_handlerList.Items.Count > 0)
                {
                    _handlerList.Items[0].Selected = true;
                    _handlerDetailsBox.Text = BuildHandlerDetails((HandlerSnapshot)_handlerList.Items[0].Tag);
                }
                else
                {
                    _handlerDetailsBox.Text = "没有发现已注册的 Synchronization Manager 处理器。";
                }
            }
            finally
            {
                _handlerList.EndUpdate();
            }
        }

        private ItemRowInfo GetSelectedItemInfo()
        {
            if (_itemList.SelectedItems.Count == 0) return null;
            return _itemList.SelectedItems[0].Tag as ItemRowInfo;
        }

        private void ItemList_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (_suppressEvents) return;
            ItemRowInfo info = GetSelectedItemInfo();
            if (info != null)
            {
                _detailsBox.Text = BuildItemDetails(info.Item, info.Handler);
            }
        }

        private void ItemList_MouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right)
            {
                ListViewItem lvi = _itemList.GetItemAt(e.X, e.Y);
                if (lvi != null) lvi.Selected = true;
            }
        }

        private void ItemList_DoubleClick(object sender, EventArgs e)
        {
            ItemRowInfo info = GetSelectedItemInfo();
            if (info != null && (info.Item.Flags & (uint)SYNCMGRITEMFLAGS.HASPROPERTIES) != 0)
            {
                ShowPropertiesForSelected();
            }
        }

        private void HandlerList_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (_handlerList.SelectedItems.Count == 0) return;
            var h = _handlerList.SelectedItems[0].Tag as HandlerSnapshot;
            if (h != null) _handlerDetailsBox.Text = BuildHandlerDetails(h);
        }

        private void SelectAllItems(bool check)
        {
            if (_busy) return;
            _itemList.BeginUpdate();
            try
            {
                foreach (ListViewItem lvi in _itemList.Items) lvi.Checked = check;
            }
            finally
            {
                _itemList.EndUpdate();
            }
        }

        private void ContextMenu_Opening(object sender, System.ComponentModel.CancelEventArgs e)
        {
            ItemRowInfo info = GetSelectedItemInfo();
            if (info == null)
            {
                e.Cancel = true;
                return;
            }
            _ctxSync.Enabled = !_busy;
            _ctxSyncHandler.Enabled = !_busy && info.Handler.Items.Count > 0;
            _ctxStop.Enabled = _syncing;
            _ctxStopHandler.Enabled = _syncing && info.Handler.Items.Count > 0;
            _ctxProperties.Enabled = !_busy && (info.Item.Flags & (uint)SYNCMGRITEMFLAGS.HASPROPERTIES) != 0;
            _ctxRefresh.Enabled = !_busy;
        }

        private void SyncSelectedItem()
        {
            if (_busy) return;
            ItemRowInfo info = GetSelectedItemInfo();
            if (info == null) return;
            var jobs = new List<SyncJob>();
            var job = new SyncJob();
            job.Handler = info.Handler;
            job.Items.Add(info.Item);
            jobs.Add(job);
            StartSyncJobs(jobs, 1, true);
        }

        private void SyncSelectedHandler()
        {
            if (_busy) return;
            ItemRowInfo info = GetSelectedItemInfo();
            if (info == null || info.Handler.Items.Count == 0) return;
            var jobs = new List<SyncJob>();
            foreach (ItemSnapshot it in info.Handler.Items)
            {
                var job = new SyncJob();
                job.Handler = info.Handler;
                job.Items.Add(it);
                jobs.Add(job);
            }
            StartSyncJobs(jobs, jobs.Count, true);
        }

        private void StopSelectedItem()
        {
            ItemRowInfo info = GetSelectedItemInfo();
            if (info == null) return;
            ModernSyncRunner modern = _modernRunner;
            if (modern != null)
            {
                modern.RequestCancelItem(info.Handler.HandlerKey, info.Item.Key);
                PostLog("已请求停止同步项: " + info.Item.Name);
                return;
            }
            SyncRunner runner = _runner;
            if (runner == null) return;
            runner.RequestCancelItem(info.Item.ItemId);
            PostLog("已请求停止同步项: " + info.Item.Name);
        }

        private void StopSelectedHandler()
        {
            ItemRowInfo info = GetSelectedItemInfo();
            if (info == null) return;
            ModernSyncRunner modern = _modernRunner;
            if (modern != null)
            {
                modern.RequestCancelHandler(info.Handler.HandlerKey);
                PostLog("已请求停止处理器内全部同步项: " + info.Handler.Name);
                return;
            }
            SyncRunner runner = _runner;
            if (runner == null) return;
            foreach (ItemSnapshot it in info.Handler.Items) runner.RequestCancelItem(it.ItemId);
            PostLog("已请求停止处理器内全部同步项: " + info.Handler.Name);
        }

        private void ShowPropertiesForSelected()
        {
            if (_busy) return;
            if (SyncCenter.IsModern)
            {
                MessageBox.Show(this, "Windows Vista+ 的同步项属性由系统 Sync Center 管理，请在系统同步中心中查看。", "同步中心", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            ItemRowInfo info = GetSelectedItemInfo();
            if (info == null) return;
            if ((info.Item.Flags & (uint)SYNCMGRITEMFLAGS.HASPROPERTIES) == 0)
            {
                MessageBox.Show(this, "该同步项没有可显示的属性。", "同步中心", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            HandlerSnapshot owner = info.Handler;
            ItemSnapshot item = info.Item;
            IntPtr ownerHwnd = Handle;
            var thread = new Thread(delegate ()
            {
                PropertiesRunner.Show(owner.Clsid, owner.Name, item.ItemId, item.Name, ownerHwnd, PostLog);
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.IsBackground = true;
            thread.Name = "XpSyncCenterProperties";
            thread.Start();
        }

        private void StartExternalMonitor()
        {
            if (_externalThread != null) return;
            var stop = new ManualResetEvent(false);
            _externalStop = stop;
            var thread = new Thread(delegate ()
            {
                string lastFp = null;
                string lastLogKey = null;
                while (!stop.WaitOne(200))
                {
                    ExternalSyncState state;
                    try { state = ExternalSyncMonitor.Poll(); }
                    catch { continue; }
                    if (state.Fingerprint == lastFp) continue;
                    lastFp = state.Fingerprint;
                    bool logIt = state.Found && state.LogKey != lastLogKey;
                    lastLogKey = state.LogKey;
                    ExternalSyncState captured = state;
                    PostUi(delegate () { ApplyExternalState(captured, logIt); });
                }
            });
            thread.IsBackground = true;
            thread.Name = "ExternalSyncMonitor";
            _externalThread = thread;
            thread.Start();
        }

        private void StopExternalMonitor()
        {
            ManualResetEvent stop = _externalStop;
            if (stop != null) stop.Set();
            Thread t = _externalThread;
            _externalThread = null;
            _externalStop = null;
            if (t != null && t.IsAlive)
            {
                try { t.Join(1500); } catch { }
            }
        }

        private void ApplyExternalState(ExternalSyncState state, bool logIt)
        {
            if (state == null || !state.Found)
            {
                _externalWasCompletion = false;
                if (_lastCompletedExternal != null)
                {
                    RenderExternalState(_lastCompletedExternal, true);
                    return;
                }
                _externalInfoLabel.Text = "未检测到外部 mobsync 同步窗口。";
                _externalList.BeginUpdate();
                try { _externalList.Items.Clear(); }
                finally { _externalList.EndUpdate(); }
                _externalProgressBar.Visible = false;
                if (_runner == null && !_syncing)
                {
                    _statusLabel.Text = "就绪";
                    _progressBar.Value = 0;
                }
                _tabExternal.Text = "外部 SyncMgr";
                return;
            }
            if (state.IsCompletion)
            {
                _lastCompletedExternal = state;
                if (!_externalWasCompletion)
                {
                    _externalWasCompletion = true;
                    SaveExternalHistory(state);
                }
            }
            else
            {
                _externalWasCompletion = false;
            }
            RenderExternalState(state, false);
            if (logIt) PostLog("[外部 SyncMgr] " + state.ToLogLine());
        }

        private void RenderExternalState(ExternalSyncState state, bool closedNotice)
        {
            var lines = new List<string>();
            if (closedNotice) lines.Add("最近一次外部同步结果（mobsync 窗口已关闭）");
            else lines.Add("窗口: " + state.DialogTitle + (string.IsNullOrEmpty(state.Headline) || state.Headline == state.DialogTitle ? "" : " — " + state.Headline));
            if (!string.IsNullOrEmpty(state.CurrentItemText))
            {
                lines.Add("当前: " + state.CurrentItemText + (string.IsNullOrEmpty(state.CurrentStatusText) ? "" : " (" + state.CurrentStatusText + ")"));
            }
            if (!string.IsNullOrEmpty(state.SummaryText)) lines.Add(state.SummaryText);
            if (state.HasProgress && state.ProgressMax > 0)
            {
                lines.Add("进度: " + state.ProgressValue + "/" + state.ProgressMax + (state.ProgressVisible ? "" : "（进度条隐藏）"));
            }
            _externalInfoLabel.Text = string.Join(Environment.NewLine, lines.ToArray());
            _externalList.BeginUpdate();
            try
            {
                _externalList.Items.Clear();
                foreach (ExternalSyncRow row in state.Rows)
                {
                    var lvi = new ListViewItem(row.Item);
                    lvi.SubItems.Add(row.Status);
                    lvi.SubItems.Add(row.Detail);
                    _externalList.Items.Add(lvi);
                }
            }
            finally { _externalList.EndUpdate(); }
            if (state.HasProgress && state.ProgressMax > state.ProgressMin)
            {
                _externalProgressBar.Visible = true;
                _externalProgressBar.Minimum = state.ProgressMin;
                _externalProgressBar.Maximum = state.ProgressMax;
                int barValue = state.ProgressVisible ? state.ProgressValue : state.ProgressMax;
                if (barValue < state.ProgressMin) barValue = state.ProgressMin;
                if (barValue > state.ProgressMax) barValue = state.ProgressMax;
                _externalProgressBar.Value = barValue;
                if (_runner == null && !_syncing)
                {
                    long percent = (long)(barValue - state.ProgressMin) * 100L / (state.ProgressMax - state.ProgressMin);
                    if (percent < 0) percent = 0;
                    if (percent > 100) percent = 100;
                    _progressBar.Value = (int)percent;
                    string current = string.IsNullOrEmpty(state.CurrentItemText) ? state.DialogTitle : state.CurrentItemText;
                    _statusLabel.Text = "外部 SyncMgr: " + current + " (" + barValue + "/" + state.ProgressMax + ")";
                }
            }
            else
            {
                _externalProgressBar.Visible = false;
                if (_runner == null && !_syncing)
                {
                    _statusLabel.Text = "外部 SyncMgr: " + state.DialogTitle;
                    _progressBar.Value = 0;
                }
            }
            _tabExternal.Text = (closedNotice ? "外部 SyncMgr 最近结果" : "外部 SyncMgr") + (state.Rows.Count > 0 ? " (" + state.Rows.Count + ")" : "");
        }

        private void SaveExternalHistory(ExternalSyncState state)
        {
            if (state == null) return;
            var session = new SyncHistorySession();
            session.StartedLocal = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            session.FinishedLocal = session.StartedLocal;
            session.Source = "外部 mobsync";
            session.Outcome = "完成";
            session.Summary = string.IsNullOrEmpty(state.SummaryText) ? (state.Headline ?? "") : state.SummaryText;
            foreach (ExternalSyncRow row in state.Rows)
            {
                var e = new SyncHistoryEntry();
                e.TimeLocal = DateTime.Now.ToString("MM-dd HH:mm:ss");
                e.HandlerName = "外部 SyncMgr";
                e.ItemName = row.Item;
                e.StatusType = row.Status;
                e.StatusText = row.Detail;
                e.Detail = "";
                session.Entries.Add(e);
            }
            if (session.Entries.Count == 0)
            {
                var e = new SyncHistoryEntry();
                e.TimeLocal = DateTime.Now.ToString("MM-dd HH:mm:ss");
                e.HandlerName = "外部 SyncMgr";
                e.ItemName = "(无逐项结果)";
                e.StatusType = "完成";
                e.StatusText = session.Summary;
                e.Detail = "";
                session.Entries.Add(e);
            }
            bool saved = SyncHistoryStore.Append(session);
            PostLog("[历史] 外部同步完成结果已" + (saved ? "保存。" : "保存失败。"));
            RefreshHistoryView();
            NotifySyncCompletion(session, true);
        }

        private SyncHistorySession SaveSelfHistory(List<SyncRunItemResult> results)
        {
            if (results == null || results.Count == 0) return null;
            SyncHistorySession session = SyncHistoryBuilder.CreateFromResults(results, _syncStartedLocal, "本程序");
            bool saved = SyncHistoryStore.Append(session);
            PostLog("[历史] " + session.Summary + (saved ? "（已保存）" : "（保存失败）"));
            RefreshHistoryView();
            return session;
        }

        private void RefreshHistoryView()
        {
            List<SyncHistorySession> sessions;
            try { sessions = SyncHistoryStore.Load(); }
            catch { sessions = new List<SyncHistorySession>(); }
            _historyList.BeginUpdate();
            try
            {
                _historyList.Items.Clear();
                foreach (SyncHistorySession s in sessions)
                {
                    if (s == null || s.Entries == null) continue;
                    foreach (SyncHistoryEntry e in s.Entries)
                    {
                        var lvi = new ListViewItem(string.IsNullOrEmpty(e.TimeLocal) ? (s.FinishedLocal ?? "") : e.TimeLocal);
                        lvi.SubItems.Add(s.Source ?? "");
                        lvi.SubItems.Add(e.HandlerName ?? "");
                        lvi.SubItems.Add(e.ItemName ?? "");
                        lvi.SubItems.Add(SyncDisplay.Status(e.StatusType));
                        string detail = e.StatusText ?? "";
                        if (!string.IsNullOrEmpty(e.Detail))
                        {
                            detail = detail.Length > 0 ? detail + " | " + e.Detail : e.Detail;
                        }
                        lvi.SubItems.Add(detail);
                        lvi.ToolTipText = (s.Summary ?? "") + Environment.NewLine + "开始: " + s.StartedLocal + "  结束: " + s.FinishedLocal;
                        _historyList.Items.Add(lvi);
                    }
                }
            }
            finally { _historyList.EndUpdate(); }
            _historyInfoLabel.Text = "历史记录保存在: " + SyncHistoryStore.GetStoragePath() + "（" + sessions.Count + " 次同步）";
        }

        private void ClearHistory()
        {
            if (MessageBox.Show(this, "确定清空所有同步历史吗？", "同步中心", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            bool ok = SyncHistoryStore.Clear();
            RefreshHistoryView();
            PostLog(ok ? "已清空同步历史。" : "清空同步历史失败。");
        }

        private string BuildHandlerDetails(HandlerSnapshot h)
        {
            var sb = new StringBuilder();
            if (h.IsModern)
            {
                sb.AppendLine("处理器: " + h.Name);
                sb.AppendLine("后端: " + (h.BackendName ?? SyncCenter.BackendName));
                sb.AppendLine("Handler ID: " + (h.HandlerId ?? "(无)"));
                sb.AppendLine("类型: " + (h.TypeLabel ?? ""));
                sb.AppendLine("注释: " + (h.Comment ?? ""));
                sb.AppendLine("激活: " + BoolText(h.Active) + "  启用: " + BoolText(h.Enabled) + "  连接: " + BoolText(h.Connected));
                sb.AppendLine("上次同步: " + (string.IsNullOrEmpty(h.LastSyncDisplay) ? "(未提供)" : h.LastSyncDisplay));
                sb.AppendLine("能力: 0x" + h.Capabilities.ToString("X") + "  策略: 0x" + h.Policies.ToString("X"));
                sb.AppendLine("同步项数量: " + h.Items.Count);
                if (!string.IsNullOrEmpty(h.Error)) sb.AppendLine("错误: " + h.Error);
                sb.AppendLine();
                sb.AppendLine("--- 调用记录 ---");
                foreach (string msg in h.Messages) sb.AppendLine(msg);
                return sb.ToString();
            }
            sb.AppendLine("处理器: " + h.Name);
            sb.AppendLine("CLSID: " + h.ClsidText);
            if (h.Registration != null)
            {
                string path = (h.Registration.Hive == "HKLM" ? SyncDiscovery.HklmHandlersPath : SyncDiscovery.HkcuHandlersPath);
                sb.AppendLine("注册位置: " + h.Registration.Hive + "\\" + path + "\\" + h.Registration.SubKeyName);
                sb.AppendLine("注册默认值: " + (h.Registration.DefaultName ?? "(无)"));
                sb.AppendLine("注册 DefaultIcon: " + (h.Registration.DefaultIcon ?? "(无)"));
                sb.AppendLine("注册 RegistrationFlags: " + (h.Registration.RegistrationFlags.HasValue ? "0x" + h.Registration.RegistrationFlags.Value.ToString("X") : "(无)"));
            }
            sb.AppendLine("COM 处理器名: " + (string.IsNullOrEmpty(h.ComHandlerName) ? "(无)" : h.ComHandlerName));
            sb.AppendLine("处理器标志: " + SyncMgrApi.HandlerFlagsText(h.HandlerFlags));
            sb.AppendLine("枚举用 Initialize 标志: " + h.InitFlagsText);
            sb.AppendLine("CoCreateInstance: " + SyncMgrApi.HrText(h.CoCreateHr) + "   Initialize: " + SyncMgrApi.HrText(h.InitHr) + "   Enum: " + SyncMgrApi.HrText(h.EnumHr));
            sb.AppendLine("同步项数量: " + h.Items.Count);
            if (!string.IsNullOrEmpty(h.Error)) sb.AppendLine("错误: " + h.Error);
            sb.AppendLine();
            sb.AppendLine("--- 调用记录 ---");
            foreach (string msg in h.Messages) sb.AppendLine(msg);
            return sb.ToString();
        }

        private string BuildItemDetails(ItemSnapshot item, HandlerSnapshot owner)
        {
            var sb = new StringBuilder();
            sb.AppendLine("同步项: " + item.Name);
            sb.AppendLine("ItemID: " + item.DisplayId);
            if (item.IsModern)
            {
                sb.AppendLine("后端: " + (owner != null && !string.IsNullOrEmpty(owner.BackendName) ? owner.BackendName : SyncCenter.BackendName));
                if (item.IsHandlerLevel) sb.AppendLine("同步级别: 处理器级（无子同步项，使用 StartHandlerSync）");
                sb.AppendLine("类型: " + (item.TypeLabel ?? ""));
                sb.AppendLine("注释: " + (item.Comment ?? ""));
                sb.AppendLine("启用: " + BoolText(item.Enabled) + "  连接: " + BoolText(item.Connected));
                sb.AppendLine("上次同步: " + item.LastUpdateDisplay);
                sb.AppendLine("能力: 0x" + item.Capabilities.ToString("X") + "  策略: 0x" + item.Policies.ToString("X"));
                if (owner != null) sb.AppendLine("所属处理器: " + owner.Name + " (" + owner.ClsidText + ")");
                return sb.ToString();
            }
            sb.AppendLine("标志: " + item.FlagsText);
            sb.AppendLine("默认勾选状态: " + item.StateText);
            sb.AppendLine("上次同步: " + item.LastUpdateDisplay);
            sb.AppendLine("  LASTUPDATETIME 标志: " + item.HasLastUpdateFlag);
            sb.AppendLine("  FILETIME(64bit): " + item.LastUpdateFileTime);
            if (item.LastUpdateUtc.HasValue)
            {
                sb.AppendLine("  上次同步(UTC): " + item.LastUpdateUtc.Value.ToString("yyyy-MM-dd HH:mm:ss"));
            }
            sb.AppendLine("图标: " + (item.Icon != null ? "有" : "无"));
            if (owner != null)
            {
                sb.AppendLine("所属处理器: " + owner.Name + " (" + owner.ClsidText + ")");
            }
            return sb.ToString();
        }

        private List<SyncJob> CollectCheckedJobs(out int totalItems)
        {
            var jobs = new List<SyncJob>();
            totalItems = 0;
            foreach (ListViewItem lvi in _itemList.Items)
            {
                if (!lvi.Checked) continue;
                var info = lvi.Tag as ItemRowInfo;
                if (info == null) continue;
                var job = new SyncJob();
                job.Handler = info.Handler;
                job.Items.Add(info.Item);
                jobs.Add(job);
                totalItems++;
            }
            return jobs;
        }

        private void BeginSync()
        {
            if (_busy) return;
            int totalItems;
            List<SyncJob> jobs = CollectCheckedJobs(out totalItems);
            if (totalItems == 0)
            {
                MessageBox.Show(this, "请先勾选要同步的同步项。", "同步中心", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            StartSyncJobs(jobs, totalItems, true);
        }

        private void StartSyncJobs(List<SyncJob> jobs, int totalItems, bool confirm)
        {
            if (jobs == null || jobs.Count == 0 || totalItems <= 0) return;
            var seenHandlers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (SyncJob job in jobs) seenHandlers.Add(job.Handler.HandlerKey);
            if (confirm)
            {
                string how = SyncCenter.IsModern
                    ? "同步将交给 " + SyncCenter.BackendName + " 执行。"
                    : "同步由本程序直接驱动 XP 的 ISyncMgrSynchronize 处理器，而不是调用 mobsync.exe。";
                string prompt = "将同步 " + seenHandlers.Count + " 个处理器、共 " + totalItems + " 个同步项。\n" +
                    how + "\n\n是否开始？";
                if (MessageBox.Show(this, prompt, "同步中心", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            }

            if (SyncCenter.IsModern)
            {
                StartModernSyncJobs(jobs, totalItems);
                return;
            }

            _syncing = true;
            _busy = true;
            _syncStartedLocal = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            _itemList.BeginUpdate();
            try
            {
                foreach (ListViewItem lvi in _itemList.Items)
                {
                    lvi.SubItems[3].Text = "就绪";
                    lvi.SubItems[4].Text = "";
                }
            }
            finally { _itemList.EndUpdate(); }
            UpdateButtons();
            _progressBar.Value = 0;
            _statusLabel.Text = "正在同步…";

            _runner = new SyncRunner(jobs, Handle);
            _runner.Log += PostLog;
            SyncRunner runner = _runner;
            _pollTimer.Start();

            var thread = new Thread(delegate ()
            {
                try
                {
                    runner.Run();
                }
                catch (Exception ex)
                {
                    PostLog("同步线程异常: " + ex.GetType().Name + ": " + ex.Message);
                }
                PostUi(delegate () { OnSyncFinished(runner); });
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.IsBackground = true;
            thread.Name = "XpSyncCenterSync";
            _workerThread = thread;
            thread.Start();
        }

        private void StartModernSyncJobs(List<SyncJob> jobs, int totalItems)
        {
            _syncing = true;
            _busy = true;
            _syncStartedLocal = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            _itemList.BeginUpdate();
            try
            {
                foreach (ListViewItem lvi in _itemList.Items)
                {
                    lvi.SubItems[3].Text = "等待 Windows Sync Center";
                    lvi.SubItems[4].Text = "";
                }
            }
            finally { _itemList.EndUpdate(); }
            UpdateButtons();
            _progressBar.Value = 0;
            _statusLabel.Text = "正在通过 Windows Sync Center 同步…";

            var runner = new ModernSyncRunner(jobs, Handle);
            runner.Log += PostLog;
            _modernRunner = runner;
            var thread = new Thread(delegate ()
            {
                try
                {
                    runner.Run();
                }
                catch (Exception ex)
                {
                    PostLog("现代同步线程异常: " + ex.GetType().Name + ": " + ex.Message);
                }
                PostUi(delegate () { OnModernSyncFinished(runner); });
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.IsBackground = true;
            thread.Name = "XpSyncCenterModernSync";
            thread.Start();
        }

        private void OnModernSyncFinished(ModernSyncRunner runner)
        {
            if (_modernRunner != runner) return;
            List<SyncRunItemResult> results = null;
            try { results = runner.GetResults(); } catch { }
            _syncing = false;
            _busy = false;
            _modernRunner = null;
            _progressBar.Value = 0;
            _statusLabel.Text = "同步结束";
            UpdateButtons();
            PostLog("同步结束。");
            SyncHistorySession session = SaveSelfHistory(results);
            _syncStartedLocal = null;
            NotifySyncCompletion(session, false);
            BeginRefresh();
        }

        private void OnSyncFinished(SyncRunner runner)
        {
            if (_runner != runner) return;
            _pollTimer.Stop();
            List<SyncRunItemResult> results = null;
            try { results = runner.GetResults(); } catch { }
            _syncing = false;
            _busy = false;
            _runner = null;
            _workerThread = null;
            _progressBar.Value = 0;
            _statusLabel.Text = "同步结束";
            UpdateButtons();
            PostLog("同步结束。");
            SyncHistorySession session = SaveSelfHistory(results);
            _syncStartedLocal = null;
            NotifySyncCompletion(session, false);
            BeginRefresh();
        }

        private void StopSync()
        {
            if (_modernRunner != null)
            {
                _modernRunner.RequestCancelAll();
                PostLog("已请求停止同步：调用 Windows Sync Center 的停止接口。");
                _btnStop.Enabled = false;
                return;
            }
            SyncRunner runner = _runner;
            if (runner == null) return;
            runner.RequestCancelAll();
            PostLog("已请求停止同步：处理器在下一次 Progress 回调时检查取消。");
            _btnStop.Enabled = false;
        }

        private void OpenMobsync()
        {
            if (!SyncCenter.OpenSystemUI(PostLog))
            {
                MessageBox.Show(this, "启动系统同步界面失败，请查看日志。", "同步中心", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void PollTimer_Tick(object sender, EventArgs e)
        {
            SyncRunner runner = _runner;
            if (runner == null) return;
            ProgressSnapshot p = runner.CurrentProgress;
            if (p == null)
            {
                _statusLabel.Text = "同步中…";
                return;
            }
            UpdateRowFromProgress(p);
            var parts = new List<string>();
            parts.Add(p.HandlerName);
            parts.Add(p.ItemName);
            if (p.HasStatusType) parts.Add(SyncDisplay.Status(SyncMgrApi.StatusTypeText(p.StatusType)));
            if (!string.IsNullOrEmpty(p.StatusText)) parts.Add(p.StatusText);
            if (p.HasProgressValue && p.HasProgressMax && p.ProgressMax > 0) parts.Add(p.ProgressValue + "/" + p.ProgressMax);
            _statusLabel.Text = string.Join(" | ", parts.ToArray());
            if (p.HasProgressValue && p.HasProgressMax && p.ProgressMax > 0)
            {
                long percent = (long)p.ProgressValue * 100L / p.ProgressMax;
                if (percent < 0) percent = 0;
                if (percent > 100) percent = 100;
                _progressBar.Value = (int)percent;
            }
            else
            {
                _progressBar.Value = 0;
            }
        }

        private void UpdateRowFromProgress(ProgressSnapshot p)
        {
            if (p == null) return;
            ListViewItem lvi;
            if (!_itemRows.TryGetValue(RowKey(p.HandlerName, p.ItemId.ToString("D")), out lvi)) return;
            if (p.HasStatusType)
            {
                string status = SyncDisplay.Status(SyncMgrApi.StatusTypeText(p.StatusType));
                if (!string.IsNullOrEmpty(p.StatusText))
                {
                    status = status.Length > 0 ? status + " - " + p.StatusText : p.StatusText;
                }
                lvi.SubItems[3].Text = status;
            }
            else if (!string.IsNullOrEmpty(p.StatusText))
            {
                lvi.SubItems[3].Text = p.StatusText;
            }
            if (p.HasProgressValue && p.HasProgressMax && p.ProgressMax > 0)
            {
                lvi.SubItems[4].Text = p.ProgressValue + "/" + p.ProgressMax;
            }
        }

        private static string BoolText(bool? value)
        {
            if (!value.HasValue) return "未知";
            return value.Value ? "是" : "否";
        }

        private void PostLog(string message)
        {
            if (IsDisposed) return;
            if (InvokeRequired)
            {
                try { BeginInvoke(new Action<string>(PostLog), message); } catch (ObjectDisposedException) { } catch (InvalidOperationException) { }
                return;
            }
            AppendLog(message);
        }

        private void AppendLog(string message)
        {
            if (_logBox == null || _logBox.IsDisposed) return;
            _logBox.AppendText(DateTime.Now.ToString("HH:mm:ss.fff") + "  " + message + Environment.NewLine);
        }

        private void PostUi(Action action)
        {
            if (IsDisposed) return;
            try
            {
                if (InvokeRequired) BeginInvoke(action);
                else action();
            }
            catch (ObjectDisposedException) { }
            catch (InvalidOperationException) { }
        }
    }
}
