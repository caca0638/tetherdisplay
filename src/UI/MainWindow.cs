using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using TetherDisplay.Core;

namespace TetherDisplay.UI
{
    public sealed class MainWindow : Window
    {
        private readonly string _rootDir;
        private readonly string _exePath;
        private readonly AppSettings _settings;
        private readonly AdbClient _adb;
        private readonly ApolloController _apollo;
        private readonly TrayManager _tray;
        private readonly DispatcherTimer _pollTimer;
        private readonly DispatcherTimer _extendConfirmTimer;
        private readonly string _simulateScenario;
        private readonly bool _headlessVerify;

        private bool _isBusy;
        private bool _isExtending;
        private bool _exitAfterExtend;
        private bool _wizardUserExpanded;
        private bool _wizardUserCollapsed;
        private DisplayLayoutSnapshot _pendingDisplaySnapshot;
        private DateTime _extendDeadlineUtc = DateTime.MinValue;
        private int _extendCountdownSec;
        private bool _watchdogPaused;
        private bool _isPolling;
        private bool _refreshRequested;
        private bool _allowExit;
        private bool _suppressCheckEvents;
        private int _watchdogFailCount;
        private DateTime _watchdogNextRetryUtc = DateTime.MinValue;
        private string _watchdogLinkIp;
        private string _activePairingPin;
        private DateTime _pairingPinExpiresUtc;
        private DateTime _lastThermalAlertUtc = DateTime.MinValue;
        private SystemSnapshot _lastSnapshot;

        // UI Elements
        private TextBlock _subtitleText;
        private Border _statusPill;
        private Ellipse _statusDot;
        private TextBlock _statusPillText;
        private Button _langBtn;
        private Button _minBtn;
        private Button _closeBtn;

        private Border _alertBanner;
        private TextBlock _alertText;
        private Button _alertHelpBtn;
        private Button _alertActionBtn;
        private Action _currentAlertAction;

        private Border _wizardCard;
        private TextBlock _wizardTitleText;
        private Button _wizardToggleBtn;
        private StackPanel _wizardBody;
        private Border[] _wizardPills = new Border[4];
        private TextBlock[] _wizardPillTexts = new TextBlock[4];
        private TextBlock _wizardStepText;
        private WrapPanel _wizardActions;
        private Button _wizRepairBtn;
        private Button _wizDhcpBtn;
        private Button _wizResetUsbBtn;
        private Button _wizCopyIpBtn;
        private Button _wizPinBtn;
        private Button _wizExtendBtn;
        private Button _wizScaleBtn;
        private Button _wizHelpBtn;

        private Border _keepRevertBanner;
        private TextBlock _keepRevertText;
        private Button _keepBtn;
        private Button _revertDisplayBtn;

        private Border _firstConnectBanner;
        private TextBlock _firstConnectTitle;
        private TextBlock _firstConnectText;
        private Button _firstConnectDismissBtn;

        private Button _heroBtn;
        private TextBlock _heroBtnTitle;
        private TextBlock _heroBtnSub;
        private CheckBox _adbModeCheck;
        private Grid _devicePickerPanel;
        private TextBlock _devicePickerLbl;
        private ComboBox _devicePickerCombo;
        private CheckBox _watchdogCheck;
        private CheckBox _startupCheck;

        private TextBlock _cardDisplayLbl;
        private TextBlock _cardDisplayMain;
        private TextBlock _cardDisplaySub;
        private TextBlock _cardUsbLbl;
        private TextBlock _cardUsbMain;
        private TextBlock _cardUsbSub;
        private TextBlock _cardDeviceLbl;
        private TextBlock _cardDeviceMain;
        private TextBlock _cardDeviceSub;
        private TextBlock _cardHealthLbl;
        private TextBlock _cardHealthMain;
        private TextBlock _cardHealthSub;

        private Button _amoledBtn;
        private Button _taskbarToggleBtn;
        private Button _dpiBtn;
        private Button _repairBtn;
        private Button _advSettingsBtn;
        private Button _revertBtn;
        private TextBlock _logTitleText;
        private Button _copyDiagBtn;
        private Button _exitLink;
        private TextBox _logBox;

        // Color Palette (Windows 11 Dark-Glass)
        private static readonly SolidColorBrush BgCanvas = BrushOf("#0D1117");
        private static readonly SolidColorBrush BgCard = BrushOf("#161B26");
        private static readonly SolidColorBrush BgRecessed = BrushOf("#0A0D12");
        private static readonly SolidColorBrush BorderSubtle = BrushOf("#263044");
        private static readonly SolidColorBrush TextPrimary = BrushOf("#F0F6FC");
        private static readonly SolidColorBrush TextMuted = BrushOf("#8B949E");
        private static readonly SolidColorBrush AccentGreen = BrushOf("#10B981");
        private static readonly SolidColorBrush AccentRed = BrushOf("#EF4444");
        private static readonly SolidColorBrush AccentRedDark = BrushOf("#7F1D1D");
        private static readonly SolidColorBrush AccentBlue = BrushOf("#3B82F6");
        private static readonly SolidColorBrush AccentAmber = BrushOf("#F59E0B");
        private static readonly SolidColorBrush AccentAmberBg = BrushOf("#2A2111");

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        public MainWindow(string rootDir, bool startMinimized)
            : this(rootDir, startMinimized, null, false)
        {
        }

        public MainWindow(string rootDir, bool startMinimized, string simulateScenario, bool headlessVerify)
        {
            _rootDir = rootDir;
            _exePath = System.IO.Path.Combine(rootDir, "TetherDisplay.exe");
            _simulateScenario = string.IsNullOrWhiteSpace(simulateScenario) ? null : simulateScenario.Trim().ToLowerInvariant();
            _headlessVerify = headlessVerify;
            _settings = (_simulateScenario != null || _headlessVerify) ? new AppSettings() : AppSettings.Load();
            Strings.SetLanguage(_settings.Language);

            _adb = new AdbClient(rootDir);
            _apollo = new ApolloController(rootDir);

            Rect workArea = SystemParameters.WorkArea;
            Size initSize = UiStateEvaluator.ComputeInitialWindowSize(workArea, 460, 820);
            Title = _simulateScenario != null ? string.Format("TetherDisplay [SIM: {0}]", _simulateScenario) : "TetherDisplay";
            Width = initSize.Width;
            Height = initSize.Height;
            MinWidth = workArea.Width > 0 ? Math.Min(400, workArea.Width) : 400;
            MinHeight = workArea.Height > 0 ? Math.Min(460, workArea.Height) : 460;
            if (workArea.Width > 0) MaxWidth = workArea.Width;
            if (workArea.Height > 0) MaxHeight = workArea.Height;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = false;
            Background = BgCanvas;
            ResizeMode = ResizeMode.CanResizeWithGrip;
            FontFamily = new FontFamily("Segoe UI");

            if (_simulateScenario != null) _allowExit = true;

            try
            {
                string asmLocation = Assembly.GetExecutingAssembly().Location;
                if (!string.IsNullOrEmpty(asmLocation) && File.Exists(asmLocation))
                {
                    using (var appIcon = System.Drawing.Icon.ExtractAssociatedIcon(asmLocation))
                    {
                        if (appIcon != null)
                        {
                            var bmpSrc = Imaging.CreateBitmapSourceFromHIcon(
                                appIcon.Handle,
                                Int32Rect.Empty,
                                System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
                            bmpSrc.Freeze();
                            Icon = bmpSrc;
                        }
                    }
                }
            }
            catch { }

            SourceInitialized += (s, e) =>
            {
                try
                {
                    IntPtr hwnd = new WindowInteropHelper(this).Handle;
                    int dark = 1;
                    DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int));
                    int round = 2;
                    DwmSetWindowAttribute(hwnd, 33, ref round, sizeof(int));
                }
                catch { }
            };

            BuildUi();
            ApplyStaticLanguage();
            SyncSettingsToCheckboxes();

            PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape)
                {
                    if (_simulateScenario == null && !_headlessVerify)
                    {
                        Hide();
                        e.Handled = true;
                    }
                }
                else if (e.Key == Key.F5)
                {
                    if (_simulateScenario == null && !_headlessVerify)
                    {
                        e.Handled = true;
                        var _ = RefreshStatusAsync();
                    }
                }
                else if (e.Key == Key.C && Keyboard.Modifiers == ModifierKeys.Control)
                {
                    var tb = Keyboard.FocusedElement as TextBox;
                    if (tb == null || tb.SelectionLength == 0)
                    {
                        CopyCurrentUsbIp();
                        e.Handled = true;
                    }
                }
            };

            if (!_headlessVerify && _simulateScenario == null)
            {
                _tray = new TrayManager();
                _tray.OnShowRequested += () => Dispatcher.BeginInvoke(new Action(RestoreFromTray));
                _tray.OnToggleMonitorRequested += () => Dispatcher.BeginInvoke(new Action(async () => await OnHeroToggleClickedAsync()));
                _tray.OnCopyIpRequested += () => Dispatcher.BeginInvoke(new Action(CopyCurrentUsbIp));
                _tray.OnDiagnosticsRequested += () => Dispatcher.BeginInvoke(new Action(async () => await OnCopyDiagnosticsClickedAsync()));
                _tray.OnOpenApolloUiRequested += () => Dispatcher.BeginInvoke(new Action(() => ApolloController.OpenApolloWebUi(false)));
                _tray.OnAdvancedSettingsRequested += () => Dispatcher.BeginInvoke(new Action(ShowAdvancedSettingsDialog));
                _tray.OnAmoledBrightnessRequested += () => Dispatcher.BeginInvoke(new Action(async () => await OnAmoledBrightnessClickedAsync()));
                _tray.OnWatchdogToggled += enabled => Dispatcher.BeginInvoke(new Action(() =>
                {
                    _settings.WatchdogEnabled = enabled;
                    _settings.Save();
                    SyncSettingsToCheckboxes();
                }));
                _tray.OnExitRequested += () => Dispatcher.BeginInvoke(new Action(ExitApplication));
            }

            _pollTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            _pollTimer.Tick += async (s, e) => await RefreshStatusAsync();

            _extendConfirmTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _extendConfirmTimer.Tick += (s, e) => OnExtendConfirmTick();

            if (_simulateScenario != null && !_headlessVerify)
            {
                SystemSnapshot simSnap;
                bool simAdb;
                if (SimulationScenarios.TryBuildScenario(_simulateScenario, out simSnap, out simAdb))
                {
                    _settings.AutoAdbEnabled = simAdb;
                    SyncSettingsToCheckboxes();
                    _lastSnapshot = simSnap;
                    RenderSnapshot(simSnap);
                }
            }

            Loaded += async (s, e) =>
            {
                if (_headlessVerify) return;
                if (_simulateScenario != null)
                {
                    AppendLog(Strings.F("sim_badge_fmt", _simulateScenario));
                    return;
                }
                if (!_pollTimer.IsEnabled)
                {
                    AppendLog(Strings.T("log_ready"));
                    if (!string.IsNullOrEmpty(_settings.LastError))
                    {
                        AppendLog("[WARN] " + _settings.LastError);
                    }
                    await RefreshStatusAsync();
                    _pollTimer.Start();
                }
            };

            Closing += (s, e) =>
            {
                if (!_allowExit)
                {
                    e.Cancel = true;
                    Hide();
                    if (_tray != null) _tray.ShowBalloon("TetherDisplay", Strings.T("tray_minimized_msg"), System.Windows.Forms.ToolTipIcon.Info);
                }
                else
                {
                    if (_pollTimer != null) _pollTimer.Stop();
                    if (_tray != null) _tray.Dispose();
                }
            };
        }

        public void StartBackgroundOnly()
        {
            AppendLog(Strings.T("log_ready"));
            Dispatcher.BeginInvoke(new Action(async () =>
            {
                await RefreshStatusAsync();
                _pollTimer.Start();
            }));
        }

        public void RestoreFromTray()
        {
            Show();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Activate();
            Topmost = true;
            Topmost = false;
            Focus();
        }

        public void ExitApplication()
        {
            if (_isExtending)
            {
                _exitAfterExtend = true;
                AppendLog(Strings.CurrentLang == "tr"
                    ? "[INFO] Ekran genişletme tamamlanınca geri alınıp çıkılacak..."
                    : "[INFO] Waiting for display extend to finish before reverting and exiting...");
                return;
            }
            if (_pendingDisplaySnapshot != null)
            {
                _extendConfirmTimer.Stop();
                var res = DisplayMonitor.RestoreDisplaySnapshot(_pendingDisplaySnapshot);
                if (res.Success)
                {
                    _pendingDisplaySnapshot = null;
                    _extendDeadlineUtc = DateTime.MinValue;
                }
                else
                {
                    _keepRevertText.Text = (Strings.CurrentLang == "tr"
                        ? "Geri yükleme başarısız — çıkmadan önce tekrar deneyin: "
                        : "Restore failed — retry before exiting: ") + res.Message;
                    _keepRevertBanner.Visibility = Visibility.Visible;
                    AppendLog("[WARN] " + res.Message);
                    return;
                }
            }
            _allowExit = true;
            if (_pollTimer != null) _pollTimer.Stop();
            if (_extendConfirmTimer != null) _extendConfirmTimer.Stop();
            if (_tray != null) _tray.Dispose();
            Close();
            Application.Current.Shutdown();
        }

        private void SyncSettingsToCheckboxes()
        {
            _suppressCheckEvents = true;
            try
            {
                _adbModeCheck.IsChecked = _settings.AutoAdbEnabled;
                _watchdogCheck.IsEnabled = _settings.AutoAdbEnabled;
                _watchdogCheck.IsChecked = _settings.AutoAdbEnabled && _settings.WatchdogEnabled;
                _startupCheck.IsChecked = _settings.StartWithWindows;
                _amoledBtn.IsEnabled = _settings.AutoAdbEnabled;
            }
            finally
            {
                _suppressCheckEvents = false;
            }
        }

        private void ApplyStaticLanguage()
        {
            _subtitleText.Text = Strings.T("subtitle") + "  ·  v" + ApolloController.AppVersion;
            _langBtn.Content = Strings.CurrentLang == "tr" ? "TR | en" : "tr | EN";
            _minBtn.ToolTip = Strings.T("tip_minimize");
            _closeBtn.ToolTip = Strings.T("tip_close");

            _adbModeCheck.Content = Strings.T("chk_adb");
            _devicePickerLbl.Text = Strings.T("lbl_device_picker");
            _watchdogCheck.Content = Strings.T("chk_watchdog");
            _startupCheck.Content = Strings.T("chk_startup");

            _cardDisplayLbl.Text = Strings.T("card_display");
            _cardUsbLbl.Text = Strings.T("card_usb");
            _cardDeviceLbl.Text = Strings.T("card_device");
            _cardHealthLbl.Text = Strings.T("card_health");

            _amoledBtn.Content = Strings.T("btn_amoled");
            _dpiBtn.Content = Strings.T("btn_dpi");
            _repairBtn.Content = Strings.T("btn_repair");
            _advSettingsBtn.Content = Strings.T("btn_adv_settings");
            _revertBtn.Content = Strings.T("btn_revert");
            _logTitleText.Text = Strings.T("log_title");
            _copyDiagBtn.Content = Strings.T("btn_copy_diag");
            _exitLink.Content = Strings.T("btn_exit");

            _wizardTitleText.Text = Strings.T("wiz_title");
            _wizardPillTexts[0].Text = "1 " + Strings.T("wiz_p1");
            _wizardPillTexts[1].Text = "2 " + Strings.T("wiz_p2");
            _wizardPillTexts[2].Text = "3 " + Strings.T("wiz_p3");
            _wizardPillTexts[3].Text = "4 " + Strings.T("wiz_p4");
            _wizRepairBtn.Content = Strings.T("wiz_step1_btn");
            _wizDhcpBtn.Content = Strings.T("btn_switch_dhcp");
            _wizResetUsbBtn.Content = Strings.T("btn_reset_usb");
            _wizCopyIpBtn.Content = Strings.T("wiz_copy_ip_btn");
            _wizPinBtn.Content = Strings.T("wiz_pin_btn");
            _wizExtendBtn.Content = Strings.T("wiz_extend_btn");
            _wizScaleBtn.Content = Strings.T("wiz_scale_btn");
            _wizHelpBtn.Content = Strings.T("btn_how_to_fix");
            _alertHelpBtn.ToolTip = Strings.T("btn_how_to_fix");
            _firstConnectTitle.Text = Strings.T("first_tip_title");
            _firstConnectDismissBtn.Content = Strings.T("first_tip_btn");
            _keepBtn.Content = Strings.T("wiz_keep_btn");
            _revertDisplayBtn.Content = Strings.T("wiz_revert_btn");
            if (_pendingDisplaySnapshot != null)
            {
                _keepRevertText.Text = Strings.F("wiz_keep_fmt", _extendCountdownSec);
            }

            if (_tray != null) _tray.RefreshLanguage();
            if (_lastSnapshot != null) RenderSnapshot(_lastSnapshot);
        }

        private void BuildUi()
        {
            var outerBorder = new Border
            {
                Background = BgCanvas,
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(1)
            };

            var outerGrid = new Grid();
            outerGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            outerGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var headerWrap = new Border { Padding = new Thickness(16, 13, 16, 0) };
            var bodyScroller = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Padding = new Thickness(16, 0, 12, 14)
            };
            bodyScroller.Loaded += (s, e) => ApplyDarkScrollBarVisual(bodyScroller);

            var rootStack = new Grid();
            rootStack.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 0: Header (moved to outerGrid)
            rootStack.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 1: Alert Banner
            rootStack.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 2: Keep/Revert Bar
            rootStack.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 3: Guided Setup Wizard
            rootStack.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 4: Hero Card
            rootStack.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 5: Telemetry 2x2
            rootStack.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 6: Quick Tools
            rootStack.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 7: Log

            // === 0. HEADER (Draggable) ===
            var header = new Grid { Margin = new Thickness(0, 0, 0, 10), Background = Brushes.Transparent };
            header.MouseLeftButtonDown += (s, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var titleStack = new StackPanel { Orientation = Orientation.Vertical };
            var titleRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            titleRow.Children.Add(new TextBlock
            {
                Text = "TetherDisplay",
                Foreground = TextPrimary,
                FontSize = 15.5,
                FontWeight = FontWeights.SemiBold
            });

            _statusPill = new Border
            {
                Margin = new Thickness(8, 1, 0, 0),
                Padding = new Thickness(7, 2, 7, 2),
                CornerRadius = new CornerRadius(10),
                Background = BrushOf("#1E293B"),
                VerticalAlignment = VerticalAlignment.Center
            };
            var pillRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _statusDot = new Ellipse { Width = 7, Height = 7, Fill = AccentBlue, Margin = new Thickness(0, 0, 5, 0) };
            _statusPillText = new TextBlock { Text = Strings.T("status_checking"), Foreground = TextPrimary, FontSize = 10, FontWeight = FontWeights.SemiBold };
            pillRow.Children.Add(_statusDot);
            pillRow.Children.Add(_statusPillText);
            _statusPill.Child = pillRow;
            titleRow.Children.Add(_statusPill);

            titleStack.Children.Add(titleRow);
            _subtitleText = new TextBlock
            {
                Foreground = TextMuted,
                FontSize = 10,
                Margin = new Thickness(0, 2, 0, 0)
            };
            titleStack.Children.Add(_subtitleText);
            Grid.SetColumn(titleStack, 0);
            header.Children.Add(titleStack);

            var winBtns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
            _langBtn = CreateHeaderButton("TR | en", "Türkçe / English");
            _langBtn.Width = 52;
            _langBtn.FontSize = 10;
            _langBtn.Click += (s, e) =>
            {
                string next = Strings.CurrentLang == "tr" ? "en" : "tr";
                Strings.SetLanguage(next);
                _settings.Language = next;
                _settings.Save();
                ApplyStaticLanguage();
            };
            _minBtn = CreateHeaderButton("—", "");
            _minBtn.Click += (s, e) => Hide();
            _closeBtn = CreateHeaderButton("✕", "");
            _closeBtn.Click += (s, e) => Close();
            winBtns.Children.Add(_langBtn);
            winBtns.Children.Add(_minBtn);
            winBtns.Children.Add(_closeBtn);
            Grid.SetColumn(winBtns, 1);
            header.Children.Add(winBtns);

            headerWrap.Child = header;
            Grid.SetRow(headerWrap, 0);
            outerGrid.Children.Add(headerWrap);

            // === 1. SMART ALERT BANNER ===
            _alertBanner = new Border
            {
                Visibility = Visibility.Collapsed,
                Margin = new Thickness(0, 0, 0, 10),
                Padding = new Thickness(10, 8, 10, 8),
                CornerRadius = new CornerRadius(9),
                Background = AccentAmberBg,
                BorderBrush = AccentAmber,
                BorderThickness = new Thickness(1)
            };
            var alertGrid = new Grid();
            alertGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            alertGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _alertText = new TextBlock
            {
                Foreground = BrushOf("#FDE68A"),
                FontSize = 10.5,
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(_alertText, 0);
            alertGrid.Children.Add(_alertText);

            var alertBtns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
            _alertHelpBtn = CreateSmallButton("?", BrushOf("#334155"), TextPrimary);
            _alertHelpBtn.Padding = new Thickness(7, 4, 7, 4);
            _alertHelpBtn.Margin = new Thickness(0, 0, 5, 0);
            _alertHelpBtn.ToolTip = Strings.T("btn_how_to_fix");
            _alertHelpBtn.Click += (s, e) => ShowTroubleshootingHelpDialog();
            _alertActionBtn = CreateSmallButton("Apply", AccentAmber, BrushOf("#111827"));
            _alertActionBtn.Click += (s, e) => { if (_currentAlertAction != null) _currentAlertAction(); };
            alertBtns.Children.Add(_alertHelpBtn);
            alertBtns.Children.Add(_alertActionBtn);
            Grid.SetColumn(alertBtns, 1);
            alertGrid.Children.Add(alertBtns);

            _alertBanner.Child = alertGrid;
            Grid.SetRow(_alertBanner, 1);
            rootStack.Children.Add(_alertBanner);

            // === 2. 15-SECOND KEEP / REVERT DISPLAY CONFIRMATION BAR ===
            _keepRevertBanner = new Border
            {
                Visibility = Visibility.Collapsed,
                Margin = new Thickness(0, 0, 0, 9),
                Padding = new Thickness(10, 8, 10, 8),
                CornerRadius = new CornerRadius(9),
                Background = AccentAmberBg,
                BorderBrush = AccentAmber,
                BorderThickness = new Thickness(1)
            };
            var krGrid = new Grid();
            krGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            krGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _keepRevertText = new TextBlock
            {
                Foreground = BrushOf("#FDE68A"),
                FontSize = 10.5,
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(_keepRevertText, 0);
            krGrid.Children.Add(_keepRevertText);
            var krBtns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
            _keepBtn = CreateSmallButton("Keep", AccentGreen, Brushes.White);
            _keepBtn.Margin = new Thickness(0, 0, 5, 0);
            _keepBtn.Click += (s, e) => ConfirmKeepExtendedDisplay();
            _revertDisplayBtn = CreateSmallButton("Revert", AccentRed, Brushes.White);
            _revertDisplayBtn.Click += (s, e) => RevertExtendedDisplay();
            krBtns.Children.Add(_keepBtn);
            krBtns.Children.Add(_revertDisplayBtn);
            Grid.SetColumn(krBtns, 1);
            krGrid.Children.Add(krBtns);
            _keepRevertBanner.Child = krGrid;

            _firstConnectBanner = new Border
            {
                Visibility = Visibility.Collapsed,
                Margin = new Thickness(0, 0, 0, 9),
                Padding = new Thickness(10, 8, 10, 8),
                CornerRadius = new CornerRadius(9),
                Background = BrushOf("#064E3B"),
                BorderBrush = AccentGreen,
                BorderThickness = new Thickness(1)
            };
            var fcGrid = new Grid();
            fcGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            fcGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var fcTextStack = new StackPanel();
            _firstConnectTitle = new TextBlock { Foreground = BrushOf("#A7F3D0"), FontSize = 10.5, FontWeight = FontWeights.Bold };
            _firstConnectText = new TextBlock { Foreground = BrushOf("#ECFDF5"), FontSize = 10, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };
            fcTextStack.Children.Add(_firstConnectTitle);
            fcTextStack.Children.Add(_firstConnectText);
            Grid.SetColumn(fcTextStack, 0);
            fcGrid.Children.Add(fcTextStack);
            _firstConnectDismissBtn = CreateSmallButton("Got it", AccentGreen, Brushes.White);
            _firstConnectDismissBtn.Margin = new Thickness(8, 0, 0, 0);
            _firstConnectDismissBtn.Click += (s, e) =>
            {
                _settings.FirstConnectTipDismissed = true;
                if (_simulateScenario == null && !_headlessVerify) _settings.Save();
                _firstConnectBanner.Visibility = Visibility.Collapsed;
            };
            Grid.SetColumn(_firstConnectDismissBtn, 1);
            fcGrid.Children.Add(_firstConnectDismissBtn);
            _firstConnectBanner.Child = fcGrid;

            var bannerStack = new StackPanel();
            bannerStack.Children.Add(_keepRevertBanner);
            bannerStack.Children.Add(_firstConnectBanner);
            Grid.SetRow(bannerStack, 2);
            rootStack.Children.Add(bannerStack);

            // === 3. COLLAPSIBLE 4-STEP GUIDED SETUP WIZARD ===
            _wizardCard = new Border
            {
                Margin = new Thickness(0, 0, 0, 9),
                Padding = new Thickness(11, 9, 11, 9),
                CornerRadius = new CornerRadius(11),
                Background = BgCard,
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(1)
            };
            var wizStack = new StackPanel();
            var wizHeader = new Grid();
            wizHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            wizHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _wizardTitleText = new TextBlock { Foreground = TextPrimary, FontSize = 11, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(_wizardTitleText, 0);
            wizHeader.Children.Add(_wizardTitleText);
            _wizardToggleBtn = new Button
            {
                Content = "Hide",
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = TextMuted,
                FontSize = 10,
                Cursor = Cursors.Hand,
                Padding = new Thickness(6, 1, 2, 1)
            };
            _wizardToggleBtn.Click += (s, e) =>
            {
                bool isVisible = _wizardBody.Visibility == Visibility.Visible;
                if (isVisible) { _wizardUserCollapsed = true; _wizardUserExpanded = false; }
                else { _wizardUserExpanded = true; _wizardUserCollapsed = false; }
                if (_lastSnapshot != null) RenderWizard(_lastSnapshot);
            };
            Grid.SetColumn(_wizardToggleBtn, 1);
            wizHeader.Children.Add(_wizardToggleBtn);
            wizStack.Children.Add(wizHeader);

            var pillGrid = new Grid { Margin = new Thickness(0, 7, 0, 0) };
            for (int i = 0; i < 4; i++)
            {
                if (i > 0) pillGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
                pillGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var pill = new Border
                {
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(4, 3, 4, 3),
                    Background = BrushOf("#1E293B")
                };
                var pt = new TextBlock
                {
                    FontSize = 9.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = TextMuted,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                pill.Child = pt;
                _wizardPills[i] = pill;
                _wizardPillTexts[i] = pt;
                Grid.SetColumn(pill, i * 2);
                pillGrid.Children.Add(pill);
            }
            wizStack.Children.Add(pillGrid);

            _wizardBody = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            _wizardStepText = new TextBlock
            {
                Foreground = TextMuted,
                FontSize = 10.2,
                TextWrapping = TextWrapping.Wrap
            };
            _wizardBody.Children.Add(_wizardStepText);

            _wizardActions = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 7, 0, 0) };
            _wizRepairBtn = CreateSmallButton("Install & Repair", AccentBlue, Brushes.White);
            _wizRepairBtn.Margin = new Thickness(0, 0, 6, 5);
            _wizRepairBtn.Click += async (s, e) => await RunInstallOrRevertAsync(false);

            _wizDhcpBtn = CreateSmallButton("Switch to DHCP", AccentAmber, BrushOf("#111827"));
            _wizDhcpBtn.Margin = new Thickness(0, 0, 6, 5);
            _wizDhcpBtn.Click += async (s, e) => await OnSwitchUsbToDhcpClickedAsync();

            _wizResetUsbBtn = CreateSmallButton("Reset USB Link", AccentAmber, BrushOf("#111827"));
            _wizResetUsbBtn.Margin = new Thickness(0, 0, 6, 5);
            _wizResetUsbBtn.Click += async (s, e) => await OnResetUsbLinkClickedAsync();

            _wizCopyIpBtn = CreateSmallButton("Copy IP", AccentBlue, Brushes.White);
            _wizCopyIpBtn.Margin = new Thickness(0, 0, 6, 5);
            _wizCopyIpBtn.Click += (s, e) => CopyCurrentUsbIp();

            _wizPinBtn = CreateSmallButton("PIN Page", BrushOf("#263044"), TextPrimary);
            _wizPinBtn.Margin = new Thickness(0, 0, 6, 5);
            _wizPinBtn.Click += (s, e) => ApolloController.OpenApolloWebUi(true);

            _wizExtendBtn = CreateSmallButton("Extend Display", AccentGreen, Brushes.White);
            _wizExtendBtn.Margin = new Thickness(0, 0, 6, 5);
            _wizExtendBtn.Click += async (s, e) => await OnExtendDisplayClickedAsync();

            _wizScaleBtn = CreateSmallButton("Adjust Scale", BrushOf("#263044"), TextPrimary);
            _wizScaleBtn.Margin = new Thickness(0, 0, 6, 5);
            _wizScaleBtn.Click += (s, e) => ApolloController.OpenWindowsDisplaySettings();

            _wizHelpBtn = CreateSmallButton("How do I fix this?", BrushOf("#1E293B"), BrushOf("#93C5FD"));
            _wizHelpBtn.Margin = new Thickness(0, 0, 6, 5);
            _wizHelpBtn.Click += (s, e) => ShowTroubleshootingHelpDialog();

            _wizardActions.Children.Add(_wizRepairBtn);
            _wizardActions.Children.Add(_wizDhcpBtn);
            _wizardActions.Children.Add(_wizResetUsbBtn);
            _wizardActions.Children.Add(_wizCopyIpBtn);
            _wizardActions.Children.Add(_wizPinBtn);
            _wizardActions.Children.Add(_wizExtendBtn);
            _wizardActions.Children.Add(_wizScaleBtn);
            _wizardActions.Children.Add(_wizHelpBtn);
            _wizardBody.Children.Add(_wizardActions);

            wizStack.Children.Add(_wizardBody);
            _wizardCard.Child = wizStack;
            Grid.SetRow(_wizardCard, 3);
            rootStack.Children.Add(_wizardCard);

            // === 4. HERO ACTION CARD ===
            var heroCard = new Border
            {
                Margin = new Thickness(0, 0, 0, 10),
                Padding = new Thickness(13),
                CornerRadius = new CornerRadius(12),
                Background = BgCard,
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(1)
            };
            var heroStack = new StackPanel();

            _heroBtn = new Button
            {
                Height = 52,
                Cursor = Cursors.Hand,
                BorderThickness = new Thickness(0),
                Background = AccentGreen,
                Foreground = Brushes.White
            };
            ApplyRoundedButtonTemplate(_heroBtn, 10);

            var heroBtnStack = new StackPanel { Orientation = Orientation.Vertical, HorizontalAlignment = HorizontalAlignment.Center };
            _heroBtnTitle = new TextBlock
            {
                FontSize = 14,
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            _heroBtnSub = new TextBlock
            {
                FontSize = 10,
                Foreground = BrushOf("#D1FAE5"),
                HorizontalAlignment = HorizontalAlignment.Center
            };
            heroBtnStack.Children.Add(_heroBtnTitle);
            heroBtnStack.Children.Add(_heroBtnSub);
            _heroBtn.Content = heroBtnStack;
            _heroBtn.Click += async (s, e) => await OnHeroToggleClickedAsync();
            heroStack.Children.Add(_heroBtn);

            // 3 Persistent Settings Toggles
            _adbModeCheck = new CheckBox { Foreground = TextPrimary, FontSize = 10.5, Margin = new Thickness(2, 10, 0, 0), Cursor = Cursors.Hand };
            _adbModeCheck.Checked += async (s, e) => await OnAdbModeChangedAsync(true);
            _adbModeCheck.Unchecked += async (s, e) => await OnAdbModeChangedAsync(false);
            heroStack.Children.Add(_adbModeCheck);

            // Multi-device serial picker (responsive 2-column grid for narrow screens)
            _devicePickerPanel = new Grid { Margin = new Thickness(2, 6, 0, 0), Visibility = Visibility.Collapsed };
            _devicePickerPanel.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _devicePickerPanel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _devicePickerLbl = new TextBlock { Foreground = TextMuted, FontSize = 10, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            _devicePickerCombo = new ComboBox { Height = 24, FontSize = 10.5, Foreground = BrushOf("#111827"), HorizontalAlignment = HorizontalAlignment.Stretch };
            Grid.SetColumn(_devicePickerLbl, 0);
            Grid.SetColumn(_devicePickerCombo, 1);
            _devicePickerCombo.SelectionChanged += async (s, e) =>
            {
                if (_suppressCheckEvents) return;
                var sel = _devicePickerCombo.SelectedItem as AdbDeviceEntry;
                if (sel != null && !string.Equals(_settings.SelectedDeviceSerial, sel.Serial, StringComparison.Ordinal))
                {
                    _settings.SelectedDeviceSerial = sel.Serial;
                    _watchdogPaused = false;
                    _watchdogFailCount = 0;
                    _watchdogNextRetryUtc = DateTime.MinValue;
                    string saveErr;
                    if (!_settings.Save(out saveErr))
                    {
                        AppendLog("[WARN] " + saveErr);
                    }
                    _lastSnapshot = null;
                    _refreshRequested = true;
                    AppendLog("Pinned ADB device -> " + sel.DisplayLabel);
                    await RefreshStatusAsync();
                }
            };
            _devicePickerPanel.Children.Add(_devicePickerLbl);
            _devicePickerPanel.Children.Add(_devicePickerCombo);
            heroStack.Children.Add(_devicePickerPanel);

            _watchdogCheck = new CheckBox { Foreground = TextMuted, FontSize = 10.5, Margin = new Thickness(2, 5, 0, 0), Cursor = Cursors.Hand };
            _watchdogCheck.Checked += (s, e) => { if (_suppressCheckEvents) return; _settings.WatchdogEnabled = true; _settings.Save(); AppendLog("HDMI Watchdog -> ON"); };
            _watchdogCheck.Unchecked += (s, e) => { if (_suppressCheckEvents) return; _settings.WatchdogEnabled = false; _settings.Save(); AppendLog("HDMI Watchdog -> OFF"); };
            heroStack.Children.Add(_watchdogCheck);

            _startupCheck = new CheckBox { Foreground = TextMuted, FontSize = 10.5, Margin = new Thickness(2, 5, 0, 0), Cursor = Cursors.Hand };
            _startupCheck.Checked += (s, e) => OnStartupToggled(true);
            _startupCheck.Unchecked += (s, e) => OnStartupToggled(false);
            heroStack.Children.Add(_startupCheck);

            heroCard.Child = heroStack;
            Grid.SetRow(heroCard, 4);
            rootStack.Children.Add(heroCard);

            // === 3. 2x2 LIVE TELEMETRY GRID ===
            var grid = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(8) });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var c1 = CreateTelemetryCard(out _cardDisplayLbl, out _cardDisplayMain, out _cardDisplaySub);
            Grid.SetRow(c1, 0); Grid.SetColumn(c1, 0); grid.Children.Add(c1);

            var c2 = CreateTelemetryCard(out _cardUsbLbl, out _cardUsbMain, out _cardUsbSub);
            Grid.SetRow(c2, 0); Grid.SetColumn(c2, 2); grid.Children.Add(c2);

            var c3 = CreateTelemetryCard(out _cardDeviceLbl, out _cardDeviceMain, out _cardDeviceSub);
            Grid.SetRow(c3, 2); Grid.SetColumn(c3, 0); grid.Children.Add(c3);

            var c4 = CreateTelemetryCard(out _cardHealthLbl, out _cardHealthMain, out _cardHealthSub);
            Grid.SetRow(c4, 2); Grid.SetColumn(c4, 2); grid.Children.Add(c4);

            Grid.SetRow(grid, 5);
            rootStack.Children.Add(grid);

            // === 4. QUICK TOOLS ===
            var toolsGrid = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            toolsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            toolsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            toolsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            toolsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            toolsGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(7) });
            toolsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            toolsGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(7) });
            toolsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            _amoledBtn = CreateToolButton("");
            _amoledBtn.Click += async (s, e) => await OnAmoledBrightnessClickedAsync();
            Grid.SetRow(_amoledBtn, 0); Grid.SetColumn(_amoledBtn, 0); toolsGrid.Children.Add(_amoledBtn);

            _taskbarToggleBtn = CreateToolButton("");
            _taskbarToggleBtn.Click += (s, e) =>
            {
                try
                {
                    bool hidden = ApolloController.ToggleSecondaryTaskbar();
                    _taskbarToggleBtn.Content = hidden ? Strings.T("btn_taskbar_hidden") : Strings.T("btn_taskbar_shown");
                    AppendLog(hidden ? "AMOLED: 2nd display taskbar hidden." : "2nd display taskbar restored.");
                }
                catch (Exception ex)
                {
                    AppendLog("[ERR] Taskbar toggle failed: " + ex.Message);
                }
            };
            Grid.SetRow(_taskbarToggleBtn, 0); Grid.SetColumn(_taskbarToggleBtn, 2); toolsGrid.Children.Add(_taskbarToggleBtn);

            _dpiBtn = CreateToolButton("");
            _dpiBtn.Click += (s, e) => ApolloController.OpenWindowsDisplaySettings();
            Grid.SetRow(_dpiBtn, 2); Grid.SetColumn(_dpiBtn, 0); toolsGrid.Children.Add(_dpiBtn);

            _repairBtn = CreateToolButton("");
            _repairBtn.Click += async (s, e) => await RunInstallOrRevertAsync(false);
            Grid.SetRow(_repairBtn, 2); Grid.SetColumn(_repairBtn, 2); toolsGrid.Children.Add(_repairBtn);

            _advSettingsBtn = CreateToolButton("");
            _advSettingsBtn.Height = 30;
            _advSettingsBtn.Click += (s, e) => ShowAdvancedSettingsDialog();
            Grid.SetRow(_advSettingsBtn, 4); Grid.SetColumn(_advSettingsBtn, 0);
            toolsGrid.Children.Add(_advSettingsBtn);

            _revertBtn = CreateToolButton("");
            _revertBtn.Height = 30;
            _revertBtn.Foreground = TextMuted;
            _revertBtn.Background = BrushOf("#131823");
            _revertBtn.Click += async (s, e) => await OnRevertAllClickedAsync();
            Grid.SetRow(_revertBtn, 4); Grid.SetColumn(_revertBtn, 2);
            toolsGrid.Children.Add(_revertBtn);

            Grid.SetRow(toolsGrid, 6);
            rootStack.Children.Add(toolsGrid);

            // === 5. LIVE ACTIVITY LOG ===
            var logBorder = new Border
            {
                Background = BgRecessed,
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(8, 6, 8, 6)
            };
            var logDock = new DockPanel();
            var logHeader = new Grid { Margin = new Thickness(0, 0, 0, 4) };
            _logTitleText = new TextBlock { Foreground = TextMuted, FontSize = 9.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            logHeader.Children.Add(_logTitleText);

            var logHeaderBtns = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };
            _copyDiagBtn = new Button
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = AccentBlue,
                FontSize = 9.5,
                Cursor = Cursors.Hand,
                Margin = new Thickness(0, 0, 8, 0),
                Padding = new Thickness(4, 0, 4, 0)
            };
            _copyDiagBtn.Click += async (s, e) => await OnCopyDiagnosticsClickedAsync();
            logHeaderBtns.Children.Add(_copyDiagBtn);

            _exitLink = new Button
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = TextMuted,
                FontSize = 9.5,
                Cursor = Cursors.Hand,
                Padding = new Thickness(4, 0, 4, 0)
            };
            _exitLink.Click += (s, e) => ExitApplication();
            logHeaderBtns.Children.Add(_exitLink);
            logHeader.Children.Add(logHeaderBtns);
            DockPanel.SetDock(logHeader, Dock.Top);
            logDock.Children.Add(logHeader);

            _logBox = new TextBox
            {
                Background = Brushes.Transparent,
                Foreground = BrushOf("#9CA3AF"),
                BorderThickness = new Thickness(0),
                FontFamily = new FontFamily("Consolas"),
                FontSize = 9.5,
                IsReadOnly = true,
                TextWrapping = TextWrapping.Wrap,
                MinHeight = 96,
                MaxHeight = 180,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            };
            logDock.Children.Add(_logBox);
            logBorder.Child = logDock;

            Grid.SetRow(logBorder, 7);
            rootStack.Children.Add(logBorder);

            bodyScroller.Content = rootStack;
            Grid.SetRow(bodyScroller, 1);
            outerGrid.Children.Add(bodyScroller);

            outerBorder.Child = outerGrid;
            Content = outerBorder;
        }

        private async Task OnAdbModeChangedAsync(bool enabled)
        {
            if (_suppressCheckEvents) return;
            _settings.AutoAdbEnabled = enabled;
            if (!enabled) _settings.WatchdogEnabled = false;
            _settings.Save();
            SyncSettingsToCheckboxes();
            AppendLog(enabled ? "Mode -> Full Auto (ADB)" : "Mode -> Safe Mode (Zero ADB)");
            await RefreshStatusAsync();
        }

        private void OnStartupToggled(bool enabled)
        {
            if (_suppressCheckEvents) return;
            string targetExe = File.Exists(_exePath) ? _exePath : System.Reflection.Assembly.GetExecutingAssembly().Location;
            if (AppSettings.SetStartWithWindows(enabled, targetExe))
            {
                _settings.StartWithWindows = enabled;
                _settings.Save();
                AppendLog(enabled ? "Windows Startup (Tray --minimized) -> ON" : "Windows Startup -> OFF");
            }
        }

        private async Task RunInstallOrRevertAsync(bool isRevert)
        {
            await RunInstallOrRevertAsync(isRevert, null, false);
        }

        private async Task RunInstallOrRevertAsync(bool isRevert, ApolloManagedOptions options, bool skipPreview)
        {
            if (_isBusy) return;
            if (!isRevert && !skipPreview)
            {
                if (!ShowRepairPreviewDialog(options))
                {
                    AppendLog(Strings.T("rep_cancelled_log"));
                    return;
                }
            }
            _isBusy = true;
            _repairBtn.IsEnabled = false;
            _revertBtn.IsEnabled = false;
            try
            {
                string adapter = "";
                if (!isRevert)
                {
                    if (_lastSnapshot != null && _lastSnapshot.UsbNetwork != null && _lastSnapshot.UsbNetwork.MultipleAdaptersDetected)
                    {
                        AppendLog("[WARN] Birden fazla USB ağ adaptörü algılandı — yanlış adaptörün değiştirilmemesi için gereksiz USB ağ adaptörünü çıkarın veya önce telefonunuzu ADB ile eşleştirin.");
                        return;
                    }
                    adapter = (_lastSnapshot != null && _lastSnapshot.UsbNetwork != null && _lastSnapshot.UsbNetwork.Found)
                        ? _lastSnapshot.UsbNetwork.AdapterName
                        : "";
                }

                if (!string.IsNullOrEmpty(adapter))
                {
                    AppendLog("Install/Repair -> Adapter: " + adapter);
                }
                else if (isRevert)
                {
                    AppendLog("Revert -> Restoring all backed-up adapters by GUID...");
                }

                var res = await Task.Run(() => isRevert
                    ? _apollo.RunRevertAllElevated()
                    : _apollo.RunInstallAndRepairElevated(adapter, options));

                AppendLog((res.Success ? "[OK] " : "[INFO/FAIL] ") + res.Message);

                if (isRevert && res.Success)
                {
                    _settings.StartWithWindows = AppSettings.IsStartWithWindowsEnabled();
                    _settings.LastSyncedIp = "";
                    _settings.LastSyncedTarget = "";
                    _settings.Save();
                    SyncSettingsToCheckboxes();
                }
            }
            catch (Exception ex)
            {
                AppendLog("[ERR] " + ex.Message);
            }
            finally
            {
                _isBusy = false;
                _repairBtn.IsEnabled = true;
                _revertBtn.IsEnabled = true;
            }
            await RefreshStatusAsync();
        }

        private async Task OnRevertAllClickedAsync()
        {
            var ans = MessageBox.Show(
                Strings.T("revert_confirm_msg"),
                Strings.T("revert_confirm_title"),
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (ans == MessageBoxResult.Yes)
            {
                await RunInstallOrRevertAsync(true);
            }
        }

        private async Task RefreshStatusAsync()
        {
            if (_isPolling)
            {
                _refreshRequested = true;
                return;
            }
            _isPolling = true;
            try
            {
                bool allowAdb = _settings.AutoAdbEnabled;
                string selectedSerial = _settings.SelectedDeviceSerial;
                var snap = await Task.Run(() => CaptureSnapshot(allowAdb, selectedSerial));
                if (allowAdb != _settings.AutoAdbEnabled || !string.Equals(selectedSerial, _settings.SelectedDeviceSerial, StringComparison.Ordinal))
                {
                    _refreshRequested = true;
                    return;
                }
                _lastSnapshot = snap;
                RenderSnapshot(snap);

                // 40°C Thermal Protection Alert (with 15-minute cooldown so it never spams)
                if (allowAdb && snap.Android != null && snap.Android.Connected && snap.Android.BatteryTempC >= 40.0)
                {
                    if ((DateTime.UtcNow - _lastThermalAlertUtc).TotalMinutes >= 15)
                    {
                        _lastThermalAlertUtc = DateTime.UtcNow;
                        string warnMsg = Strings.F("thermal_msg_fmt", snap.Android.BatteryTempC);
                        AppendLog("[THERMAL] " + warnMsg);
                        _tray.ShowBalloon(Strings.T("thermal_title"), warnMsg, System.Windows.Forms.ToolTipIcon.Warning);
                    }
                }

                // Controlled Watchdog retry with backoff (15s, 30s, 60s; max 3 attempts; resets on unplug!)
                bool pairingPinActive = !string.IsNullOrEmpty(_activePairingPin) && DateTime.UtcNow < _pairingPinExpiresUtc;
                if (_settings.AutoAdbEnabled && _settings.WatchdogEnabled && !_isBusy && !pairingPinActive)
                {
                    string curIp = (snap.UsbNetwork != null && snap.UsbNetwork.Found && !snap.UsbNetwork.IsApipa)
                        ? snap.UsbNetwork.IpAddress : null;

                    if (curIp != _watchdogLinkIp)
                    {
                        _watchdogLinkIp = curIp;
                        _watchdogPaused = false;
                        _watchdogFailCount = 0;
                        _watchdogNextRetryUtc = DateTime.MinValue;
                    }
                    if (snap.IsAndroidSessionActive)
                    {
                        _watchdogFailCount = 0;
                        _watchdogNextRetryUtc = DateTime.MinValue;
                    }
                    else if (!string.IsNullOrEmpty(curIp) && !_watchdogPaused && !snap.IsStaleVirtualDisplay && !snap.IsSubnetMismatch &&
                             (snap.UsbNetwork == null || !snap.UsbNetwork.IsLinkStalled) &&
                             snap.Apollo.Running && snap.Android.Connected && !snap.Android.SelectionRequired)
                    {
                        if (_watchdogFailCount < 3 && DateTime.UtcNow >= _watchdogNextRetryUtc)
                        {
                            AppendLog("[Watchdog] USB -> " + curIp);
                            bool connectedOk = await OnHeroToggleClickedAsync(true);
                            bool pinDialogShown = !string.IsNullOrEmpty(_activePairingPin) && DateTime.UtcNow < _pairingPinExpiresUtc;
                            if (connectedOk)
                            {
                                _watchdogFailCount = 0;
                                _watchdogNextRetryUtc = DateTime.MinValue;
                            }
                            else if (!pinDialogShown && !_watchdogPaused)
                            {
                                _watchdogFailCount++;
                                if (_watchdogFailCount < 3)
                                {
                                    int waitSec = _watchdogFailCount == 1 ? 15 : 30;
                                    _watchdogNextRetryUtc = DateTime.UtcNow.AddSeconds(waitSec);
                                    AppendLog(Strings.F("log_watchdog_retry_fmt", _watchdogFailCount, waitSec));
                                }
                                else
                                {
                                    AppendLog(Strings.T("log_watchdog_paused"));
                                }
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                AppendLog("Poll error: " + ex.Message);
            }
            finally
            {
                _isPolling = false;
                if (_refreshRequested)
                {
                    _refreshRequested = false;
                    var ignored = Dispatcher.BeginInvoke(new Action(async () => await RefreshStatusAsync()));
                }
            }
        }

        private SystemSnapshot CaptureSnapshot(bool allowAdb, string selectedSerial = null)
        {
            var displays = DisplayMonitor.GetActiveDisplays();
            DisplayInfo primary, apolloVirtual;
            System.Collections.Generic.List<DisplayInfo> otherPhysical;
            DisplayMonitor.ClassifyDisplays(displays, out primary, out apolloVirtual, out otherPhysical);

            var android = _adb.InspectDevice(allowAdb, selectedSerial ?? _settings.SelectedDeviceSerial);
            var usbNet = NetworkManager.Inspect(android.PhoneUsbIp, android.PhoneUsbPrefixLength);
            System.Collections.Generic.List<CcdPathSummary> ccdPaths;
            bool ccdOk = DisplayMonitor.TryGetActiveCcdPaths(out ccdPaths);
            bool hasApolloCcd = ccdOk && ccdPaths.Any(p => p != null && p.IsApolloTarget);
            bool isApolloCloned = ccdOk && DisplayMonitor.HasSharedApolloCcdSource(ccdPaths);
            bool hasIndependentCcd = ccdOk && DisplayMonitor.HasIndependentApolloCcdSource(ccdPaths);

            return new SystemSnapshot
            {
                PrimaryDisplay = primary,
                ApolloVirtualDisplay = apolloVirtual,
                OtherPhysicalDisplays = otherPhysical,
                Topology = DisplayMonitor.GetCurrentTopology(),
                CcdQuerySucceeded = ccdOk,
                HasApolloCcdTarget = hasApolloCcd,
                IsApolloCloned = isApolloCloned,
                HasIndependentCcdSource = hasIndependentCcd,
                UsbNetwork = usbNet,
                Android = android,
                Apollo = _apollo.Inspect()
            };
        }

        private void RenderSnapshot(SystemSnapshot s)
        {
            if (s == null) return;

            bool active = s.IsAndroidSessionActive;
            bool staleVda = s.IsStaleVirtualDisplay;
            bool canStop = active || staleVda;
            bool adbOn = _settings.AutoAdbEnabled;
            bool hasWarning = UiStateEvaluator.HasWarningState(s, adbOn);

            // Header pill
            if (active)
            {
                _statusDot.Fill = AccentGreen;
                _statusPillText.Text = s.ApolloVirtualDisplay != null
                    ? Strings.F("status_connected_fmt", s.ApolloVirtualDisplay.RefreshRateHz)
                    : (s.IsApolloCloned ? Strings.T("status_connected_cloned") : Strings.T("status_connected_attached"));
                _statusPill.Background = BrushOf("#064E3B");
            }
            else if (staleVda)
            {
                _statusDot.Fill = AccentAmber;
                _statusPillText.Text = Strings.T("val_stale_vda");
                _statusPill.Background = AccentAmberBg;
            }
            else if (!s.Apollo.Running)
            {
                _statusDot.Fill = AccentRed;
                _statusPillText.Text = Strings.T("status_apollo_off");
                _statusPill.Background = AccentRedDark;
            }
            else if (s.UsbNetwork.Found && !s.UsbNetwork.IsApipa && !s.UsbNetwork.IsLinkStalled && !s.IsSubnetMismatch)
            {
                _statusDot.Fill = AccentBlue;
                _statusPillText.Text = Strings.T("status_ready");
                _statusPill.Background = BrushOf("#1E3A8A");
            }
            else
            {
                _statusDot.Fill = AccentAmber;
                _statusPillText.Text = Strings.T("status_waiting");
                _statusPill.Background = AccentAmberBg;
            }

            // Hero button (decided strictly by Apollo virtual display + verified session, NEVER physical monitors!)
            if (!_isBusy)
            {
                _heroBtn.IsEnabled = true;
                if (canStop)
                {
                    _heroBtn.Background = AccentRed;
                    _heroBtnTitle.Text = Strings.T("hero_stop");
                    _heroBtnSub.Text = Strings.T("hero_stop_sub");
                    _heroBtnSub.Foreground = BrushOf("#FEE2E2");
                }
                else
                {
                    _heroBtn.Background = adbOn ? AccentGreen : AccentBlue;
                    _heroBtnTitle.Text = adbOn ? Strings.T("hero_start") : Strings.T("hero_start_safe");
                    if (s.UsbNetwork.Found && !string.IsNullOrEmpty(s.UsbNetwork.IpAddress))
                    {
                        _heroBtnSub.Text = adbOn
                            ? Strings.F("hero_start_sub_ip", s.UsbNetwork.IpAddress, s.UsbNetwork.IsStaticIp ? " (Static)" : "")
                            : Strings.T("hero_start_sub_safe");
                    }
                    else
                    {
                        _heroBtnSub.Text = Strings.T("hero_start_sub_wait");
                    }
                    _heroBtnSub.Foreground = adbOn ? BrushOf("#D1FAE5") : BrushOf("#DBEAFE");
                }
            }

            // Card 1: Android Virtual Display (plus informational indicator for any physical external monitors!)
            bool hasPhysExt = s.OtherPhysicalDisplays != null && s.OtherPhysicalDisplays.Count > 0;
            if (active || staleVda)
            {
                if (s.ApolloVirtualDisplay != null)
                {
                    _cardDisplayMain.Text = string.Format("{0}×{1} · {2} Hz", s.ApolloVirtualDisplay.Width, s.ApolloVirtualDisplay.Height, s.ApolloVirtualDisplay.RefreshRateHz);
                    _cardDisplayMain.Foreground = active ? AccentGreen : AccentAmber;
                    string extraPhys = hasPhysExt ? string.Format(" · +{0} HDMI", s.OtherPhysicalDisplays.Count) : "";
                    _cardDisplaySub.Text = Strings.F("val_dpi_fmt", s.ApolloVirtualDisplay.DpiPercent, Strings.T("val_virtual")) + extraPhys;
                }
                else
                {
                    _cardDisplayMain.Text = s.IsApolloCloned ? Strings.T("val_cloned_vda") : Strings.T("val_attached_vda");
                    _cardDisplayMain.Foreground = active ? (s.IsApolloCloned ? AccentAmber : AccentGreen) : AccentAmber;
                    _cardDisplaySub.Text = s.IsApolloCloned ? Strings.T("val_cloned_sub") : Strings.T("val_virtual");
                }
            }
            else
            {
                _cardDisplayMain.Text = Strings.T("val_off");
                _cardDisplayMain.Foreground = TextMuted;
                if (hasPhysExt)
                {
                    var ext = s.OtherPhysicalDisplays[0];
                    _cardDisplaySub.Text = Strings.F("val_phys_ext_fmt", s.OtherPhysicalDisplays.Count, ext.Width, ext.Height);
                }
                else
                {
                    _cardDisplaySub.Text = s.PrimaryDisplay != null
                        ? Strings.F("val_primary_fmt", s.PrimaryDisplay.Width, s.PrimaryDisplay.Height, s.PrimaryDisplay.RefreshRateHz)
                        : Strings.T("val_single");
                }
            }

            // Card 2: USB Network
            if (s.UsbNetwork.Found && s.UsbNetwork.IsLinkStalled)
            {
                _cardUsbMain.Text = Strings.T("val_link_stalled");
                _cardUsbMain.Foreground = AccentAmber;
                _cardUsbSub.Text = Strings.T("val_link_stalled_sub");
            }
            else if (s.UsbNetwork.Found && !s.UsbNetwork.IsApipa && !string.IsNullOrEmpty(s.UsbNetwork.IpAddress))
            {
                _cardUsbMain.Text = s.UsbNetwork.IpAddress;
                _cardUsbMain.Foreground = s.IsSubnetMismatch ? AccentAmber : TextPrimary;
                string mode = s.UsbNetwork.IsStaticIp ? Strings.T("val_static") : Strings.T("val_dhcp");
                string routeNote = s.UsbNetwork.InterfaceMetric.HasValue
                    ? (s.UsbNetwork.InterfaceMetric.Value > 0
                        ? Strings.F("val_metric_fmt", s.UsbNetwork.InterfaceMetric.Value)
                        : Strings.T("val_metric_auto"))
                    : (s.UsbNetwork.HasDefaultGateway ? Strings.T("val_has_gw") : Strings.T("val_no_gw"));
                _cardUsbSub.Text = mode + " · " + routeNote;
            }
            else if (s.UsbNetwork.MultipleAdaptersDetected)
            {
                _cardUsbMain.Text = Strings.CurrentLang == "tr" ? "Çoklu USB Adaptör" : "Multiple USB Adapters";
                _cardUsbMain.Foreground = AccentAmber;
                _cardUsbSub.Text = Strings.CurrentLang == "tr"
                    ? string.Format("{0} aday — hedefi netleştirin", s.UsbNetwork.Candidates.Count)
                    : string.Format("{0} candidates — narrow target", s.UsbNetwork.Candidates.Count);
            }
            else if (s.UsbNetwork.Found && s.UsbNetwork.IsApipa)
            {
                _cardUsbMain.Text = Strings.T("val_apipa");
                _cardUsbMain.Foreground = AccentAmber;
                _cardUsbSub.Text = Strings.T("val_apipa_sub");
            }
            else
            {
                _cardUsbMain.Text = Strings.T("val_disconnected");
                _cardUsbMain.Foreground = TextMuted;
                _cardUsbSub.Text = Strings.T("val_enable_tether");
            }

            _cardUsbSub.ToolTip = s.UsbNetwork.LastError;

            // Expose the device picker when the selected phone is missing or several devices are present.
            if (adbOn && s.Android.AvailableDevices != null && (s.Android.AvailableDevices.Count > 1 || s.Android.SelectionRequired))
            {
                _suppressCheckEvents = true;
                try
                {
                    _devicePickerPanel.Visibility = Visibility.Visible;
                    _devicePickerCombo.ItemsSource = s.Android.AvailableDevices;
                    _devicePickerCombo.DisplayMemberPath = "DisplayLabel";
                    var match = s.Android.AvailableDevices.FirstOrDefault(d => string.Equals(d.Serial, _settings.SelectedDeviceSerial, StringComparison.Ordinal));
                    _devicePickerCombo.SelectedItem = match;
                }
                finally { _suppressCheckEvents = false; }
            }
            else
            {
                _devicePickerPanel.Visibility = Visibility.Collapsed;
            }

            // Card 3: Android Device
            if (!adbOn)
            {
                _cardDeviceMain.Text = Strings.T("val_safe_mode");
                _cardDeviceMain.Foreground = AccentBlue;
                _cardDeviceSub.Text = Strings.T("val_safe_mode_sub");
            }
            else if (s.Android.SelectionRequired)
            {
                _cardDeviceMain.Text = Strings.T("val_adb_select");
                _cardDeviceMain.Foreground = AccentAmber;
                _cardDeviceSub.Text = Strings.T("val_adb_select_sub");
            }
            else if (s.Android.Connected)
            {
                _cardDeviceMain.Text = string.IsNullOrEmpty(s.Android.Model) ? s.Android.Serial : s.Android.Model;
                _cardDeviceMain.Foreground = TextPrimary;
                _cardDeviceSub.Text = string.Format("Android {0} · {1}", s.Android.AndroidVersion, s.Android.Serial);
            }
            else
            {
                _cardDeviceMain.Text = s.Android.AdbFound ? Strings.T("val_adb_wait") : Strings.T("val_adb_missing");
                _cardDeviceMain.Foreground = TextMuted;
                _cardDeviceSub.Text = !string.IsNullOrEmpty(s.Android.LastAdbError)
                    ? s.Android.LastAdbError
                    : (s.Android.AdbFound ? Strings.T("val_adb_wait_sub") : Strings.T("val_adb_missing_sub"));
            }

            // Card 4: AMOLED & Battery Health
            if (adbOn && s.Android.Connected && s.Android.BatteryLevel > 0)
            {
                _cardHealthMain.Text = Strings.F("val_health_fmt", s.Android.BatteryLevel, s.Android.BatteryTempC);
                if (s.Android.BatteryTempC >= 40.0) _cardHealthMain.Foreground = AccentRed;
                else if (s.Android.BatteryTempC >= 35.0) _cardHealthMain.Foreground = AccentAmber;
                else _cardHealthMain.Foreground = AccentGreen;
                _cardHealthSub.Text = Strings.F("val_bright_fmt", s.Android.BrightnessPercent, s.Android.BrightnessPercent <= 45 ? Strings.T("val_amoled_ok") : Strings.T("val_amoled_high"));
            }
            else
            {
                _cardHealthMain.Text = "—";
                _cardHealthMain.Foreground = TextMuted;
                _cardHealthSub.Text = Strings.T("val_health_wait");
            }

            _taskbarToggleBtn.Content = s.Apollo.SecondaryTaskbarHidden ? Strings.T("btn_taskbar_hidden") : Strings.T("btn_taskbar_shown");

            // Smart contextual alert banner (pure decision via UiStateEvaluator)
            var alert = UiStateEvaluator.EvaluateAlert(s, adbOn, _activePairingPin, _pairingPinExpiresUtc, DateTime.UtcNow);
            if (alert.IsVisible)
            {
                Action alertAction = null;
                switch (alert.ActionKind)
                {
                    case AlertActionKind.OpenApolloPin:
                        alertAction = () => ApolloController.OpenApolloWebUi(true);
                        break;
                    case AlertActionKind.RunInstallRepair:
                        alertAction = async () => await RunInstallOrRevertAsync(false);
                        break;
                    case AlertActionKind.ResetUsbLink:
                        alertAction = async () => await OnResetUsbLinkClickedAsync();
                        break;
                    case AlertActionKind.SwitchUsbToDhcp:
                        alertAction = async () => await OnSwitchUsbToDhcpClickedAsync();
                        break;
                    case AlertActionKind.OpenWindowsDisplaySettings:
                        alertAction = () => ApolloController.OpenWindowsDisplaySettings();
                        break;
                    default:
                        alertAction = HideAlert;
                        break;
                }
                ShowAlert(alert.Message, alert.ButtonText, alertAction);
            }
            else
            {
                HideAlert();
            }

            string tip = active
                ? (s.ApolloVirtualDisplay != null
                    ? string.Format("TetherDisplay - {0}x{1} {2}Hz", s.ApolloVirtualDisplay.Width, s.ApolloVirtualDisplay.Height, s.ApolloVirtualDisplay.RefreshRateHz)
                    : "TetherDisplay - " + (s.IsApolloCloned ? Strings.T("status_connected_cloned") : Strings.T("status_connected_attached")))
                : (s.UsbNetwork.Found ? "TetherDisplay - " + s.UsbNetwork.IpAddress : "TetherDisplay");
            if (_tray != null) _tray.UpdateState(canStop, hasWarning, tip, _settings.WatchdogEnabled, adbOn);

            RenderWizard(s);
        }

        private void RenderWizard(SystemSnapshot s)
        {
            if (s == null) return;
            var decision = UiStateEvaluator.EvaluateWizard(s);

            for (int i = 0; i < 4; i++)
            {
                if (decision.StepDone[i])
                {
                    _wizardPills[i].Background = BrushOf("#064E3B");
                    _wizardPillTexts[i].Foreground = BrushOf("#6EE7B7");
                }
                else if (i == decision.ActiveStepIndex)
                {
                    _wizardPills[i].Background = AccentAmberBg;
                    _wizardPillTexts[i].Foreground = BrushOf("#FCD34D");
                }
                else
                {
                    _wizardPills[i].Background = BrushOf("#1E293B");
                    _wizardPillTexts[i].Foreground = TextMuted;
                }
            }

            bool showBody = decision.AllDone ? _wizardUserExpanded : !_wizardUserCollapsed;
            _wizardBody.Visibility = showBody ? Visibility.Visible : Visibility.Collapsed;
            _wizardToggleBtn.Content = showBody ? Strings.T("wiz_toggle_hide") : Strings.T("wiz_toggle_show");

            _wizardStepText.Text = decision.Message;
            _wizRepairBtn.Visibility = decision.ShowRepair ? Visibility.Visible : Visibility.Collapsed;
            _wizDhcpBtn.Visibility = decision.ShowDhcp ? Visibility.Visible : Visibility.Collapsed;
            _wizResetUsbBtn.Visibility = decision.ShowResetUsb ? Visibility.Visible : Visibility.Collapsed;
            _wizCopyIpBtn.Visibility = decision.ShowCopyIp ? Visibility.Visible : Visibility.Collapsed;
            _wizPinBtn.Visibility = decision.ShowPin ? Visibility.Visible : Visibility.Collapsed;
            _wizExtendBtn.Visibility = decision.ShowExtend ? Visibility.Visible : Visibility.Collapsed;
            _wizScaleBtn.Visibility = decision.ShowScale ? Visibility.Visible : Visibility.Collapsed;
            _wizHelpBtn.Visibility = Visibility.Visible;
            _wizardActions.Visibility = Visibility.Visible;

            bool showFirstTip = s.IsAndroidSessionActive && s.IsApolloExtended && !_settings.FirstConnectTipDismissed;
            if (showFirstTip)
            {
                _firstConnectText.Text = TroubleshootingGuide.BuildFirstConnectTip(DisplayMonitor.ParsePlacementSide(_settings.ExtendSide));
                _firstConnectBanner.Visibility = Visibility.Visible;
            }
            else
            {
                _firstConnectBanner.Visibility = Visibility.Collapsed;
            }
        }

        public int RunHeadlessUiVerification()
        {
            if (Strings.VerifyCompleteness() != 0 || Strings.VerifyPlaceholderParity() != 0)
                return 10;

            var workAreas = new[]
            {
                new Rect(0, 0, 1366, 728),
                new Rect(0, 0, 1092, 582),
                new Rect(0, 0, 1280, 693),
                new Rect(0, 0, 960, 513)
            };
            foreach (var wa in workAreas)
            {
                var sz = UiStateEvaluator.ComputeInitialWindowSize(wa, 460, 820);
                if (sz.Width <= 0 || sz.Height <= 0 || sz.Width > wa.Width || sz.Height > wa.Height)
                    return 11;
            }

            string prevLang = Strings.CurrentLang;
            try
            {
                foreach (var lang in new[] { "tr", "en" })
                {
                    Strings.SetLanguage(lang);
                    ApplyStaticLanguage();
                    foreach (var name in SimulationScenarios.GetScenarioNames())
                    {
                        SystemSnapshot snap;
                        bool adbOn;
                        if (!SimulationScenarios.TryBuildScenario(name, out snap, out adbOn))
                            return 12;
                        _settings.AutoAdbEnabled = adbOn;
                        SyncSettingsToCheckboxes();
                        RenderSnapshot(snap);
                        string diag = ApolloController.BuildSafeDiagnosticsReport(
                            snap, ApolloController.AppVersion, "Windows 11 Verification", "", null, true);
                        if (string.IsNullOrWhiteSpace(diag) ||
                            diag.IndexOf("LikelyIssue:", StringComparison.Ordinal) < 0 ||
                            diag.IndexOf("RecommendedAction:", StringComparison.Ordinal) < 0)
                            return 13;
                        var topic = TroubleshootingGuide.Resolve(snap, adbOn);
                        if (topic == null || string.IsNullOrWhiteSpace(topic.TopicId) ||
                            string.IsNullOrWhiteSpace(topic.Title) ||
                            string.IsNullOrWhiteSpace(topic.LikelyIssue) ||
                            string.IsNullOrWhiteSpace(topic.RecommendedAction) ||
                            topic.Steps == null || topic.Steps.Length < 2)
                            return 16;
                    }

                    foreach (DisplayPlacementSide side in new[] { DisplayPlacementSide.Right, DisplayPlacementSide.Left, DisplayPlacementSide.Top, DisplayPlacementSide.Bottom })
                    {
                        string tip = TroubleshootingGuide.BuildFirstConnectTip(side);
                        if (string.IsNullOrWhiteSpace(tip) || tip.IndexOf("Win + Shift", StringComparison.Ordinal) < 0)
                            return 17;
                    }

                    var preview = ApolloConfigPlanner.BuildPreview(
                        "sunshine_name = SimPC\nmax_bitrate = 60000\n",
                        "{\"apps\":[{\"name\":\"TetherDisplay\",\"virtual-display\":true}]}",
                        new ApolloManagedOptions { Encoder = "auto", MaxBitrateKbps = 0, LanEncryptionEnabled = false });
                    if (string.IsNullOrWhiteSpace(preview.FormatReport()))
                        return 14;
                }

                var prim = new DisplayInfo { PosX = 0, PosY = 0, Width = 1920, Height = 1080 };
                var targ = new DisplayInfo { Width = 2340, Height = 1080 };
                int px, py;
                DisplayMonitor.ComputePlacementOrigin(prim, targ, DisplayPlacementSide.Right, out px, out py);
                if (px != 1920 || py != 0) return 15;
                DisplayMonitor.ComputePlacementOrigin(prim, targ, DisplayPlacementSide.Left, out px, out py);
                if (px != -2340 || py != 0) return 15;
                DisplayMonitor.ComputePlacementOrigin(prim, targ, DisplayPlacementSide.Top, out px, out py);
                if (px != 0 || py != -1080) return 15;
                DisplayMonitor.ComputePlacementOrigin(prim, targ, DisplayPlacementSide.Bottom, out px, out py);
                if (px != 0 || py != 1080) return 15;
            }
            finally
            {
                Strings.SetLanguage(prevLang);
            }
            return 0;
        }

        private async Task OnResetUsbLinkClickedAsync()
        {
            if (_isBusy) return;
            if (_lastSnapshot == null || _lastSnapshot.UsbNetwork == null ||
                !_lastSnapshot.UsbNetwork.Found || _lastSnapshot.UsbNetwork.MultipleAdaptersDetected ||
                string.IsNullOrWhiteSpace(_lastSnapshot.UsbNetwork.AdapterName))
            {
                AppendLog(Strings.T("val_enable_tether"));
                return;
            }

            _isBusy = true;
            _wizResetUsbBtn.IsEnabled = false;
            _wizDhcpBtn.IsEnabled = false;
            _repairBtn.IsEnabled = false;
            _revertBtn.IsEnabled = false;
            try
            {
                string candidateAdapter = _lastSnapshot.UsbNetwork.AdapterName;
                bool allowAdb = _settings.AutoAdbEnabled;
                string selectedSerial = _settings.SelectedDeviceSerial;

                var fresh = await Task.Run(() => CaptureSnapshot(allowAdb, selectedSerial));
                _lastSnapshot = fresh;
                if (fresh == null || fresh.UsbNetwork == null || !fresh.UsbNetwork.Found ||
                    fresh.UsbNetwork.MultipleAdaptersDetected ||
                    !string.Equals(fresh.UsbNetwork.AdapterName, candidateAdapter, StringComparison.OrdinalIgnoreCase))
                {
                    AppendLog(Strings.T("log_reset_usb_changed"));
                    return;
                }
                if (!fresh.UsbNetwork.IsLinkStalled)
                {
                    AppendLog(Strings.T("log_reset_usb_recovered"));
                    return;
                }

                string adapter = fresh.UsbNetwork.AdapterName;
                AppendLog(Strings.F("log_reset_usb_start", adapter));
                var res = await Task.Run(() => _apollo.RunResetUsbLinkElevated(adapter));
                AppendLog((res.Success ? "[OK] " : "[INFO/FAIL] ") + res.Message);
            }
            catch (Exception ex)
            {
                AppendLog("[ERR] " + ex.Message);
            }
            finally
            {
                _isBusy = false;
                _wizResetUsbBtn.IsEnabled = true;
                _wizDhcpBtn.IsEnabled = true;
                _repairBtn.IsEnabled = true;
                _revertBtn.IsEnabled = true;
            }
            await RefreshStatusAsync();
        }

        private async Task OnSwitchUsbToDhcpClickedAsync()
        {
            if (_isBusy) return;
            if (_lastSnapshot == null || _lastSnapshot.UsbNetwork == null ||
                !_lastSnapshot.UsbNetwork.Found || _lastSnapshot.UsbNetwork.MultipleAdaptersDetected ||
                string.IsNullOrWhiteSpace(_lastSnapshot.UsbNetwork.AdapterName))
            {
                AppendLog(Strings.T("val_enable_tether"));
                return;
            }

            _isBusy = true;
            _wizDhcpBtn.IsEnabled = false;
            _repairBtn.IsEnabled = false;
            _revertBtn.IsEnabled = false;
            try
            {
                string candidateAdapter = _lastSnapshot.UsbNetwork.AdapterName;
                bool allowAdb = _settings.AutoAdbEnabled;
                string selectedSerial = _settings.SelectedDeviceSerial;

                var fresh = await Task.Run(() => CaptureSnapshot(allowAdb, selectedSerial));
                _lastSnapshot = fresh;
                if (fresh == null || fresh.UsbNetwork == null || !fresh.UsbNetwork.Found ||
                    fresh.UsbNetwork.MultipleAdaptersDetected || !fresh.UsbNetwork.IsStaticIp ||
                    !fresh.IsSubnetMismatch ||
                    !string.Equals(fresh.UsbNetwork.AdapterName, candidateAdapter, StringComparison.OrdinalIgnoreCase))
                {
                    AppendLog(Strings.CurrentLang == "tr"
                        ? "[INFO] USB ağ durumu değiştiği için DHCP geçişi iptal edildi."
                        : "[INFO] USB network state changed — DHCP switch cancelled.");
                    return;
                }

                string adapter = fresh.UsbNetwork.AdapterName;
                AppendLog("DHCP Switch -> Adapter: " + adapter);
                var res = await Task.Run(() => _apollo.RunSwitchUsbToDhcpElevated(adapter));
                AppendLog((res.Success ? "[OK] " : "[INFO/FAIL] ") + res.Message);
            }
            catch (Exception ex)
            {
                AppendLog("[ERR] " + ex.Message);
            }
            finally
            {
                _isBusy = false;
                _wizDhcpBtn.IsEnabled = true;
                _repairBtn.IsEnabled = true;
                _revertBtn.IsEnabled = true;
            }
            await RefreshStatusAsync();
        }

        private async Task OnCopyDiagnosticsClickedAsync()
        {
            _copyDiagBtn.IsEnabled = false;
            try
            {
                var cachedSnap = _lastSnapshot;
                bool allowAdb = _settings.AutoAdbEnabled;
                string selectedSerial = _settings.SelectedDeviceSerial;

                string report = await Task.Run(() =>
                {
                    var snap = cachedSnap ?? CaptureSnapshot(allowAdb, selectedSerial);
                    string lastStatus;
                    string[] lastFailed;
                    ApolloController.ReadLastReportSummaryFields(out lastStatus, out lastFailed);
                    return ApolloController.BuildSafeDiagnosticsReport(
                        snap,
                        ApolloController.AppVersion,
                        Environment.OSVersion.VersionString,
                        lastStatus,
                        lastFailed,
                        _apollo.IsManifestPresent());
                });

                ShowDiagnosticsPreviewDialog(report);
            }
            catch (Exception ex)
            {
                AppendLog("[WARN] Diagnostics error: " + ex.Message);
            }
            finally
            {
                _copyDiagBtn.IsEnabled = true;
            }
        }

        private void ShowDiagnosticsPreviewDialog(string report)
        {
            Rect wa = SystemParameters.WorkArea;
            var dlg = new Window
            {
                Title = Strings.T("diag_preview_title"),
                Owner = IsVisible ? this : null,
                WindowStartupLocation = IsVisible ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
                Width = wa.Width > 0 ? Math.Min(540, Math.Max(360, wa.Width - 40)) : 540,
                Height = wa.Height > 0 ? Math.Min(430, Math.Max(300, wa.Height - 60)) : 430,
                Background = BgCanvas,
                Foreground = TextPrimary,
                ResizeMode = ResizeMode.CanResize,
                FontFamily = new FontFamily("Segoe UI")
            };

            var root = new DockPanel { Margin = new Thickness(16) };
            var note = new TextBlock
            {
                Text = Strings.T("diag_preview_note"),
                Foreground = TextMuted,
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 10)
            };
            DockPanel.SetDock(note, Dock.Top);
            root.Children.Add(note);

            var btnRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 12, 0, 0)
            };
            var copyBtn = new Button
            {
                Content = Strings.T("diag_preview_copy"),
                Padding = new Thickness(14, 7, 14, 7),
                Margin = new Thickness(0, 0, 8, 0),
                Background = AccentBlue,
                Foreground = TextPrimary,
                BorderThickness = new Thickness(0),
                FontWeight = FontWeights.SemiBold,
                Cursor = Cursors.Hand
            };
            ApplyRoundedButtonTemplate(copyBtn, 6);
            var closeBtn = new Button
            {
                Content = Strings.T("diag_preview_close"),
                Padding = new Thickness(14, 7, 14, 7),
                Background = BgCard,
                Foreground = TextPrimary,
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand
            };
            ApplyRoundedButtonTemplate(closeBtn, 6);

            copyBtn.Click += (s, e) =>
            {
                try
                {
                    Clipboard.SetText(report);
                    copyBtn.Content = Strings.T("diag_preview_copied_btn");
                    AppendLog(Strings.T("log_diag_copied"));
                }
                catch (Exception ex)
                {
                    AppendLog("[WARN] Clipboard error: " + ex.Message);
                }
            };
            closeBtn.Click += (s, e) => dlg.Close();
            btnRow.Children.Add(copyBtn);
            btnRow.Children.Add(closeBtn);
            DockPanel.SetDock(btnRow, Dock.Bottom);
            root.Children.Add(btnRow);

            var previewBox = new TextBox
            {
                Text = report,
                IsReadOnly = true,
                TextWrapping = TextWrapping.NoWrap,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Background = BgRecessed,
                Foreground = BrushOf("#E5E7EB"),
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(1),
                FontFamily = new FontFamily("Consolas"),
                FontSize = 11,
                Padding = new Thickness(10)
            };
            root.Children.Add(previewBox);
            dlg.Content = root;
            dlg.ShowDialog();
        }

        private bool ShowRepairPreviewDialog(ApolloManagedOptions options)
        {
            string confText, appsText;
            _apollo.ReadCurrentApolloConfigFiles(out confText, out appsText);
            var preview = ApolloConfigPlanner.BuildPreview(confText, appsText, options);
            string report = preview.FormatReport();

            Rect wa = SystemParameters.WorkArea;
            var dlg = new Window
            {
                Title = Strings.T("rep_preview_title"),
                Owner = IsVisible ? this : null,
                WindowStartupLocation = IsVisible ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
                Width = wa.Width > 0 ? Math.Min(560, Math.Max(380, wa.Width - 40)) : 560,
                Height = wa.Height > 0 ? Math.Min(460, Math.Max(320, wa.Height - 60)) : 460,
                Background = BgCanvas,
                Foreground = TextPrimary,
                ResizeMode = ResizeMode.CanResize,
                FontFamily = new FontFamily("Segoe UI")
            };

            var root = new DockPanel { Margin = new Thickness(16) };
            var note = new TextBlock
            {
                Text = Strings.T("rep_preview_note"),
                Foreground = TextMuted,
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 10)
            };
            DockPanel.SetDock(note, Dock.Top);
            root.Children.Add(note);

            var btnRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 12, 0, 0)
            };
            var confirmBtn = new Button
            {
                Content = Strings.T("rep_preview_confirm"),
                Padding = new Thickness(14, 7, 14, 7),
                Margin = new Thickness(0, 0, 8, 0),
                Background = AccentGreen,
                Foreground = TextPrimary,
                BorderThickness = new Thickness(0),
                FontWeight = FontWeights.SemiBold,
                Cursor = Cursors.Hand
            };
            ApplyRoundedButtonTemplate(confirmBtn, 6);
            var cancelBtn = new Button
            {
                Content = Strings.T("rep_preview_cancel"),
                Padding = new Thickness(14, 7, 14, 7),
                Background = BgCard,
                Foreground = TextPrimary,
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand
            };
            ApplyRoundedButtonTemplate(cancelBtn, 6);
            confirmBtn.Click += (s, e) => { dlg.DialogResult = true; dlg.Close(); };
            cancelBtn.Click += (s, e) => { dlg.DialogResult = false; dlg.Close(); };
            btnRow.Children.Add(confirmBtn);
            btnRow.Children.Add(cancelBtn);
            DockPanel.SetDock(btnRow, Dock.Bottom);
            root.Children.Add(btnRow);

            var box = new TextBox
            {
                Text = report,
                IsReadOnly = true,
                TextWrapping = TextWrapping.Wrap,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Background = BgRecessed,
                Foreground = BrushOf("#E5E7EB"),
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(1),
                FontFamily = new FontFamily("Consolas"),
                FontSize = 11,
                Padding = new Thickness(10)
            };
            root.Children.Add(box);
            dlg.Content = root;
            bool? result = dlg.ShowDialog();
            return result == true;
        }

        private void ShowAdvancedSettingsDialog()
        {
            string confText, appsText;
            _apollo.ReadCurrentApolloConfigFiles(out confText, out appsText);
            var current = ApolloConfigPlanner.ReadCurrentSettings(confText);
            var currentSide = DisplayMonitor.ParsePlacementSide(_settings.ExtendSide);

            Rect wa = SystemParameters.WorkArea;
            var dlg = new Window
            {
                Title = Strings.T("adv_title"),
                Owner = IsVisible ? this : null,
                WindowStartupLocation = IsVisible ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
                Width = wa.Width > 0 ? Math.Min(480, Math.Max(380, wa.Width - 40)) : 480,
                Height = wa.Height > 0 ? Math.Min(540, Math.Max(380, wa.Height - 60)) : 540,
                Background = BgCanvas,
                Foreground = TextPrimary,
                ResizeMode = ResizeMode.CanResize,
                FontFamily = new FontFamily("Segoe UI")
            };

            var scroller = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            var stack = new StackPanel { Margin = new Thickness(18) };

            stack.Children.Add(new TextBlock
            {
                Text = Strings.T("adv_subtitle"),
                Foreground = TextMuted,
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 14)
            });

            // Bitrate cap
            stack.Children.Add(new TextBlock { Text = Strings.T("adv_bitrate_lbl"), Foreground = TextPrimary, FontSize = 11.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 5) });
            var bitrateAutoRb = new RadioButton { Content = Strings.T("adv_bitrate_auto"), Foreground = TextPrimary, FontSize = 11, Margin = new Thickness(0, 0, 0, 4), IsChecked = current.MaxBitrateKbps <= 0 };
            var bitrateCustomRb = new RadioButton { Content = Strings.T("adv_bitrate_custom"), Foreground = TextPrimary, FontSize = 11, Margin = new Thickness(0, 0, 0, 4), IsChecked = current.MaxBitrateKbps > 0 };
            var bitrateBox = new TextBox
            {
                Text = current.MaxBitrateKbps > 0 ? current.MaxBitrateKbps.ToString() : "40000",
                Width = 140,
                HorizontalAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(6, 4, 6, 4),
                Margin = new Thickness(20, 0, 0, 4),
                Background = BgRecessed,
                Foreground = TextPrimary,
                BorderBrush = BorderSubtle,
                IsEnabled = current.MaxBitrateKbps > 0
            };
            bitrateAutoRb.Checked += (s, e) => bitrateBox.IsEnabled = false;
            bitrateCustomRb.Checked += (s, e) => bitrateBox.IsEnabled = true;
            stack.Children.Add(bitrateAutoRb);
            stack.Children.Add(bitrateCustomRb);
            stack.Children.Add(bitrateBox);
            stack.Children.Add(new TextBlock { Text = Strings.T("adv_bitrate_hint"), Foreground = TextMuted, FontSize = 10, Margin = new Thickness(20, 0, 0, 12), TextWrapping = TextWrapping.Wrap });

            // Encoder
            stack.Children.Add(new TextBlock { Text = Strings.T("adv_encoder_lbl"), Foreground = TextPrimary, FontSize = 11.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 5) });
            var encCombo = new ComboBox { Margin = new Thickness(0, 0, 0, 12), Padding = new Thickness(6, 4, 6, 4), Foreground = BrushOf("#111827"), Background = Brushes.White };
            foreach (var enc in ApolloConfigPlanner.AllowedEncoders) encCombo.Items.Add(new ComboBoxItem { Content = enc, Tag = enc, Foreground = BrushOf("#111827") });
            int encIdx = Array.IndexOf(ApolloConfigPlanner.AllowedEncoders, current.Encoder);
            encCombo.SelectedIndex = encIdx >= 0 ? encIdx : 0;
            stack.Children.Add(encCombo);

            // LAN encryption mode
            stack.Children.Add(new TextBlock { Text = Strings.T("adv_enc_lbl"), Foreground = TextPrimary, FontSize = 11.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 5) });
            var encUsbRb = new RadioButton { Content = Strings.T("adv_enc_usb"), Foreground = TextPrimary, FontSize = 11, Margin = new Thickness(0, 0, 0, 4), IsChecked = !current.LanEncryptionEnabled };
            var encWifiRb = new RadioButton { Content = Strings.T("adv_enc_wifi"), Foreground = TextPrimary, FontSize = 11, Margin = new Thickness(0, 0, 0, 4), IsChecked = current.LanEncryptionEnabled };
            var encWarn = new TextBlock
            {
                Text = Strings.T("adv_enc_wifi_warn"),
                Foreground = AccentAmber,
                FontSize = 10,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(20, 0, 0, 12),
                Visibility = current.LanEncryptionEnabled ? Visibility.Visible : Visibility.Collapsed
            };
            encUsbRb.Checked += (s, e) => encWarn.Visibility = Visibility.Collapsed;
            encWifiRb.Checked += (s, e) => encWarn.Visibility = Visibility.Visible;
            stack.Children.Add(encUsbRb);
            stack.Children.Add(encWifiRb);
            stack.Children.Add(encWarn);

            // Preferred Extend Placement
            stack.Children.Add(new TextBlock { Text = Strings.T("adv_side_lbl"), Foreground = TextPrimary, FontSize = 11.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 5) });
            var sideCombo = new ComboBox { Margin = new Thickness(0, 0, 0, 14), Padding = new Thickness(6, 4, 6, 4), Foreground = BrushOf("#111827"), Background = Brushes.White };
            sideCombo.Items.Add(new ComboBoxItem { Tag = "Right", Content = Strings.T("adv_side_right"), Foreground = BrushOf("#111827") });
            sideCombo.Items.Add(new ComboBoxItem { Tag = "Left", Content = Strings.T("adv_side_left"), Foreground = BrushOf("#111827") });
            sideCombo.Items.Add(new ComboBoxItem { Tag = "Top", Content = Strings.T("adv_side_top"), Foreground = BrushOf("#111827") });
            sideCombo.Items.Add(new ComboBoxItem { Tag = "Bottom", Content = Strings.T("adv_side_bottom"), Foreground = BrushOf("#111827") });
            int sideIdx = currentSide == DisplayPlacementSide.Left ? 1 :
                          currentSide == DisplayPlacementSide.Top ? 2 :
                          currentSide == DisplayPlacementSide.Bottom ? 3 : 0;
            sideCombo.SelectedIndex = sideIdx;
            stack.Children.Add(sideCombo);

            // Recovery & Backup Center
            var rec = ApolloController.InspectRecoveryStatus();
            var recBorder = new Border
            {
                Background = BgCard,
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 0, 0, 12)
            };
            var recStack = new StackPanel();
            recStack.Children.Add(new TextBlock { Text = Strings.T("adv_recovery_title"), Foreground = TextPrimary, FontSize = 11, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) });
            string backupLine = rec.HasMachineBackup
                ? Strings.F("adv_backup_present_fmt", string.IsNullOrEmpty(rec.BackupCapturedAt) ? "OK" : rec.BackupCapturedAt)
                : Strings.T("adv_backup_missing");
            recStack.Children.Add(new TextBlock { Text = backupLine, Foreground = rec.HasMachineBackup ? AccentGreen : TextMuted, FontSize = 10, TextWrapping = TextWrapping.Wrap });
            recStack.Children.Add(new TextBlock { Text = Strings.F("adv_last_repair_fmt", rec.LastReportStatus), Foreground = TextMuted, FontSize = 10, Margin = new Thickness(0, 2, 0, 4) });
            recStack.Children.Add(new TextBlock { Text = Strings.T("adv_privacy_folder_note"), Foreground = AccentAmber, FontSize = 9.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) });
            var recBtns = new WrapPanel { Orientation = Orientation.Horizontal };
            var openApolloBtn = CreateSmallButton(Strings.T("adv_open_apollo_dir"), BrushOf("#1E293B"), TextPrimary);
            openApolloBtn.Margin = new Thickness(0, 0, 6, 4);
            openApolloBtn.Click += (s, e) => ApolloController.OpenFolderInExplorer(ApolloController.GetApolloConfigFolder());
            var openDataBtn = CreateSmallButton(Strings.T("adv_open_appdata_dir"), BrushOf("#1E293B"), TextPrimary);
            openDataBtn.Margin = new Thickness(0, 0, 6, 4);
            openDataBtn.Click += (s, e) => ApolloController.OpenFolderInExplorer(ApolloController.GetTetherDisplayDataFolder());
            var revertNowBtn = CreateSmallButton(Strings.T("adv_revert_now_btn"), AccentRedDark, TextPrimary);
            revertNowBtn.Margin = new Thickness(0, 0, 6, 4);
            revertNowBtn.Click += async (s, e) => { dlg.Close(); await OnRevertAllClickedAsync(); };
            recBtns.Children.Add(openApolloBtn);
            recBtns.Children.Add(openDataBtn);
            recBtns.Children.Add(revertNowBtn);
            recStack.Children.Add(recBtns);
            recBorder.Child = recStack;
            stack.Children.Add(recBorder);

            // Action error label
            var errText = new TextBlock { Foreground = AccentRed, FontSize = 10.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8), Visibility = Visibility.Collapsed };
            stack.Children.Add(errText);

            var btnRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var saveLayoutBtn = new Button
            {
                Content = Strings.T("adv_save_layout_btn"),
                Padding = new Thickness(11, 7, 11, 7),
                Margin = new Thickness(0, 0, 8, 0),
                Background = BgCard,
                Foreground = TextPrimary,
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand
            };
            ApplyRoundedButtonTemplate(saveLayoutBtn, 6);
            var previewApplyBtn = new Button
            {
                Content = Strings.T("adv_preview_apply_btn"),
                Padding = new Thickness(12, 7, 12, 7),
                Margin = new Thickness(0, 0, 8, 0),
                Background = AccentBlue,
                Foreground = TextPrimary,
                BorderThickness = new Thickness(0),
                FontWeight = FontWeights.SemiBold,
                Cursor = Cursors.Hand
            };
            ApplyRoundedButtonTemplate(previewApplyBtn, 6);
            var closeBtn = new Button
            {
                Content = Strings.T("adv_close_btn"),
                Padding = new Thickness(11, 7, 11, 7),
                Background = BgCard,
                Foreground = TextMuted,
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand
            };
            ApplyRoundedButtonTemplate(closeBtn, 6);

            Func<string> getSelectedSide = () =>
            {
                var item = sideCombo.SelectedItem as ComboBoxItem;
                return (item != null && item.Tag != null) ? item.Tag.ToString() : "Right";
            };

            saveLayoutBtn.Click += (s, e) =>
            {
                string side = getSelectedSide();
                _settings.ExtendSide = side;
                string saveErr;
                if (!_settings.Save(out saveErr))
                {
                    errText.Text = saveErr;
                    errText.Visibility = Visibility.Visible;
                    return;
                }
                AppendLog(Strings.F("adv_layout_saved", side));
                dlg.Close();
            };

            previewApplyBtn.Click += async (s, e) =>
            {
                int bitrate = 0;
                if (bitrateCustomRb.IsChecked == true)
                {
                    if (!int.TryParse(bitrateBox.Text.Trim(), out bitrate) ||
                        bitrate < ApolloConfigPlanner.MinBitrateKbps ||
                        bitrate > ApolloConfigPlanner.MaxBitrateKbps)
                    {
                        errText.Text = Strings.T("adv_invalid_bitrate");
                        errText.Visibility = Visibility.Visible;
                        return;
                    }
                }
                var encItem = encCombo.SelectedItem as ComboBoxItem;
                var desired = new ApolloManagedOptions
                {
                    Encoder = (encItem != null && encItem.Tag != null) ? encItem.Tag.ToString() : "auto",
                    MaxBitrateKbps = bitrate,
                    LanEncryptionEnabled = (encWifiRb.IsChecked == true)
                };
                string valErr;
                if (!ApolloConfigPlanner.ValidateOptions(desired, out valErr))
                {
                    errText.Text = valErr;
                    errText.Visibility = Visibility.Visible;
                    return;
                }
                _settings.ExtendSide = getSelectedSide();
                _settings.Save();
                if (!ShowRepairPreviewDialog(desired)) return;
                dlg.Close();
                await RunInstallOrRevertAsync(false, desired, true);
            };

            closeBtn.Click += (s, e) => dlg.Close();
            btnRow.Children.Add(saveLayoutBtn);
            btnRow.Children.Add(previewApplyBtn);
            btnRow.Children.Add(closeBtn);
            stack.Children.Add(btnRow);

            scroller.Content = stack;
            dlg.Content = scroller;
            dlg.ShowDialog();
        }

        private void ShowTroubleshootingHelpDialog()
        {
            var topic = TroubleshootingGuide.Resolve(_lastSnapshot, _settings.AutoAdbEnabled);
            Rect wa = SystemParameters.WorkArea;
            var dlg = new Window
            {
                Title = Strings.T("help_modal_title") + " — " + topic.Title,
                Owner = IsVisible ? this : null,
                WindowStartupLocation = IsVisible ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
                Width = wa.Width > 0 ? Math.Min(480, Math.Max(360, wa.Width - 40)) : 480,
                Height = wa.Height > 0 ? Math.Min(400, Math.Max(280, wa.Height - 60)) : 400,
                Background = BgCanvas,
                Foreground = TextPrimary,
                ResizeMode = ResizeMode.CanResize,
                FontFamily = new FontFamily("Segoe UI")
            };

            var root = new DockPanel { Margin = new Thickness(18) };
            var closeBtn = new Button
            {
                Content = Strings.T("help_close_btn"),
                Padding = new Thickness(14, 7, 14, 7),
                HorizontalAlignment = HorizontalAlignment.Right,
                Background = AccentBlue,
                Foreground = TextPrimary,
                BorderThickness = new Thickness(0),
                FontWeight = FontWeights.SemiBold,
                Cursor = Cursors.Hand,
                Margin = new Thickness(0, 12, 0, 0)
            };
            ApplyRoundedButtonTemplate(closeBtn, 6);
            closeBtn.Click += (s, e) => dlg.Close();
            DockPanel.SetDock(closeBtn, Dock.Bottom);
            root.Children.Add(closeBtn);

            var body = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            var stack = new StackPanel();
            stack.Children.Add(new TextBlock { Text = topic.Title, Foreground = TextPrimary, FontSize = 14, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) });
            stack.Children.Add(new TextBlock { Text = Strings.T("help_likely_lbl"), Foreground = AccentAmber, FontSize = 10.5, FontWeight = FontWeights.SemiBold });
            stack.Children.Add(new TextBlock { Text = topic.LikelyIssue, Foreground = TextPrimary, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 10) });
            stack.Children.Add(new TextBlock { Text = Strings.T("help_action_lbl"), Foreground = AccentGreen, FontSize = 10.5, FontWeight = FontWeights.SemiBold });
            stack.Children.Add(new TextBlock { Text = topic.RecommendedAction, Foreground = TextPrimary, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 10) });
            stack.Children.Add(new TextBlock { Text = Strings.T("help_steps_lbl"), Foreground = BrushOf("#93C5FD"), FontSize = 10.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) });
            for (int i = 0; i < topic.Steps.Length; i++)
            {
                stack.Children.Add(new TextBlock
                {
                    Text = string.Format("{0}. {1}", i + 1, topic.Steps[i]),
                    Foreground = BrushOf("#E5E7EB"),
                    FontSize = 11,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(4, 0, 0, 5)
                });
            }
            body.Content = stack;
            root.Children.Add(body);
            dlg.Content = root;
            dlg.ShowDialog();
        }

        private void CopyCurrentUsbIp()
        {
            if (_lastSnapshot == null || _lastSnapshot.UsbNetwork == null || string.IsNullOrEmpty(_lastSnapshot.UsbNetwork.IpAddress))
            {
                AppendLog(Strings.T("val_enable_tether"));
                return;
            }
            if (_lastSnapshot.UsbNetwork.IsLinkStalled)
            {
                AppendLog("[WARN] " + Strings.T("alert_link_stalled"));
                return;
            }
            string ip = _lastSnapshot.UsbNetwork.IpAddress;
            bool copied = false;
            try
            {
                Clipboard.SetText(ip);
                copied = true;
            }
            catch (Exception ex)
            {
                AppendLog("[WARN] Clipboard error: " + ex.Message);
            }
            AppendLog(copied ? Strings.F("log_safe_copied_fmt", ip) : ("USB IP: " + ip));
        }

        private async Task OnExtendDisplayClickedAsync()
        {
            if (_isExtending) return;
            _isExtending = true;
            _wizExtendBtn.IsEnabled = false;
            try
            {
                DisplayLayoutSnapshot prevSnap = null;
                DisplayPlacementSide preferredSide = DisplayMonitor.ParsePlacementSide(_settings.ExtendSide);
                var res = await Task.Run(() => DisplayMonitor.TryExtendApolloDisplay(preferredSide, out prevSnap));
                if (_exitAfterExtend)
                {
                    if (prevSnap != null)
                    {
                        var rev = DisplayMonitor.RestoreDisplaySnapshot(prevSnap);
                        if (!rev.Success)
                        {
                            _exitAfterExtend = false;
                            _pendingDisplaySnapshot = prevSnap;
                            _keepRevertText.Text = (Strings.CurrentLang == "tr"
                                ? "Geri yükleme başarısız — tekrar deneyin: "
                                : "Restore failed — retry: ") + rev.Message;
                            _keepRevertBanner.Visibility = Visibility.Visible;
                            AppendLog("[WARN] " + rev.Message);
                            return;
                        }
                    }
                    _isExtending = false;
                    ExitApplication();
                    return;
                }
                AppendLog((res.Success ? "[OK] " : "[WARN] ") + res.Message);
                if (prevSnap != null)
                {
                    _pendingDisplaySnapshot = prevSnap;
                    if (res.Success)
                    {
                        _extendDeadlineUtc = DateTime.UtcNow.AddSeconds(15);
                        _extendCountdownSec = 15;
                        _keepRevertText.Text = Strings.F("wiz_keep_fmt", _extendCountdownSec);
                        _extendConfirmTimer.Start();
                    }
                    else
                    {
                        _keepRevertText.Text = (Strings.CurrentLang == "tr"
                            ? "Geri yükleme başarısız — tekrar deneyin: "
                            : "Restore failed — retry: ") + res.Message;
                    }
                    _keepRevertBanner.Visibility = Visibility.Visible;
                }
            }
            catch (Exception ex)
            {
                AppendLog("[ERR] Extend failed: " + ex.Message);
            }
            finally
            {
                _isExtending = false;
                _wizExtendBtn.IsEnabled = true;
            }
            if (_exitAfterExtend)
            {
                ExitApplication();
                return;
            }
            await RefreshStatusAsync();
        }

        private void OnExtendConfirmTick()
        {
            if (_pendingDisplaySnapshot == null)
            {
                _extendConfirmTimer.Stop();
                _keepRevertBanner.Visibility = Visibility.Collapsed;
                return;
            }
            int remaining = (int)Math.Ceiling((_extendDeadlineUtc - DateTime.UtcNow).TotalSeconds);
            if (remaining <= 0)
            {
                RevertExtendedDisplay();
            }
            else
            {
                _extendCountdownSec = remaining;
                _keepRevertText.Text = Strings.F("wiz_keep_fmt", _extendCountdownSec);
            }
        }

        private void ConfirmKeepExtendedDisplay()
        {
            if (_pendingDisplaySnapshot == null) return;
            if (DateTime.UtcNow >= _extendDeadlineUtc)
            {
                RevertExtendedDisplay();
                return;
            }
            _extendConfirmTimer.Stop();
            _pendingDisplaySnapshot = null;
            _extendDeadlineUtc = DateTime.MinValue;
            _keepRevertBanner.Visibility = Visibility.Collapsed;
            AppendLog(Strings.T("wiz_kept_log"));
        }

        private void RevertExtendedDisplay()
        {
            _extendConfirmTimer.Stop();
            var snap = _pendingDisplaySnapshot;
            if (snap == null)
            {
                _keepRevertBanner.Visibility = Visibility.Collapsed;
                return;
            }
            var res = DisplayMonitor.RestoreDisplaySnapshot(snap);
            if (res.Success)
            {
                _pendingDisplaySnapshot = null;
                _extendDeadlineUtc = DateTime.MinValue;
                _keepRevertBanner.Visibility = Visibility.Collapsed;
                AppendLog(Strings.T("wiz_reverted_log"));
            }
            else
            {
                _keepRevertText.Text = (Strings.CurrentLang == "tr"
                    ? "Geri yükleme başarısız — tekrar deneyin: "
                    : "Restore failed — retry: ") + res.Message;
                _keepRevertBanner.Visibility = Visibility.Visible;
                AppendLog("[WARN] " + res.Message);
            }
        }

        private async Task<bool> OnHeroToggleClickedAsync(bool fromWatchdog = false)
        {
            if (_isBusy) return false;
            _isBusy = true;
            _heroBtn.IsEnabled = false;
            _devicePickerCombo.IsEnabled = false;
            _adbModeCheck.IsEnabled = false;
            bool actionVerified = false;

            try
            {
                bool allowAdb = _settings.AutoAdbEnabled;
                string selectedSerial = _settings.SelectedDeviceSerial;
                var snap = await Task.Run(() => CaptureSnapshot(allowAdb, selectedSerial));
                _lastSnapshot = snap;

                if (snap.IsAndroidSessionActive || snap.IsStaleVirtualDisplay)
                {
                    if (fromWatchdog) return false;
                    if (!_settings.AutoAdbEnabled)
                    {
                        AppendLog(Strings.T("log_safe_stop"));
                        return false;
                    }
                    if (!snap.Android.Connected || string.IsNullOrEmpty(snap.Android.Serial))
                    {
                        AppendLog("[WARN] " + (snap.Android.LastAdbError ?? Strings.T("val_adb_wait")));
                        return false;
                    }

                    _heroBtnTitle.Text = Strings.T("hero_stopping");
                    _heroBtnSub.Text = Strings.T("hero_stopping_sub");
                    string targetSerial = snap.Android.Serial;
                    _watchdogPaused = true;
                    var res = await Task.Run(() => _adb.InstantDisconnect(targetSerial));
                    AppendLog(res.Message);

                    bool cleared = false;
                    for (int i = 0; i < 10; i++)
                    {
                        await Task.Delay(500);
                        var check = await Task.Run(() => CaptureSnapshot(false));
                        if (check.CcdQuerySucceeded && !check.HasApolloVirtualDisplay && !check.IsSessionVerified)
                        {
                            cleared = true;
                            break;
                        }
                    }
                    actionVerified = cleared;
                    AppendLog(cleared ? Strings.T("log_closed_ok") : Strings.T("log_closed_warn"));
                }
                else
                {
                    // Manual click resets watchdog backoff cleanly
                    if (!fromWatchdog)
                    {
                        _watchdogPaused = false;
                        _watchdogFailCount = 0;
                        _watchdogNextRetryUtc = DateTime.MinValue;
                    }

                    if (!snap.Apollo.Running)
                    {
                        AppendLog(Strings.T("alert_apollo_off"));
                        return false;
                    }

                    // Safe Mode (Zero ADB)
                    if (!_settings.AutoAdbEnabled)
                    {
                        if (snap.UsbNetwork.Found && snap.UsbNetwork.IsLinkStalled)
                        {
                            AppendLog("[WARN] " + Strings.T("alert_link_stalled"));
                        }
                        else if (snap.UsbNetwork.Found && !snap.UsbNetwork.IsApipa && !string.IsNullOrEmpty(snap.UsbNetwork.IpAddress))
                        {
                            bool copied = false;
                            try
                            {
                                Clipboard.SetText(snap.UsbNetwork.IpAddress);
                                copied = true;
                            }
                            catch (Exception ex)
                            {
                                AppendLog("[WARN] Clipboard error: " + ex.Message);
                            }
                            AppendLog(copied
                                ? Strings.F("log_safe_copied_fmt", snap.UsbNetwork.IpAddress)
                                : ("USB IP: " + snap.UsbNetwork.IpAddress));
                        }
                        else
                        {
                            AppendLog(Strings.T("val_enable_tether"));
                        }
                        return false;
                    }

                    if (snap.Android.SelectionRequired)
                    {
                        AppendLog("[WARN] " + Strings.T("alert_multi_adb"));
                        return false;
                    }

                    // Full Auto Mode (ADB opted in)
                    _heroBtnTitle.Text = Strings.T("hero_connecting");
                    _heroBtnSub.Text = Strings.T("hero_connecting_sub");

                    string targetSerial = snap.Android.Serial;
                    if ((!snap.UsbNetwork.Found || snap.UsbNetwork.IsApipa) && snap.Android.Connected && !string.IsNullOrEmpty(targetSerial))
                    {
                        var healRes = await Task.Run(() => _adb.HealUsbTethering(targetSerial));
                        AppendLog(healRes.Message);
                        snap = await Task.Run(() => CaptureSnapshot(true, targetSerial));
                    }

                    if (!snap.UsbNetwork.Found || snap.UsbNetwork.IsApipa || string.IsNullOrEmpty(snap.UsbNetwork.IpAddress))
                    {
                        AppendLog(Strings.T("val_enable_tether"));
                        return false;
                    }

                    if (snap.UsbNetwork.IsLinkStalled)
                    {
                        AppendLog("[WARN] " + Strings.T("alert_link_stalled"));
                        return false;
                    }

                    if (snap.IsSubnetMismatch)
                    {
                        AppendLog(Strings.F("alert_subnet_fmt", snap.Android.PhoneUsbIp, snap.UsbNetwork.IpAddress));
                        return false;
                    }

                    if (!snap.Android.Connected || string.IsNullOrEmpty(snap.Android.Serial))
                    {
                        bool copied = false;
                        try
                        {
                            Clipboard.SetText(snap.UsbNetwork.IpAddress);
                            copied = true;
                        }
                        catch (Exception ex)
                        {
                            AppendLog("[WARN] Clipboard error: " + ex.Message);
                        }
                        AppendLog(copied
                            ? Strings.F("log_safe_copied_fmt", snap.UsbNetwork.IpAddress)
                            : ("USB IP: " + snap.UsbNetwork.IpAddress));
                        return false;
                    }

                    // Auto-pin single connected serial once confirmed
                    if (string.IsNullOrWhiteSpace(_settings.SelectedDeviceSerial))
                    {
                        _settings.SelectedDeviceSerial = snap.Android.Serial;
                        _settings.Save();
                    }

                    string ip = snap.UsbNetwork.IpAddress;
                    string hostName = snap.Apollo.HostName;
                    string profileName = snap.Apollo.VirtualProfileName;
                    string syncTarget = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(
                        string.Join("\0", snap.Android.Serial, ip, hostName, profileName)));
                    bool skipIpEntry = string.Equals(syncTarget, _settings.LastSyncedTarget, StringComparison.Ordinal);

                    var res = await Task.Run(() => _adb.ConnectStream(
                        snap.Android.Serial,
                        ip,
                        hostName,
                        profileName,
                        skipIpEntry,
                        msg => Dispatcher.BeginInvoke(new Action(() => AppendLog(msg)))));
                    AppendLog(res.Message);
                    if (res.NeedsManualSelection) _watchdogPaused = true;

                    if (!string.IsNullOrEmpty(res.PairingPin))
                    {
                        _activePairingPin = res.PairingPin;
                        _pairingPinExpiresUtc = DateTime.UtcNow.AddSeconds(90);
                        ApolloController.OpenApolloWebUi(true);
                        return false;
                    }

                    if (res.Success)
                    {
                        // Save the connection target only after verifying the active session.
                        bool sessionVerified = false;
                        for (int i = 0; i < 12; i++)
                        {
                            await Task.Delay(500);
                            var verifySnap = await Task.Run(() => CaptureSnapshot(true, snap.Android.Serial));
                            if (verifySnap.IsAndroidSessionActive &&
                                string.Equals(verifySnap.Android.Serial, snap.Android.Serial, StringComparison.Ordinal))
                            {
                                sessionVerified = true;
                                break;
                            }
                        }

                        if (sessionVerified)
                        {
                            _activePairingPin = null;
                            actionVerified = true;
                            if (_settings.LastSyncedTarget != syncTarget)
                            {
                                _settings.LastSyncedIp = ip;
                                _settings.LastSyncedTarget = syncTarget;
                                _settings.Save();
                            }
                            AppendLog("[OK] Verified active Apollo virtual display session (" + ip + ").");
                        }
                        else
                        {
                            AppendLog(Strings.T("log_session_unverified"));
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                AppendLog("[ERR] " + ex.Message);
            }
            finally
            {
                _devicePickerCombo.IsEnabled = true;
                _adbModeCheck.IsEnabled = true;
                _isBusy = false;
            }
            await RefreshStatusAsync();
            return actionVerified;
        }

        private async Task OnAmoledBrightnessClickedAsync()
        {
            if (_isBusy) return;
            if (!_settings.AutoAdbEnabled)
            {
                AppendLog(Strings.T("log_need_adb"));
                return;
            }
            string selectedSerial = _settings.SelectedDeviceSerial;
            var snap = await Task.Run(() => CaptureSnapshot(true, selectedSerial));
            if (_isBusy || !_settings.AutoAdbEnabled ||
                !string.Equals(selectedSerial, _settings.SelectedDeviceSerial, StringComparison.Ordinal)) return;
            _lastSnapshot = snap;
            if (snap.Android == null || !snap.Android.Connected || string.IsNullOrEmpty(snap.Android.Serial))
            {
                AppendLog("[WARN] " + ((snap.Android != null && !string.IsNullOrEmpty(snap.Android.LastAdbError))
                    ? snap.Android.LastAdbError
                    : Strings.T("val_adb_wait")));
                await RefreshStatusAsync();
                return;
            }
            string serial = snap.Android.Serial;
            var res = await Task.Run(() => _adb.SetAmoledSafeBrightness(serial, 38));
            AppendLog(res.Message);
            await RefreshStatusAsync();
        }

        private void ShowAlert(string text, string buttonText, Action onClick)
        {
            _alertText.Text = text;
            _alertActionBtn.Content = buttonText;
            _currentAlertAction = onClick;
            _alertBanner.Visibility = Visibility.Visible;
        }

        private void HideAlert()
        {
            _alertBanner.Visibility = Visibility.Collapsed;
            _currentAlertAction = null;
        }

        private void AppendLog(string message)
        {
            string line = string.Format("[{0:HH:mm:ss}] {1}", DateTime.Now, message);
            if (!string.IsNullOrEmpty(_logBox.Text))
                _logBox.AppendText(Environment.NewLine + line);
            else
                _logBox.AppendText(line);
            _logBox.ScrollToEnd();
        }

        private static Border CreateTelemetryCard(out TextBlock labelText, out TextBlock mainText, out TextBlock subText)
        {
            var card = new Border
            {
                Background = BgCard,
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(11, 9, 11, 9)
            };
            var stack = new StackPanel();
            labelText = new TextBlock
            {
                Foreground = TextMuted,
                FontSize = 9,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 3)
            };
            mainText = new TextBlock
            {
                Text = "—",
                Foreground = TextPrimary,
                FontSize = 13,
                FontWeight = FontWeights.Bold,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            subText = new TextBlock
            {
                Text = "",
                Foreground = TextMuted,
                FontSize = 9.5,
                Margin = new Thickness(0, 2, 0, 0),
                TextWrapping = TextWrapping.Wrap
            };
            stack.Children.Add(labelText);
            stack.Children.Add(mainText);
            stack.Children.Add(subText);
            card.Child = stack;
            return card;
        }

        private static Button CreateToolButton(string text)
        {
            var btn = new Button
            {
                Content = text,
                Height = 34,
                Background = BrushOf("#1C2333"),
                Foreground = TextPrimary,
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(1),
                FontSize = 10.5,
                FontWeight = FontWeights.Medium,
                Cursor = Cursors.Hand
            };
            ApplyRoundedButtonTemplate(btn, 8);
            return btn;
        }

        private static Button CreateSmallButton(string text, Brush bg, Brush fg)
        {
            var btn = new Button
            {
                Content = text,
                Padding = new Thickness(10, 4, 10, 4),
                Background = bg,
                Foreground = fg,
                BorderThickness = new Thickness(0),
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center
            };
            ApplyRoundedButtonTemplate(btn, 6);
            return btn;
        }

        private static Button CreateHeaderButton(string glyph, string tooltip)
        {
            var btn = new Button
            {
                Content = glyph,
                ToolTip = tooltip,
                Width = 28,
                Height = 25,
                Margin = new Thickness(4, 0, 0, 0),
                Background = BrushOf("#1C2333"),
                Foreground = TextMuted,
                BorderThickness = new Thickness(0),
                FontSize = 11,
                Cursor = Cursors.Hand
            };
            ApplyRoundedButtonTemplate(btn, 6);
            return btn;
        }

        private static void ApplyRoundedButtonTemplate(Button btn, double radius)
        {
            var template = new ControlTemplate(typeof(Button));
            var borderFactory = new FrameworkElementFactory(typeof(Border));
            borderFactory.Name = "btnBorder";
            borderFactory.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
            borderFactory.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            borderFactory.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding("BorderBrush") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            borderFactory.SetBinding(Border.BorderThicknessProperty, new System.Windows.Data.Binding("BorderThickness") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            borderFactory.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding("Padding") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });

            var cpFactory = new FrameworkElementFactory(typeof(ContentPresenter));
            cpFactory.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cpFactory.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            borderFactory.AppendChild(cpFactory);
            template.VisualTree = borderFactory;

            var hoverTrigger = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hoverTrigger.Setters.Add(new Setter(UIElement.OpacityProperty, 0.88));
            template.Triggers.Add(hoverTrigger);

            var disabledTrigger = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disabledTrigger.Setters.Add(new Setter(UIElement.OpacityProperty, 0.45));
            template.Triggers.Add(disabledTrigger);

            btn.Template = template;
        }

        private static void ApplyDarkScrollBarVisual(ScrollViewer scroller)
        {
            try
            {
                if (scroller == null) return;
                scroller.ApplyTemplate();
                var sb = scroller.Template.FindName("PART_VerticalScrollBar", scroller) as System.Windows.Controls.Primitives.ScrollBar;
                if (sb == null) return;
                sb.Width = 6;
                sb.MinWidth = 6;
                sb.Background = Brushes.Transparent;
                sb.BorderThickness = new Thickness(0);
                sb.ApplyTemplate();
                var track = sb.Template.FindName("PART_Track", sb) as System.Windows.Controls.Primitives.Track;
                if (track != null && track.Thumb != null)
                {
                    var thumbTemplate = new ControlTemplate(typeof(System.Windows.Controls.Primitives.Thumb));
                    var border = new FrameworkElementFactory(typeof(Border));
                    border.SetValue(Border.BackgroundProperty, BrushOf("#334155"));
                    border.SetValue(Border.CornerRadiusProperty, new CornerRadius(3));
                    border.SetValue(Border.MarginProperty, new Thickness(1, 2, 1, 2));
                    thumbTemplate.VisualTree = border;
                    track.Thumb.Template = thumbTemplate;
                }
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(sb); i++)
                {
                    var child = VisualTreeHelper.GetChild(sb, i) as FrameworkElement;
                    if (child == null) continue;
                    var repeatGrid = child as Grid;
                    if (repeatGrid != null)
                    {
                        for (int j = 0; j < repeatGrid.Children.Count; j++)
                        {
                            var btn = repeatGrid.Children[j] as System.Windows.Controls.Primitives.RepeatButton;
                            if (btn != null)
                            {
                                btn.Height = 0;
                                btn.Visibility = Visibility.Collapsed;
                            }
                        }
                    }
                }
            }
            catch { }
        }

        private static SolidColorBrush BrushOf(string hex)
        {
            var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(hex);
            brush.Freeze();
            return brush;
        }
    }
}
