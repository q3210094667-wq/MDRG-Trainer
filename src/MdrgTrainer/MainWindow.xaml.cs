using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace MdrgTrainer
{
    public partial class MainWindow : Window
    {
        private readonly GameSession _session = new GameSession();
        // UI 定时器只负责重绘（读缓存快照，不做任何网络 IO）；真正的轮询在后台线程
        private readonly DispatcherTimer _uiTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        private System.Threading.Thread _worker;
        private volatile bool _stopWorker;
        private volatile bool _hidden;
        private int _workerBusy;
        private readonly List<NavButton> _navs = new List<NavButton>();
        private readonly Dictionary<string, PageBase> _pages = new Dictionary<string, PageBase>();
        private readonly Dictionary<string, Border> _modeChips = new Dictionary<string, Border>();
        private PageBase _current;
        private TrainerConfig _cfg;
        private string _mode = "advanced";
        private string _selectedKey = "";
        private DateTime _lastAutoAttach = DateTime.MinValue;

        public MainWindow()
        {
            InitializeComponent();
            _cfg = TrainerConfig.Load(out _);
            _mode = _cfg.Mode ?? "advanced";
            _session.Stats = _cfg.Stats ?? Defaults.Stats();

            BuildModeChips();
            BuildNav();
            BuildPages();
            ApplyMode();
            _rootSink = r =>
            {
                try
                {
                    _cfg.GameRoot = r;
                    _cfg.Save();
                }
                catch { }
            };
            SettingsPage.RootChanged += _rootSink;

            Loaded += OnLoaded;
            SourceInitialized += OnSourceInit;
            Closing += OnClosing;
            _uiTimer.Tick += (s, e) => UiTick();
            _uiTimer.Start();
            // 最小化时 IsVisible 仍是 true，只靠它判断"隐藏"会让"隐藏时继续刷新"开关失效
            IsVisibleChanged += (s, e) => _hidden = !IsVisible;
            StateChanged += (s, e) => _hidden = !IsVisible || WindowState == WindowState.Minimized;
            AppLog.Add("启动", "修改器已启动，配置模式：" + _mode);

            if (!string.IsNullOrEmpty(_cfg.GameRoot) && System.IO.Directory.Exists(_cfg.GameRoot))
                _session.GameRoot = _cfg.GameRoot;
        }

        // ---------------- 界面模式 ----------------
        private void BuildModeChips()
        {
            AddModeChip("simple", "简洁");
            AddModeChip("advanced", "进阶");
            AddModeChip("expert", "专家");
        }

        private void AddModeChip(string key, string label)
        {
            var border = new Border
            {
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(10, 4, 10, 4),
                Margin = new Thickness(0, 0, 6, 0),
                Cursor = System.Windows.Input.Cursors.Hand,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(1),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x2E, 0x1B, 0x48)),
                Child = Ui.Text(label, 11.5, "B.Muted")
            };
            border.MouseLeftButtonUp += (s, e) =>
            {
                _mode = key;
                _cfg.Mode = key;
                _cfg.Save();
                ApplyMode();
                ShowToast("界面模式：" + label, true);
            };
            ModeHost.Children.Add(border);
            _modeChips[key] = border;
        }

        private void ApplyMode()
        {
            int rank = _mode == "simple" ? 0 : _mode == "expert" ? 2 : 1;
            foreach (var kv in _modeChips)
            {
                bool on = kv.Key == _mode;
                kv.Value.Background = on ? new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0x2D, 0x78)) : Brushes.Transparent;
                kv.Value.BorderBrush = on ? Ui.Br("B.Pink") : new SolidColorBrush(Color.FromRgb(0x2E, 0x1B, 0x48));
                if (kv.Value.Child is TextBlock t) t.Foreground = on ? Ui.Br("B.Pink") : Ui.Br("B.Muted");
            }
            foreach (var n in _navs) n.Host.Visibility = rank >= n.MinRank ? Visibility.Visible : Visibility.Collapsed;
            // 当前页被隐藏时回到总览
            var curNav = _navs.Find(x => x.Key == _selectedKey);
            if (curNav != null && rank < curNav.MinRank) Select("dashboard");
        }

        // ---------------- 导航 ----------------
        private sealed class NavButton
        {
            public string Key;
            public int MinRank;
            public Border Host;
            public Border Indicator;
            public TextBlock Icon;
            public TextBlock Label;
        }

        private void BuildNav()
        {
            AddNav("dashboard", "◈", "总览", 0);
            AddNav("stats", "▤", "属性", 0);
            AddNav("story", "⚑", "剧情", 1);
            AddNav("ach", "★", "成就", 0);
            AddNav("items", "▣", "背包", 1);
            AddNav("gallery", "❖", "画廊", 1);
            AddNav("fields", "⌘", "变量百科", 2);
            AddNav("logs", "≡", "运行日志", 2);
            AddNav("settings", "⚙", "设置", 0);
        }

        private void AddNav(string key, string icon, string label, int minRank)
        {
            var indicator = new Border
            {
                Width = 3,
                CornerRadius = new CornerRadius(2),
                Background = Ui.Br("B.Pink"),
                Margin = new Thickness(0, 6, 0, 6),
                Opacity = 0
            };
            var ic = Ui.Text(icon, 13, "B.Muted", false, "F.Ui");
            ic.Width = 20;
            ic.TextAlignment = TextAlignment.Center;
            var lb = Ui.Text(label, 12.5, "B.Muted", false, "F.Ui");
            lb.Margin = new Thickness(9, 0, 0, 0);

            var content = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            content.Children.Add(ic);
            content.Children.Add(lb);

            var host = new Border
            {
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 0, 0, 3),
                Background = Brushes.Transparent,
                Cursor = System.Windows.Input.Cursors.Hand,
                Child = new Grid { Children = { indicator, content } }
            };

            host.MouseEnter += (s, e) => { if (!_pages.ContainsKey(key) || _current != _pages[key]) host.Background = new SolidColorBrush(Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF)); };
            host.MouseLeave += (s, e) => { if (!_pages.ContainsKey(key) || _current != _pages[key]) host.Background = Brushes.Transparent; };
            host.MouseLeftButtonUp += (s, e) => Select(key);

            NavHost.Children.Add(host);
            _navs.Add(new NavButton { Key = key, MinRank = minRank, Host = host, Indicator = indicator, Icon = ic, Label = lb });
        }

        private void BuildPages()
        {
            var dash = new DashboardPage(_session);
            var stats = new StatsPage(_session);
            var story = new StoryPage(_session);
            var ach = new AchievementsPage(_session);
            var items = new ItemsPage(_session);
            var gallery = new GalleryPage(_session);
            var fields = new FieldsPage(_session);
            var logs = new LogsPage(_session);
            var settings = new SettingsPage(_session);

            dash.ToastHost = new ToastHost(ShowToast);
            dash.Cfg = _cfg;
            settings.Cfg = _cfg;
            foreach (var p in new PageBase[] { dash, stats, story, ach, items, gallery, fields, logs, settings })
                p.ToastRelay = ShowToast;

            _pages["dashboard"] = dash;
            _pages["stats"] = stats;
            _pages["story"] = story;
            _pages["ach"] = ach;
            _pages["items"] = items;
            _pages["gallery"] = gallery;
            _pages["fields"] = fields;
            _pages["logs"] = logs;
            _pages["settings"] = settings;
        }

        private void Select(string key)
        {
            if (!_pages.TryGetValue(key, out var page)) return;
            foreach (var n in _navs)
            {
                bool on = n.Key == key;
                n.Indicator.Opacity = on ? 1 : 0;
                n.Host.Background = on ? new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0x2D, 0x78)) : Brushes.Transparent;
                n.Icon.Foreground = on ? Ui.Br("B.Pink") : Ui.Br("B.Muted");
                n.Label.Foreground = on ? Ui.Br("B.Text") : Ui.Br("B.Muted");
                n.Label.FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal;
            }
            _current = page;
            _selectedKey = key;
            ContentHost.Content = page;
            Ui.FadeIn(page, 0, 220, 8);
            page.OnShow();
        }

        // ---------------- 生命周期 ----------------
        private async void OnLoaded(object sender, RoutedEventArgs e)
        {
            try
            {
                Select("dashboard");
                if (string.IsNullOrEmpty(_session.GameRoot)) _session.GameRoot = GameSession.GuessGameRoot();
                if (!string.IsNullOrEmpty(_session.GameRoot))
                {
                    _cfg.GameRoot = _session.GameRoot;
                    _cfg.Save();
                }
                await System.Threading.Tasks.Task.Run(() => _session.Attach());
                UpdateConn();
                StartWorker();
                RegisterHotkeys();
                string syncMsg;
                if (_session.TrySyncPlugin(out syncMsg) && !string.IsNullOrEmpty(syncMsg)) ShowToast(syncMsg, true);
                bool installed = _session.BridgeInstalled();
                if (!installed)
                    ShowToast("未检测到桥接组件，请到「设置」页安装后启动游戏", false);
                else if (!_session.Connected)
                    ShowToast("等待游戏启动：先启动游戏，再回到本窗口", false);
            }
            catch (Exception ex)
            {
                // async void 里漏出的异常会直接终止进程，启动流程必须整段兜住
                AppLog.Add("启动", "启动流程异常：" + ex.Message, false);
                ShowToast("启动时出错：" + ex.Message, false);
                try { StartWorker(); } catch { }
            }
        }

        private void OnClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            _uiTimer.Stop();
            _stopWorker = true;
            UnregisterHotkeys();
            // 静态事件不解绑会一直攥着 MainWindow，关窗后内存不释放
            if (_rootSink != null) { SettingsPage.RootChanged -= _rootSink; _rootSink = null; }
            // 不能直接 Dispose：Bridge.Dispose 要抢请求锁，后台线程若正卡在 snapshot/find 里，
            // 关窗会被拖到该请求超时（最长 6~12 秒）才响应，用户以为关不掉。
            // 先等后台线程自己退出，等不到就跳过套接字关闭，让进程结束时由系统回收。
            var w = _worker;
            if (w != null && w.IsAlive)
            {
                bool exited = false;
                try { exited = w.Join(1500); } catch { }
                if (!exited)
                {
                    AppLog.Add("退出", "后台轮询未在 1.5 秒内退出，跳过套接字关闭（随进程回收）", true);
                    _cfg.Mode = _mode;
                    _cfg.Save();
                    return;
                }
            }
            try { _session.Bridge.Dispose(); } catch { }
            _cfg.Mode = _mode;
            _cfg.Save();
        }

        private bool _attaching;
        private Action<string> _rootSink;

        // ---------------- 实时刷新：后台轮询 + 前台重绘 ----------------
        private void StartWorker()
        {
            if (_worker != null) return;
            _stopWorker = false;
            _worker = new System.Threading.Thread(WorkerLoop) { IsBackground = true, Name = "mdrg-poll" };
            _worker.Start();
        }

        private void WorkerLoop()
        {
            while (!_stopWorker)
            {
                int sleep = _cfg.PollMs >= 200 && _cfg.PollMs <= 5000 ? _cfg.PollMs : 750;
                try
                {
                    if (System.Threading.Interlocked.Exchange(ref _workerBusy, 1) == 1)
                    {
                        System.Threading.Thread.Sleep(100);
                        continue;
                    }
                    try
                    {
                        // 实时同步关掉时完全停止网络访问，仅保留自动接管（避免看起来像卡死）
                        if (!_cfg.LiveSync)
                        {
                            sleep = 250;
                        }
                        else if (!_session.Connected)
                        {
                            if (_cfg.AutoAttach && !_attaching && (DateTime.Now - _lastAutoAttach).TotalSeconds > 3)
                            {
                                _lastAutoAttach = DateTime.Now;
                                _attaching = true;
                                try { _session.Attach(); }
                                finally { _attaching = false; }
                            }
                            sleep = 500;
                        }
                        else
                        {
                            if (_hidden && !_cfg.PollWhileHidden)
                            {
                                sleep = 500;
                            }
                            else
                            {
                                _session.Poll();
                                ApplyLocks();
                            }
                        }
                    }
                    finally { System.Threading.Interlocked.Exchange(ref _workerBusy, 0); }
                }
                catch (Exception ex)
                {
                    // 以前这里是整段 catch{}，出问题完全没痕迹
                    AppLog.Add("轮询", "后台轮询异常：" + ex.Message, false);
                }
                System.Threading.Thread.Sleep(sleep);
            }
        }

        /// <summary>把被锁定的数值维持在满值。只在不满足阈值时写，避免每 750ms 都发请求。</summary>
        private void ApplyLocks()
        {
            if (!_session.InGame || _session.GvPtr == 0) return;
            var locks = _cfg.LockedSnapshot();     // 取快照，避免和界面线程增删锁定项撞车
            if (locks.Length == 0) return;
            foreach (var f in locks)
            {
                // 只允许锁这五个 0~1 的状态值。配置被手工改坏（例如写进 money）时，
                // 按 1.0 补满会把金钱改成 1，属于不可接受的破坏性写入，这里硬性拦截。
                if (Array.IndexOf(LockableFields, f) < 0) continue;
                double v = _session.Num(f, double.NaN);
                if (double.IsNaN(v)) continue;
                if (v >= 0.999) continue;
                string now;
                _session.Write("GameVariables", _session.GvPtr, f, "1", out now);
            }
        }

        private static readonly string[] LockableFields = { "_stamina", "_health", "_satiation", "_mentalHealth", "_mood" };

        private void UiTick()
        {
            try
            {
                UpdateConn();
                _current?.Tick();
            }
            catch (Exception ex)
            {
                AppLog.Add("界面", "刷新界面异常：" + ex.Message, false);
            }
        }

        private void UpdateConn()
        {
            bool live = _session.InGame;
            bool conn = _session.Connected;
            ConnDot.Background = Ui.Br(live ? "B.Ok" : conn ? "B.Warn" : "B.Bad");
            ConnText.Text = _session.Status;
            ConnText.Foreground = Ui.Br(live ? "B.Ok" : "B.Muted");
            PidText.Text = conn ? $"PID {_session.Pid} · v{_session.GameVersion}" : "";
        }

        // ---------------- Toast ----------------
        private sealed class ToastItem
        {
            public string Message { get; set; }
            public Brush Accent { get; set; }
        }

        public void ShowToast(string message, bool ok)
        {
            // 页面里的写入走后台上报，这里统一兜一层：不在 UI 线程就切回 UI 线程，
            // 否则直接操作 ObservableCollection 会抛"该类型的 CollectionView 不支持从不同线程更改"。
            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.BeginInvoke(new Action(() => ShowToast(message, ok)));
                return;
            }
            var list = ToastPanel.ItemsSource as System.Collections.ObjectModel.ObservableCollection<ToastItem>;
            if (list == null)
            {
                list = new System.Collections.ObjectModel.ObservableCollection<ToastItem>();
                ToastPanel.ItemsSource = list;
            }
            var item = new ToastItem { Message = message, Accent = Ui.Br(ok ? "B.Ok" : "B.Warn") };
            list.Add(item);
            while (list.Count > 4) list.RemoveAt(0);
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.2) };
            t.Tick += (s, e) => { t.Stop(); list.Remove(item); };
            t.Start();
        }

        // ---------------- 全局热键 ----------------
        [DllImport("user32.dll")]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
        [DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        private const int WM_HOTKEY = 0x0312;
        private IntPtr _hwnd = IntPtr.Zero;
        private readonly Dictionary<int, string> _hotkeyIds = new Dictionary<int, string>();
        private HwndSource _src;

        private void OnSourceInit(object sender, EventArgs e)
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            _src = HwndSource.FromHwnd(_hwnd);
            _src?.AddHook(WndProc);
        }

        private static uint ParseMods(string s, out uint vk)
        {
            uint m = 0; vk = 0;
            foreach (var part in s.Split('+'))
            {
                var p = part.Trim().ToLowerInvariant();
                if (p == "ctrl" || p == "control") m |= 0x0002;
                else if (p == "alt") m |= 0x0001;
                else if (p == "shift") m |= 0x0004;
                else if (p == "win") m |= 0x0008;
                else if (p.Length == 1) vk = (uint)char.ToUpperInvariant(p[0]);
                else if (p.StartsWith("f") && int.TryParse(p.Substring(1), out int fn)) vk = (uint)(0x70 + fn - 1);
            }
            return m;
        }

        private void RegisterHotkeys()
        {
            if (_hwnd == IntPtr.Zero || _cfg.Hotkeys == null) return;
            int id = 9000;
            var failed = new List<string>();
            foreach (var kv in _cfg.Hotkeys)
            {
                if (string.IsNullOrWhiteSpace(kv.Value)) continue;
                uint vk; uint mods = ParseMods(kv.Value, out vk);
                if (vk == 0) { failed.Add(kv.Value + "（无法识别）"); continue; }
                if (RegisterHotKey(_hwnd, id, mods, vk))
                {
                    _hotkeyIds[id] = kv.Key;
                    id++;
                }
                else failed.Add(kv.Value + "（已被其它程序占用）");
            }
            AppLog.Add("热键", $"已注册 {_hotkeyIds.Count} 个全局热键", failed.Count == 0);
            // 注册失败以前是静默的：用户按了没反应也不知道为什么
            if (failed.Count > 0) ShowToast("热键注册失败：" + string.Join("、", failed), false);
        }

        private void UnregisterHotkeys()
        {
            foreach (var id in _hotkeyIds.Keys) UnregisterHotKey(_hwnd, id);
            _hotkeyIds.Clear();
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_HOTKEY)
            {
                string action;
                if (_hotkeyIds.TryGetValue(wParam.ToInt32(), out action)) RunHotkey(action);
                handled = true;
            }
            return IntPtr.Zero;
        }

        private void RunHotkey(string action)
        {
            switch (action)
            {
                case "toggle":
                    if (Visibility == Visibility.Visible) Hide();
                    else { Show(); WindowState = WindowState.Normal; Activate(); }
                    break;
                case "stamina":
                    QuickWrite("_stamina", "1", "体力已拉满");
                    break;
                case "satiation":
                    QuickWrite("_satiation", "1", "饱食度已拉满");
                    break;
                case "restore":
                    QuickWrite("_health", "1", null); QuickWrite("_mentalHealth", "1", null); QuickWrite("_mood", "1", "状态已恢复");
                    break;
                case "money":
                    AddMoney(10000);
                    break;
            }
        }

        private void QuickWrite(string field, string value, string okMsg)
        {
            if (!_session.InGame || _session.GvPtr == 0) { ShowToast("游戏尚未载入存档", false); return; }
            // 热键处理在 UI 线程上，直接发请求会让界面卡一下；放后台再回报
            long gv = _session.GvPtr;
            System.Threading.Tasks.Task.Run(() =>
            {
                string now;
                bool ok = _session.Write("GameVariables", gv, field, value, out now);
                string msg = okMsg != null ? (ok ? okMsg : "写入失败：" + _session.Bridge.LastError) : null;
                if (msg == null) return;
                Dispatcher.BeginInvoke(new Action(() => ShowToast(msg, ok)));
            });
        }

        private void AddMoney(long delta)
        {
            if (!_session.InGame || _session.GvPtr == 0) { ShowToast("游戏尚未载入存档", false); return; }
            double cur = _session.Num("money");
            long gv = _session.GvPtr;
            System.Threading.Tasks.Task.Run(() =>
            {
                string now;
                bool ok = _session.Write("GameVariables", gv, "money", ((long)(cur + delta)).ToString(), out now);
                Dispatcher.BeginInvoke(new Action(() => ShowToast(ok ? $"金钱 +{delta} → {now}" : "写入失败：" + _session.Bridge.LastError, ok)));
            });
        }

        // ---------------- 窗口按钮 ----------------
        private void BtnMin_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

        private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();
    }

    public sealed class ToastHost
    {
        private readonly Action<string, bool> _sink;
        public ToastHost(Action<string, bool> sink) { _sink = sink; }
        public void Show(string msg, bool ok) => _sink(msg, ok);
    }
}