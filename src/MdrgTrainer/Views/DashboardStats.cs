using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace MdrgTrainer
{
    public abstract class PageBase : UserControl
    {
        protected readonly GameSession S;
        protected readonly StackPanel Root = new StackPanel();
        protected readonly ScrollViewer Scroll;

        protected PageBase(GameSession session)
        {
            S = session;
            Scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Padding = new Thickness(0, 0, 14, 0)
            };
            Root.Margin = new Thickness(0);
            Scroll.Content = Root;
            Content = Scroll;
        }

        public Action<string, bool> ToastRelay;

        protected void Toast(string msg, bool ok = true)
        {
            if (ToastRelay != null) ToastRelay(msg, ok);
        }

        public virtual void OnShow() { }
        public virtual void Tick() { }
    }

    // =====================================================================
    public sealed class DashboardPage : PageBase
    {
        private sealed class Gauge
        {
            public string Field;
            public TextBlock Value;
            public Border BarHost;
            public double Max = 1;
            public Color Color;
            public Switch Lock;
        }

        private readonly List<Gauge> _gauges = new List<Gauge>();
        private TextBlock _moneyText, _dayText, _timeText, _statusText, _subText, _liveText;
        private Border _statusDot;
        private Grid _quickGrid;
        private Switch _liveSwitch;
        public TrainerConfig Cfg;

        public DashboardPage(GameSession s) : base(s)
        {
            Build();
        }

        private void Build()
        {
            // ---- hero strip ----
            var hero = new Grid();
            hero.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            hero.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var left = new StackPanel();
            var t1 = Ui.Text("实时状态总览", 22, "B.Text", true);
            var t2 = Ui.Text("所有数值均直接读写游戏内存，改动即时生效，无需读档", 12, "B.Muted");
            t2.Margin = new Thickness(0, 6, 0, 0);
            left.Children.Add(t1);
            left.Children.Add(t2);

            var statusRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) };
            _statusDot = Ui.Dot("B.Warn");
            _statusText = Ui.Text("正在连接…", 12.5, "B.Muted", true);
            _subText = Ui.Text("", 11.5, "B.Muted");
            statusRow.Children.Add(_statusDot);
            statusRow.Children.Add(new Border { Width = 8 });
            statusRow.Children.Add(_statusText);
            statusRow.Children.Add(new Border { Width = 10 });
            statusRow.Children.Add(_subText);
            left.Children.Add(statusRow);

            Grid.SetColumn(left, 0);
            hero.Children.Add(left);

            var moneyCard = Ui.Card(BuildMoneyCard(), 16, 12);
            moneyCard.MinWidth = 210;
            Grid.SetColumn(moneyCard, 1);
            hero.Children.Add(moneyCard);
            Root.Children.Add(hero);

            Root.Children.Add(new Border { Height = 14 });
            Root.Children.Add(BuildLiveCard());
            Root.Children.Add(new Border { Height = 14 });

            // ---- gauges ----
            var gGrid = new UniformGrid { Columns = 5, Margin = new Thickness(0) };
            gGrid.Children.Add(MakeGauge("_stamina", "体力", 1, "B.Cyan"));
            gGrid.Children.Add(MakeGauge("_health", "健康", 1, "B.Ok"));
            gGrid.Children.Add(MakeGauge("_satiation", "饱食度", 1, "B.Warn"));
            gGrid.Children.Add(MakeGauge("_mentalHealth", "精神状态", 1, "B.Violet"));
            gGrid.Children.Add(MakeGauge("_mood", "心情", 1, "B.Pink"));
            Root.Children.Add(gGrid);

            Root.Children.Add(new Border { Height = 14 });

            // ---- second row: social + time ----
            var row2 = new Grid();
            row2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.4, GridUnitType.Star) });
            row2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var social = new StackPanel();
            social.Children.Add(Ui.Text("直播 / 社交", 13.5, "B.Text", true));
            var socialBody = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            socialBody.Children.Add(MakeLine("关注", "followers"));
            socialBody.Children.Add(MakeLine("订阅", "subs"));
            socialBody.Children.Add(MakeLine("打赏总额", "moneyEarnedFromDonations"));
            socialBody.Children.Add(MakeLine("直播场次", "streamCount"));
            social.Children.Add(socialBody);
            var socialCard = Ui.Card(social);
            Grid.SetColumn(socialCard, 0);
            row2.Children.Add(socialCard);

            var timeCard = new StackPanel();
            timeCard.Children.Add(Ui.Text("时间线", 13.5, "B.Text", true));
            _dayText = Ui.Text("—", 26, "B.Cyan", true, "F.Mono");
            _dayText.Margin = new Thickness(0, 10, 0, 0);
            _timeText = Ui.Text("", 12.5, "B.Muted");
            timeCard.Children.Add(_dayText);
            timeCard.Children.Add(_timeText);
            var tb = Ui.HStack(8,
                Ui.Button("+1 小时", (s, e) => AddTime(60)),
                Ui.Button("+1 天", (s, e) => AddTime(24 * 60)));
            tb.Margin = new Thickness(0, 14, 0, 0);
            timeCard.Children.Add(tb);
            var timeCardOuter = Ui.Card(timeCard);
            timeCardOuter.Margin = new Thickness(14, 0, 0, 0);
            Grid.SetColumn(timeCardOuter, 1);
            row2.Children.Add(timeCardOuter);
            Root.Children.Add(row2);

            Root.Children.Add(new Border { Height = 16 });

            // ---- one-click ----
            var quick = new StackPanel();
            quick.Children.Add(Ui.Text("一键操作", 13.5, "B.Text", true));
            var q2 = Ui.Text("连续点击可叠加；高风险项请谨慎使用", 11.5, "B.Muted");
            q2.Margin = new Thickness(0, 4, 0, 10);
            quick.Children.Add(q2);

            _quickGrid = new Grid();
            for (int i = 0; i < 3; i++) _quickGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            int idx = 0;
            void AddQuick(string label, string desc, RoutedEventHandler h, bool primary = false)
            {
                var inner = new StackPanel();
                inner.Children.Add(Ui.Button(label, h, primary));
                var d = Ui.Text(desc, 10.5, "B.Muted");
                d.Margin = new Thickness(2, 6, 0, 0);
                d.TextWrapping = TextWrapping.Wrap;
                inner.Children.Add(d);
                var b = new Border
                {
                    CornerRadius = new CornerRadius(9),
                    Background = new SolidColorBrush(Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF)),
                    Padding = new Thickness(12),
                    Margin = new Thickness(0, 0, 10, 10),
                    Child = inner
                };
                _quickGrid.Children.Add(b);
                Grid.SetColumn(b, idx % 3);
                Grid.SetRow(b, idx / 3);
                idx++;
            }
            _quickGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _quickGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            AddQuick("体力拉满", "把体力恢复到 100%", (s, e) => SetField("_stamina", "1"), true);
            AddQuick("吃饱喝足", "饱食度恢复到 100%", (s, e) => SetField("_satiation", "1"));
            AddQuick("状态恢复", "健康 / 精神 / 心情 全部拉满", (s, e) =>
            {
                SetField("_health", "1");
                SetField("_mentalHealth", "1");
                SetField("_mood", "1");
            });
            AddQuick("金钱 +10000", "直接增加游戏内货币", (s, e) =>
            {
                var cur = S.Num("money");
                SetField("money", ((long)(cur + 10000)).ToString());
            }, true);
            AddQuick("粉丝 +10000", "提升关注数，触发直播判定", (s, e) =>
            {
                var cur = S.Num("followers");
                SetField("followers", ((long)(cur + 10000)).ToString());
            });
            AddQuick("解锁全部成就", "退出游戏后写存档，重进即全解锁", (s, e) => UnlockAllAchievements());

            quick.Children.Add(_quickGrid);
            Root.Children.Add(Ui.Card(quick));
        }

        private UIElement BuildLiveCard()
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _liveSwitch = new Switch(Cfg == null || Cfg.LiveSync, OnLiveToggled, 38, 20, "实时同步");
            Grid.SetColumn(_liveSwitch, 0);
            grid.Children.Add(_liveSwitch);

            var mid = new StackPanel { Margin = new Thickness(12, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
            mid.Children.Add(Ui.Text("实时同步", 13, "B.Text", true));
            _liveText = Ui.Text("", 11, "B.Muted");
            _liveText.Margin = new Thickness(0, 2, 0, 0);
            mid.Children.Add(_liveText);
            Grid.SetColumn(mid, 1);
            grid.Children.Add(mid);

            var lockHint = Ui.Pill("每个数值卡片右侧可单独锁定", "B.Violet");
            Grid.SetColumn(lockHint, 2);
            grid.Children.Add(lockHint);

            RefreshLiveText();
            return Ui.Card(grid, 14, 9);
        }

        private void OnLiveToggled(bool on)
        {
            if (Cfg == null) return;
            Cfg.LiveSync = on;
            Cfg.Save();
            RefreshLiveText();
            Toast(on ? "实时同步已开启：每 " + Cfg.PollMs + "ms 刷新" : "实时同步已暂停，界面停在最后一帧", true);
            // 立即补一帧：放到后台，别让打开开关的动作卡住界面
            if (on && S.Connected) System.Threading.Tasks.Task.Run(() => { try { S.Poll(); } catch { } });
        }

        private void RefreshLiveText()
        {
            if (_liveText == null) return;
            bool on = Cfg == null || Cfg.LiveSync;
            int ms = Cfg != null && Cfg.PollMs >= 200 ? Cfg.PollMs : 750;
            _liveText.Text = on
                ? $"每 {ms}ms 从游戏内存刷新一次；关闭后不再占用游戏线程"
                : "已暂停 · 打开后立即恢复刷新";
            _liveText.Foreground = Ui.Br(on ? "B.Muted" : "B.Warn");
        }

        private UIElement MakeLine(string label, string field)
        {
            var g = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var l = Ui.Text(label, 12, "B.Muted");
            var v = Ui.Text("0", 12.5, "B.Text", true, "F.Mono");
            v.Name = "v_" + field;
            g.Children.Add(l);
            Grid.SetColumn(v, 1);
            g.Children.Add(v);
            _lineValues[field] = v;
            return g;
        }

        private readonly Dictionary<string, TextBlock> _lineValues = new Dictionary<string, TextBlock>();

        private UIElement BuildMoneyCard()
        {
            var sp = new StackPanel();
            sp.Children.Add(Ui.Text("当前金钱", 11.5, "B.Muted"));
            _moneyText = Ui.Text("0", 30, "B.Pink", true, "F.Mono");
            _moneyText.Margin = new Thickness(0, 4, 0, 10);
            sp.Children.Add(_moneyText);

            var box = new TextBox { Style = (Style)Application.Current.Resources["In.Text"], Text = "10000", Width = 104 };
            var commit = Ui.Button("加钱", (s, e) =>
            {
                double d;
                if (!double.TryParse(box.Text, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out d)
                    && !double.TryParse(box.Text, out d))
                {
                    ToastRelay?.Invoke("金额要填数字，比如 10000", false);
                    return;
                }
                if (d == 0) { ToastRelay?.Invoke("金额不能是 0", false); return; }
                var cur = S.Num("money");
                SetField("money", ((long)(cur + d)).ToString());
            }, true, 12);
            var row = Ui.HStack(8, box, commit);
            sp.Children.Add(row);
            return sp;
        }

        private UIElement MakeGauge(string field, string label, double max, string colorKey)
        {
            var color = Ui.Cl(colorKey);
            var sp = new StackPanel();
            var head = new Grid();
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var lb = Ui.Text(label, 11.5, "B.Muted");
            head.Children.Add(lb);
            bool locked = Cfg != null && Cfg.IsLocked(field);
            var sw = new Switch(locked, on => OnLockToggled(field, on), 32, 17);
            Grid.SetColumn(sw, 1);
            head.Children.Add(sw);
            sp.Children.Add(head);
            var v = Ui.Text("—", 22, colorKey, true, "F.Mono");
            v.Margin = new Thickness(0, 2, 0, 8);
            sp.Children.Add(v);

            var barHost = new Border { Height = 6 };
            var g = new Grid();
            var track = new Border { CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(Color.FromRgb(0x28, 0x16, 0x3E)) };
            var fill = new Border { CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(color), HorizontalAlignment = HorizontalAlignment.Left };
            fill.Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = color, BlurRadius = 12, ShadowDepth = 0, Opacity = 0.8 };
            g.Children.Add(track);
            g.Children.Add(fill);
            barHost.Child = g;
            sp.Children.Add(barHost);

            var rate = Ui.Text("", 10.5, "B.Muted");
            rate.Margin = new Thickness(0, 6, 0, 0);
            sp.Children.Add(rate);

            var card = Ui.Card(sp, 13, 9);
            card.Margin = new Thickness(0, 0, 10, 0);
            card.Tag = new object[] { fill, track, rate };

            _gauges.Add(new Gauge { Field = field, Value = v, BarHost = barHost, Max = max, Color = color, Lock = sw });
            _gaugeCards[field] = card;
            return card;
        }

        private void OnLockToggled(string field, bool on)
        {
            if (Cfg == null) return;
            if (on)
            {
                Cfg.SetLocked(field, true);
                if (!S.InGame) Toast("已锁定，进入存档后自动维持满值", true);
                else Toast("已锁定 " + field + "：低于满值时自动补满", true);
            }
            else
            {
                Cfg.SetLocked(field, false);
                Toast("已解除锁定 " + field, true);
            }
            Cfg.Save();
            RefreshLockVisual();
        }

        private void RefreshLockVisual()
        {
            foreach (var g in _gauges)
            {
                bool on = Cfg != null && Cfg.IsLocked(g.Field);
                g.Value.Opacity = on ? 1 : 0.92;
                if (g.Lock != null && g.Lock.IsOn != on) g.Lock.SetSilent(on);
            }
        }

        private readonly Dictionary<string, Border> _gaugeCards = new Dictionary<string, Border>();

        private void AddTime(int minutes)
        {
            var cur = S.Num("time");
            SetField("time", ((long)(cur + minutes)).ToString());
        }

        private void SetField(string field, string value)
        {
            if (!S.InGame) { Toast("尚未进入存档", false); return; }
            long gv = S.GvPtr;
            string f = field, val = value;
            // 写入放到后台线程：桥接端在忙时一次往返可能几十毫秒，UI 线程不能等
            System.Threading.Tasks.Task.Run(() =>
            {
                string now;
                bool ok = S.Write("GameVariables", gv, f, val, out now);
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (ok) Toast($"{f} → {now}", true);
                    else Toast($"写入失败：{S.Bridge.LastError}", false);
                }));
            });
        }

        private void UnlockAllAchievements()
        {
            // 运行时解锁接口（SaveAchievementHandler.AddAchievement / SaveContainer.UnlockAchievement）在
            // 本作里任何线程调用都会 AccessViolation 闪退，所以统一改成写存档文件。
            if (SaveStore.GameRunning())
            {
                Toast("请先退出游戏：运行中改存档会在退出时被自动保存覆盖", false);
                return;
            }
            if (MessageBox.Show("解锁全部成就需要先退出游戏（写存档文件，重进游戏后生效）。\n\n现在游戏是关闭的，确定继续？",
                    "解锁全部成就", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;

            var ids = AchievementsPage.AllIds();
            string err;
            if (SaveStore.WriteIds(ids, out err)) Toast("已写入 " + ids.Count + " 个成就，重进游戏即可看到全解锁", true);
            else Toast("写入失败：" + err, false);
        }

        private new void Toast(string msg, bool ok = true)
        {
            if (ToastHost != null) ToastHost.Show(msg, ok);
            else ToastRelay?.Invoke(msg, ok);
        }

        public ToastHost ToastHost;

        public override void OnShow()
        {
            // 配置对象在页面构造之后才注入，这里把开关状态同步成真实配置
            if (_liveSwitch != null) _liveSwitch.SetSilent(Cfg == null || Cfg.LiveSync);
            RefreshLiveText();
            RefreshLockVisual();
            Tick();
        }

        public override void Tick()
        {
            bool live = S.PollOk && S.InGame;
            bool paused = Cfg != null && !Cfg.LiveSync;
            _statusDot.Background = Ui.Br(live ? "B.Ok" : (S.Connected ? "B.Warn" : "B.Bad"));
            _statusText.Text = S.Status;
            _statusText.Foreground = Ui.Br(live ? "B.Ok" : "B.Muted");
            if (paused) _subText.Text = "实时同步已暂停 · 数值停在最后一帧";
            else if (live && S.LastPoll != DateTime.MinValue)
                _subText.Text = $"最近刷新 {Math.Max(0, (DateTime.Now - S.LastPoll).TotalSeconds):0.0} 秒前";
            else _subText.Text = S.SubStatus;

            if (!live) return;

            _moneyText.Text = ((long)S.Num("money")).ToString("N0");
            double t = S.Num("time");
            int day = (int)(t / 1440) + 1;
            int hh = (int)((t % 1440) / 60);
            int mm = (int)(t % 60);
            _dayText.Text = $"第 {day} 天";
            _timeText.Text = $"{hh:00}:{mm:00} · 累计 {((long)t)} 分钟 · 阶段 {((int)S.Num("stage"))}";

            foreach (var g in _gauges)
            {
                double v = S.Num(g.Field);
                g.Value.Text = g.Max <= 1 ? v.ToString("0.00") : v.ToString("0.#");
                if (_gaugeCards.TryGetValue(g.Field, out var card) && card.Tag is object[] parts)
                {
                    var fill = (Border)parts[0];
                    var track = (Border)parts[1];
                    var rate = (TextBlock)parts[2];
                    double ratio = g.Max <= 0 ? 0 : Math.Max(0, Math.Min(1, v / g.Max));
                    double trackW = track.ActualWidth;
                    // 首帧布局还没完成时 ActualWidth 是 0，会把进度条画成空条；改用卡片宽度兜底
                    if (trackW <= 0) trackW = Math.Max(0, card.ActualWidth - 34);
                    double w = trackW * ratio;
                    fill.BeginAnimation(FrameworkElement.WidthProperty,
                        new DoubleAnimation(fill.ActualWidth, w, TimeSpan.FromMilliseconds(320)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
                    rate.Text = (ratio * 100).ToString("0") + "%";
                }
            }

            foreach (var kv in _lineValues)
                kv.Value.Text = ((long)S.Num(kv.Key)).ToString("N0");
        }
    }

    // =====================================================================
    public sealed class StatsPage : PageBase
    {
        private readonly List<StatRow> _rows = new List<StatRow>();
        private readonly Dictionary<string, StackPanel> _groups = new Dictionary<string, StackPanel>();
        private readonly List<Border> _groupCards = new List<Border>();
        private string _filter = "全部";

        public StatsPage(GameSession s) : base(s) { Build(); }

        private void Build()
        {
            var head = new Grid();
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var l = new StackPanel();
            l.Children.Add(Ui.Text("属性面板", 22, "B.Text", true));
            var sub = Ui.Text("数值改动会立即写入游戏对象；滑块用于快速定位，精确值请直接输入后回车", 12, "B.Muted");
            sub.Margin = new Thickness(0, 6, 0, 0);
            l.Children.Add(sub);
            head.Children.Add(l);

            var chips = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            foreach (var g in new[] { "全部", "经济", "身体", "心理", "社交", "时间" })
            {
                var name = g;
                var b = Ui.Button(g, (s, e) => { _filter = name; ApplyFilter(); });
                b.Margin = new Thickness(0, 0, 6, 0);
                b.Padding = new Thickness(12, 5, 12, 5);
                chips.Children.Add(b);
            }
            Grid.SetColumn(chips, 1);
            head.Children.Add(chips);
            Root.Children.Add(head);
            Root.Children.Add(new Border { Height = 16 });

            foreach (var grp in new[] { "经济", "身体", "心理", "社交", "时间" })
            {
                var sp = new StackPanel();
                var titleRow = new StackPanel { Orientation = Orientation.Horizontal };
                titleRow.Children.Add(Ui.Text(grp, 14, "B.Text", true));
                var cnt = S.Stats.Count(x => x.Group == grp);
                var pill = Ui.Pill(cnt + " 项", "B.Violet");
                pill.Margin = new Thickness(8, 0, 0, 0);
                titleRow.Children.Add(pill);
                sp.Children.Add(titleRow);
                sp.Children.Add(new Border { Height = 10 });

                foreach (var def in S.Stats.Where(x => x.Group == grp))
                {
                    var row = new StatRow(def);
                    row.Commit += (r, val) => Commit(r, val);
                    _rows.Add(row);
                    sp.Children.Add(row);
                }
                var card = Ui.Card(sp, 16);
                card.Margin = new Thickness(0, 0, 0, 14);
                _groupCards.Add(card);
                _groups[grp] = sp;
                Root.Children.Add(card);
            }

            var tip = Ui.Text("提示：带有「高危」标记的字段直接关联结局判定，改动后建议立刻存档观察。", 11.5, "B.Muted");
            tip.TextWrapping = TextWrapping.Wrap;
            Root.Children.Add(tip);
        }

        private void ApplyFilter()
        {
            foreach (var c in _groupCards) c.Visibility = Visibility.Visible;
            if (_filter == "全部") return;
            foreach (var kv in _groups)
            {
                int i = new[] { "经济", "身体", "心理", "社交", "时间" }.ToList().IndexOf(kv.Key);
                if (i >= 0 && i < _groupCards.Count)
                    _groupCards[i].Visibility = kv.Key == _filter ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        private void Commit(StatRow row, string value)
        {
            if (!S.InGame) return;
            double dv;
            if (!double.TryParse(value, System.Globalization.NumberStyles.Float,
                                 System.Globalization.CultureInfo.InvariantCulture, out dv))
            {
                Toast("请输入数字：" + value, false);
                return;
            }
            // NaN / 无穷大会被插进游戏内存：体力变成 NaN 后所有比较判定全部失效，
            // 界面百分比换算也会炸，属于能把游戏玩死的写入，必须在这里拦掉。
            if (double.IsNaN(dv) || double.IsInfinity(dv))
            {
                Toast("不接受 NaN / 无穷大，请输入正常数值", false);
                return;
            }
            // 超出字段允许范围的值一律钳制：以前完全不拦，写 1e9 进 0~1 的状态值，
            // 游戏拿到一个离谱的值后会出现"体力几百倍"之类的状态，读档也救不回来。
            double typed = dv;
            if (dv < row.Def.Min) dv = row.Def.Min;
            if (dv > row.Def.Max) dv = row.Def.Max;
            if (dv != typed)
                Toast("超出 " + row.Def.Label + " 的范围，已按 " + row.Def.Min + " ~ " + row.Def.Max + " 取 " + dv + " 写入", true);
            // 整数字段必须发整数：以前把 0.5 原样发过去，引擎按 Int32 收就变成 0，
            // 用户看到"写入成功但数值没变"。这里统一按 Kind 量化。
            if (row.Def.Kind == "int")
                value = ((long)Math.Round(dv, MidpointRounding.AwayFromZero)).ToString(System.Globalization.CultureInfo.InvariantCulture);
            else
                value = dv.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture);
            // 把钳制/取整后的真实值回填到输入框（force：输入框有焦点也要回填），
            // 否则用户敲了 1e9 点写入，框里还留着 1e9
            row.SetValue(dv, true);
            long gv = S.GvPtr;
            string f = row.Def.Field;
            System.Threading.Tasks.Task.Run(() =>
            {
                string now;
                bool ok = S.Write("GameVariables", gv, f, value, out now);
                Dispatcher.BeginInvoke(new Action(() => row.Flash(ok)));
            });
        }

        public override void OnShow() { Tick(); }

        public override void Tick()
        {
            if (!S.InGame) return;
            foreach (var r in _rows)
            {
                // 统一走 GameSession.Num：整数列在 GetValue<double>() 上会抛，
                // 以前这里 continue 掉，结果"金钱/关注数"这类整数行从来不刷新。
                double d = S.Num(r.Def.Field, double.NaN);
                if (double.IsNaN(d)) continue;
                r.SetValue(d);
            }
        }
    }
}