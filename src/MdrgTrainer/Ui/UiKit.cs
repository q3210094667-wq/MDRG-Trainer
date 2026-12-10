using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace MdrgTrainer
{
    public static class Ui
    {
        public static Brush Br(string key) => (Brush)Application.Current.Resources[key];
        public static Color Cl(string key)
        {
            var v = Application.Current.Resources[key];
            if (v is Color c) return c;
            if (v is SolidColorBrush sb) return sb.Color;
            if (v is GradientBrush gb && gb.GradientStops.Count > 0) return gb.GradientStops[0].Color;
            return Colors.White;
        }
        public static FontFamily F(string key) => (FontFamily)Application.Current.Resources[key];

        public static TextBlock Text(string text, double size = 13, string brush = "B.Text", bool bold = false, string font = "F.Ui")
        {
            var t = new TextBlock
            {
                Text = text,
                FontSize = size,
                FontFamily = F(font),
                Foreground = Br(brush),
                FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            };
            return t;
        }

        public static Border Card(UIElement child, double pad = 16, double radius = 10)
        {
            var b = new Border
            {
                CornerRadius = new CornerRadius(radius),
                BorderThickness = new Thickness(1),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x2E, 0x1B, 0x48)),
                Background = new LinearGradientBrush(
                    Color.FromRgb(0x19, 0x0F, 0x29), Color.FromRgb(0x11, 0x09, 0x1C), 90),
                Padding = new Thickness(pad),
                Child = child
            };
            return b;
        }

        public static Border GlowCard(UIElement child, Color glow, double pad = 16)
        {
            var b = Card(child, pad);
            b.Effect = new DropShadowEffect { Color = glow, BlurRadius = 26, ShadowDepth = 0, Opacity = 0.28 };
            return b;
        }

        public static StackPanel VStack(double spacing = 8, params UIElement[] items)
        {
            var sp = new StackPanel { Orientation = Orientation.Vertical };
            foreach (var it in items)
            {
                if (it is FrameworkElement fe) fe.Margin = new Thickness(0, sp.Children.Count == 0 ? 0 : spacing, 0, 0);
                sp.Children.Add(it);
            }
            return sp;
        }

        public static StackPanel HStack(double spacing = 8, params UIElement[] items)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            foreach (var it in items)
            {
                if (it is FrameworkElement fe) fe.Margin = new Thickness(sp.Children.Count == 0 ? 0 : spacing, 0, 0, 0);
                sp.Children.Add(it);
            }
            return sp;
        }

        public static Grid Row(params UIElement[] cells)
        {
            var g = new Grid();
            for (int i = 0; i < cells.Length; i++)
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = i == 0 ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
            for (int i = 0; i < cells.Length; i++)
            {
                Grid.SetColumn(cells[i], i);
                if (cells[i] is FrameworkElement fe) fe.VerticalAlignment = VerticalAlignment.Center;
                g.Children.Add(cells[i]);
            }
            return g;
        }

        public static Border Pill(string text, string colorKey = "B.Ok", bool filled = false)
        {
            var c = Cl(colorKey);
            var b = new Border
            {
                CornerRadius = new CornerRadius(99),
                Padding = new Thickness(9, 3, 9, 3),
                Background = filled ? new SolidColorBrush(Color.FromArgb(0x33, c.R, c.G, c.B)) : new SolidColorBrush(Color.FromArgb(0x1A, c.R, c.G, c.B)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x66, c.R, c.G, c.B)),
                BorderThickness = new Thickness(1),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = text,
                    FontSize = 11.5,
                    FontFamily = F("F.Ui"),
                    Foreground = new SolidColorBrush(c)
                }
            };
            return b;
        }

        public static Button Button(string text, RoutedEventHandler click, bool primary = false, double fontSize = 12.5)
        {
            var b = new Button
            {
                Content = text,
                FontSize = fontSize,
                Style = (Style)Application.Current.Resources[primary ? "Btn.Primary" : "Btn.Ghost"],
                Focusable = false
            };
            if (click != null) b.Click += click;
            return b;
        }

        public static Border Dot(string colorKey = "B.Ok", double size = 8)
        {
            return new Border
            {
                Width = size,
                Height = size,
                CornerRadius = new CornerRadius(size),
                Background = Br(colorKey),
                VerticalAlignment = VerticalAlignment.Center,
                Effect = new DropShadowEffect { Color = Cl(colorKey), BlurRadius = 12, ShadowDepth = 0, Opacity = 0.9 }
            };
        }

        public static void FadeIn(UIElement el, double from = 0, int ms = 220, double yFrom = 8)
        {
            el.Opacity = from;
            var tt = el as FrameworkElement;
            TranslateTransform tr = null;
            if (tt != null)
            {
                tr = new TranslateTransform(0, yFrom);
                tt.RenderTransform = tr;
                tr.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(yFrom, 0, TimeSpan.FromMilliseconds(ms))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                });
            }
            el.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(from, 1, TimeSpan.FromMilliseconds(ms)));
        }

        public static Border Bar(double ratio, Color color, double height = 6)
        {
            var track = new Border
            {
                CornerRadius = new CornerRadius(height),
                Background = new SolidColorBrush(Color.FromRgb(0x28, 0x16, 0x3E)),
                Height = height
            };
            var fill = new Border
            {
                CornerRadius = new CornerRadius(height),
                Background = new SolidColorBrush(color),
                HorizontalAlignment = HorizontalAlignment.Left,
                Effect = new DropShadowEffect { Color = color, BlurRadius = 10, ShadowDepth = 0, Opacity = 0.7 }
            };
            var g = new Grid();
            g.Children.Add(track);
            g.Children.Add(fill);
            track.SizeChanged += (s, e) => fill.Width = Math.Max(0, Math.Min(1, ratio)) * track.ActualWidth;
            g.Loaded += (s, e) => fill.Width = Math.Max(0, Math.Min(1, ratio)) * track.ActualWidth;
            fill.Tag = ratio;
            return new Border { Child = g, Height = height };
        }

        public static Separator Line(double margin = 10)
        {
            return new Separator
            {
                Margin = new Thickness(0, margin, 0, margin),
                Background = new SolidColorBrush(Color.FromRgb(0x2A, 0x18, 0x42)),
                Height = 1
            };
        }
    }

    /// <summary>扁平胶囊开关。点一下立刻生效（Toggled 回调），状态可外部同步。</summary>
    public sealed class Switch : Border
    {
        private readonly Border _thumb;
        private bool _on;

        public bool IsOn => _on;
        public event Action<bool> Toggled;

        public Switch(bool on, Action<bool> onChange, double width = 38, double height = 20, string name = null)
        {
            Width = width;
            Height = height;
            CornerRadius = new CornerRadius(height / 2);
            BorderThickness = new Thickness(1);
            Cursor = System.Windows.Input.Cursors.Hand;
            VerticalAlignment = VerticalAlignment.Center;
            // 以前只有鼠标事件：键盘按不到、自动化/AX 树里也没有这个控件，
            // 用户想用键盘或辅助工具切换开关完全没办法。这里补上焦点、快捷键与无障碍语义。
            Focusable = true;
            KeyboardNavigation.SetIsTabStop(this, true);   // Border 不是 Control，Tab 停靠要单独设
            if (!string.IsNullOrEmpty(name)) AutomationProperties.SetName(this, name);
            AutomationProperties.SetHelpText(this, "按空格或回车切换");
            _thumb = new Border
            {
                Width = height - 6,
                Height = height - 6,
                CornerRadius = new CornerRadius(height),
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(2, 0, 0, 0),
                Background = Brushes.White
            };
            Child = _thumb;
            if (onChange != null) Toggled += onChange;
            Render(on);
            // 只在"按下也在自己身上"时才切换：以前只挂 MouseLeftButtonUp，
            // 从别处拖过来松手也会把开关翻掉。
            bool pressedHere = false;
            MouseLeftButtonDown += (s, e) =>
            {
                pressedHere = true;
                Focus();
                e.Handled = true;
            };
            MouseLeftButtonUp += (s, e) =>
            {
                bool wasPressed = pressedHere;
                pressedHere = false;
                if (wasPressed) Flush(e);
                else e.Handled = true;
            };
            LostMouseCapture += (s, e) => { pressedHere = false; };
            // 键盘焦点要有可见反馈，否则 Tab 过来根本看不出焦点在哪
            GotFocus += (s, e) => { BorderBrush = Brushes.White; BorderThickness = new Thickness(1.6); };
            LostFocus += (s, e) => { BorderThickness = new Thickness(1); Render(_on); };
            KeyDown += (s, e) =>
            {
                if (e.Key == Key.Space || e.Key == Key.Enter || e.Key == Key.Return)
                {
                    Flush(e);
                    e.Handled = true;
                }
            };
        }

        private void Flush(RoutedEventArgs e)
        {
            Render(!_on);
            try { Toggled?.Invoke(_on); }
            catch (Exception ex)
            {
                // 以前这里是空 catch：开关的副作用（写配置、停线程）抛异常后界面状态和实际行为不一致，
                // 还完全查不出原因。至少要留一条日志。
                try { AppLog.Add("开关", "切换回调异常：" + ex.Message, false); } catch { }
            }
            if (e != null) e.Handled = true;
        }

        /// <summary>供无障碍接口（屏幕阅读器 / 自动化工具）调用。</summary>
        public void ToggleFromAutomation() { Flush(null); }

        protected override AutomationPeer OnCreateAutomationPeer() { return new SwitchPeer(this); }

        private sealed class SwitchPeer : FrameworkElementAutomationPeer, IToggleProvider
        {
            public SwitchPeer(Switch owner) : base(owner) { }
            private Switch S => (Switch)Owner;
            protected override string GetClassNameCore() { return "Switch"; }
            protected override AutomationControlType GetAutomationControlTypeCore() { return AutomationControlType.CheckBox; }
            protected override string GetNameCore()
            {
                var n = base.GetNameCore();
                return string.IsNullOrEmpty(n) ? "开关" : n;
            }
            public ToggleState ToggleState { get { return S.IsOn ? ToggleState.On : ToggleState.Off; } }
            public void Toggle() { S.ToggleFromAutomation(); }
            public override object GetPattern(PatternInterface patternInterface)
            {
                return patternInterface == PatternInterface.Toggle ? this : base.GetPattern(patternInterface);
            }
        }

        /// <summary>只改外观，不触发回调（用于从配置同步初始状态）。</summary>
        public void SetSilent(bool on) { Render(on); }

        private void Render(bool on)
        {
            _on = on;
            Background = on ? Ui.Br("B.Pink") : new SolidColorBrush(Color.FromRgb(0x2A, 0x18, 0x42));
            BorderBrush = on ? Ui.Br("B.Pink") : new SolidColorBrush(Color.FromRgb(0x3A, 0x22, 0x58));
            _thumb.HorizontalAlignment = on ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            _thumb.Margin = on ? new Thickness(0, 0, 2, 0) : new Thickness(2, 0, 0, 0);
            _thumb.Opacity = on ? 1 : 0.75;
        }
    }

    /// <summary>A labelled numeric editor with slider, quick buttons and live read-back.</summary>
    public sealed class StatRow : Border
    {
        public StatDef Def { get; }
        private readonly Slider _slider;
        private readonly TextBox _box;
        private readonly TextBlock _hint;
        private bool _suspending;

        public event Action<StatRow, string> Commit;

        public StatRow(StatDef def)
        {
            Def = def;
            CornerRadius = new CornerRadius(8);
            Background = new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF));
            Padding = new Thickness(12, 9, 12, 9);
            Margin = new Thickness(0, 0, 0, 7);

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(148) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(96) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var labelCol = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var top = new StackPanel { Orientation = Orientation.Horizontal };
            top.Children.Add(Ui.Text(def.Label, 13, "B.Text", true));
            if (def.Risk == 2)
                top.Children.Add(new Border { Margin = new Thickness(6, 0, 0, 0), Child = Ui.Pill("高危", "B.Bad") });
            else if (def.Risk == 1)
                top.Children.Add(new Border { Margin = new Thickness(6, 0, 0, 0), Child = Ui.Pill("谨慎", "B.Warn") });
            labelCol.Children.Add(top);
            if (!string.IsNullOrEmpty(def.Unit))
                labelCol.Children.Add(Ui.Text(def.Unit, 10.5, "B.Muted"));
            Grid.SetColumn(labelCol, 0);

            _slider = new Slider
            {
                Minimum = def.Min,
                Maximum = def.Max,
                SmallChange = def.Step,
                LargeChange = def.Step * 10,
                Style = (Style)Application.Current.Resources["In.Slider"],
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(4, 0, 12, 0),
                IsSnapToTickEnabled = false
            };
            Grid.SetColumn(_slider, 1);

            _box = new TextBox
            {
                Style = (Style)Application.Current.Resources["In.Text"],
                HorizontalContentAlignment = HorizontalAlignment.Right,
                Text = "0"
            };
            Grid.SetColumn(_box, 2);

            var btns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
            var minus = Ui.Button("−", (s, e) => Nudge(-def.Step));
            var plus = Ui.Button("+", (s, e) => Nudge(def.Step));
            var set = Ui.Button("写入", (s, e) => Commit?.Invoke(this, _box.Text), true, 12);
            minus.Width = 30; minus.Padding = new Thickness(0, 4, 0, 4);
            plus.Width = 30; plus.Padding = new Thickness(0, 4, 0, 4);
            set.Padding = new Thickness(12, 5, 12, 5);
            btns.Children.Add(minus);
            btns.Children.Add(new Border { Width = 4 });
            btns.Children.Add(plus);
            btns.Children.Add(new Border { Width = 6 });
            btns.Children.Add(set);
            Grid.SetColumn(btns, 3);

            _hint = Ui.Text("", 10.5, "B.Muted");
            _hint.Margin = new Thickness(0, 4, 0, 0);

            grid.Children.Add(labelCol);
            grid.Children.Add(_slider);
            grid.Children.Add(_box);
            grid.Children.Add(btns);

            var wrap = new StackPanel();
            wrap.Children.Add(grid);
            if (!string.IsNullOrEmpty(def.Note)) wrap.Children.Add(_hint);
            Child = wrap;

            _slider.ValueChanged += (s, e) =>
            {
                if (_suspending) return;
                _box.Text = Format(_slider.Value);
            };
            _box.KeyDown += (s, e) =>
            {
                if (e.Key == System.Windows.Input.Key.Enter) Commit?.Invoke(this, _box.Text);
            };
        }

        private void Nudge(double delta)
        {
            // 解析失败时不要拿 0 当基数（"清空输入框点 + 会变成 0+1"），直接以当前真实值为起点
            if (!double.TryParse(_box.Text, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double v)
                && !double.TryParse(_box.Text, out v))
            {
                v = _slider.Value;
                _box.Text = Format(v);
            }
            v += delta;
            if (v < Def.Min) v = Def.Min;
            if (v > Def.Max) v = Def.Max;
            _box.Text = Format(v);
            Commit?.Invoke(this, _box.Text);
        }

        public string Format(double v)
        {
            if (Def.Kind == "int") return ((long)Math.Round(v, MidpointRounding.AwayFromZero)).ToString(System.Globalization.CultureInfo.InvariantCulture);
            return Math.Round(v, 3).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
        }

        public void SetValue(double v, bool force = false)
        {
            // 用户正在这个输入框里打字时不要抢着刷新，否则每 750ms 就会被实时数值覆盖。
            // force=true 用于"刚点过写入"：这时必须把真正写进去的值回填，否则输入框还显示 1e9。
            if (!force && _box.IsKeyboardFocusWithin) return;
            _suspending = true;
            _box.Text = Format(v);
            if (v >= Def.Min && v <= Def.Max) _slider.Value = v;
            _suspending = false;
        }

        public string RawValue => _box.Text;

        public void Flash(bool ok)
        {
            var c = ok ? Ui.Cl("B.Ok") : Ui.Cl("B.Bad");
            Background = new SolidColorBrush(Color.FromArgb(0x40, c.R, c.G, c.B));
            var anim = new ColorAnimation(Color.FromArgb(0x40, c.R, c.G, c.B), Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF), TimeSpan.FromMilliseconds(700));
            var brush = new SolidColorBrush(Color.FromArgb(0x40, c.R, c.G, c.B));
            Background = brush;
            brush.BeginAnimation(SolidColorBrush.ColorProperty, anim);
        }
    }
}