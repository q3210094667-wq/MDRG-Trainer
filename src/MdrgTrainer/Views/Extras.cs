using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MdrgTrainer
{
    // =====================================================================
    //  画廊：读取随程序分发的场景缩略图
    // =====================================================================
    public sealed class GalleryPage : PageBase
    {
        private sealed class Item
        {
            public string File;
            public string Name;
            public int W, H;
        }

        private readonly List<Item> _all = new List<Item>();
        private readonly WrapPanel _wrap = new WrapPanel { Orientation = Orientation.Horizontal };
        private readonly TextBox _search = new TextBox { Width = 220 };
        private readonly TextBlock _count = Ui.Text("", 11.5, "B.Muted");
        private int _limit = 400;

        public GalleryPage(GameSession s) : base(s)
        {
            Build();
            Loaded += (a, b) => { if (_all.Count == 0) LoadManifest(); };
        }

        private void Build()
        {
            Root.Children.Add(Ui.Text("画廊 · 场景鉴赏", 22, "B.Text", true));
            Root.Children.Add(Ui.Text("直接从游戏资源包中提取的场景原画缩略图，只读浏览，不会写入游戏", 12, "B.Muted"));

            _search.Style = (Style)Application.Current.Resources["In.Text"];
            _search.Width = 230;
            _search.Margin = new Thickness(0, 14, 0, 0);
            _search.ToolTip = "输入场景名的一部分即可筛选";
            _search.TextChanged += (a, b) => Apply();

            var searchLabel = Ui.Text("搜索", 12, "B.Muted");
            searchLabel.VerticalAlignment = VerticalAlignment.Center;
            searchLabel.Margin = new Thickness(0, 14, 0, 0);
            var bar = Ui.HStack(10,
                searchLabel,
                _search,
                Ui.Button("刷新", (a, b) => LoadManifest()),
                Ui.Button("打开画廊目录", (a, b) => OpenFolder()),
                Ui.Button("再显示 200 张", (a, b) => { _limit += 200; Apply(); }),
                _count);
            bar.Margin = new Thickness(0, 0, 0, 4);
            Root.Children.Add(bar);

            var host = new Border
            {
                Margin = new Thickness(0, 10, 0, 0),
                Child = _wrap
            };
            Root.Children.Add(host);
            Root.Children.Add(Ui.Text("提示：缩略图为 232px 宽、按滚动顺序渐进加载；点开可看原图。", 11, "B.Muted"));
        }

        private void OpenFolder()
        {
            try
            {
                var dir = TrainerConfig.GalleryRoot;
                if (!Directory.Exists(dir)) { Toast("画廊目录不存在：" + dir, false); return; }
                System.Diagnostics.Process.Start("explorer.exe", dir);
            }
            catch { }
        }

        private void LoadManifest()
        {
            _all.Clear();
            try
            {
                var mf = Path.Combine(TrainerConfig.GalleryRoot, "manifest.json");
                if (File.Exists(mf))
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(mf));
                    foreach (var it in doc.RootElement.EnumerateArray())
                    {
                        // 单个坏条目不应该让整张画廊空白：缺 file 就跳过，缺 name 用文件名兜底
                        try
                        {
                            if (it.ValueKind != JsonValueKind.Object) continue;
                            if (!it.TryGetProperty("file", out var fe) || fe.ValueKind != JsonValueKind.String) continue;
                            var file = fe.GetString();
                            if (string.IsNullOrEmpty(file)) continue;
                            var name = it.TryGetProperty("name", out var ne) && ne.ValueKind == JsonValueKind.String
                                ? ne.GetString() : Path.GetFileNameWithoutExtension(file);
                            _all.Add(new Item
                            {
                                File = Path.Combine(TrainerConfig.GalleryRoot, file),
                                Name = name ?? "",
                                W = it.TryGetProperty("w", out var w) && w.ValueKind == JsonValueKind.Number ? w.GetInt32() : 0,
                                H = it.TryGetProperty("h", out var h) && h.ValueKind == JsonValueKind.Number ? h.GetInt32() : 0
                            });
                        }
                        catch { }
                    }
                }
            }
            catch (Exception ex)
            {
                Toast("读取画廊索引失败：" + ex.Message, false);
            }
            Apply();
        }

        private void Apply()
        {
            _wrap.Children.Clear();
            _decode.Clear();
            string kw = (_search.Text ?? "").Trim();
            var list = string.IsNullOrEmpty(kw)
                ? _all
                : _all.Where(x => x.Name.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            _count.Text = list.Count > _limit
                ? $"显示 {_limit} / {list.Count} 张（共 {_all.Count}）"
                : $"{list.Count} 张（共 {_all.Count}）";

            foreach (var it in list.Take(_limit))
            {
                var card = new Border
                {
                    Width = 208,
                    Margin = new Thickness(0, 0, 12, 12),
                    CornerRadius = new CornerRadius(8),
                    BorderThickness = new Thickness(1),
                    BorderBrush = new SolidColorBrush(Color.FromRgb(0x2E, 0x1B, 0x48)),
                    Background = new SolidColorBrush(Color.FromRgb(0x12, 0x0A, 0x1F)),
                    Cursor = System.Windows.Input.Cursors.Hand,
                    Tag = it
                };
                var sp = new StackPanel();
                var img = new Image { Height = 117, Stretch = Stretch.UniformToFill };
                img.Opacity = 0;
                _decode.Enqueue(new KeyValuePair<Image, string>(img, it.File));
                var clip = new Border { CornerRadius = new CornerRadius(8, 8, 0, 0), ClipToBounds = true, Child = img };
                sp.Children.Add(clip);
                var name = Ui.Text(string.IsNullOrEmpty(it.Name) ? "(未命名)" : it.Name, 11, "B.Text");
                name.Margin = new Thickness(8, 6, 8, 2);
                name.TextTrimming = TextTrimming.CharacterEllipsis;
                var meta = Ui.Text($"{it.W}×{it.H}", 10, "B.Muted");
                meta.Margin = new Thickness(8, 0, 8, 8);
                sp.Children.Add(name);
                sp.Children.Add(meta);
                card.Child = sp;
                card.MouseLeftButtonUp += (s, e) => ShowBig(it);
                card.MouseEnter += (s, e) => card.BorderBrush = Ui.Br("B.Pink");
                card.MouseLeave += (s, e) => card.BorderBrush = new SolidColorBrush(Color.FromRgb(0x2E, 0x1B, 0x48));
                _wrap.Children.Add(card);
            }

            if (_all.Count == 0)
            {
                _wrap.Children.Add(Ui.Text("没有找到画廊素材。请确认程序目录下的 gallery 文件夹完整（含 manifest.json）。", 12, "B.Warn"));
            }
            PumpDecode();
        }

        // ---- 缩略图渐进解码：一次只解几张，避免一次加载上百张图把界面卡住 ----
        private readonly Queue<KeyValuePair<Image, string>> _decode = new Queue<KeyValuePair<Image, string>>();
        private System.Windows.Threading.DispatcherTimer _decodeTimer;

        private void PumpDecode()
        {
            if (_decodeTimer == null)
            {
                _decodeTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
                _decodeTimer.Tick += (s, e) => PumpDecode();
            }
            for (int i = 0; i < 6 && _decode.Count > 0; i++)
            {
                var job = _decode.Dequeue();
                try
                {
                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.UriSource = new Uri(job.Value, UriKind.Absolute);
                    bmp.DecodePixelWidth = 232;
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.EndInit();
                    job.Key.Source = bmp;
                    job.Key.Opacity = 1;
                }
                catch { }
            }
            if (_decode.Count == 0) _decodeTimer.Stop();
            else _decodeTimer.Start();
        }

        private void ShowBig(Item it)
        {
            var win = new Window
            {
                Title = it.Name,
                Width = 1000,
                Height = 640,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Background = new SolidColorBrush(Color.FromRgb(0x07, 0x03, 0x0D)),
                WindowStyle = WindowStyle.SingleBorderWindow
            };
            var g = new Grid();
            var img = new Image { Stretch = Stretch.Uniform, Margin = new Thickness(10) };
            try
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.UriSource = new Uri(it.File, UriKind.Absolute);
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.EndInit();
                img.Source = bmp;
            }
            catch { }
            g.Children.Add(img);
            var cap = Ui.Text($"{it.Name}   {it.W}×{it.H}", 12, "B.Muted");
            cap.VerticalAlignment = VerticalAlignment.Bottom;
            cap.HorizontalAlignment = HorizontalAlignment.Center;
            cap.Margin = new Thickness(0, 0, 0, 8);
            g.Children.Add(cap);
            win.Content = g;
            win.Show();
        }
    }

    // =====================================================================
    //  日志
    // =====================================================================
    public sealed class LogsPage : PageBase
    {
        private readonly ListBox _list = new ListBox();
        private int _lastCount = -1;

        public LogsPage(GameSession s) : base(s)
        {
            Root.Children.Add(Ui.Text("运行日志", 22, "B.Text", true));
            Root.Children.Add(Ui.Text("记录每一次与游戏的读写交互，出现异常时可据此定位（文件同时写入 logs 目录）", 12, "B.Muted"));

            var bar = Ui.HStack(10,
                Ui.Button("清空显示", (a, b) => { AppLog.Lines.Clear(); _lastCount = -1; }),
                Ui.Button("打开日志目录", (a, b) => OpenLogs()),
                Ui.Button("复制全部", (a, b) => CopyAll()));
            bar.Margin = new Thickness(0, 12, 0, 10);
            Root.Children.Add(bar);

            _list.Background = Brushes.Transparent;
            _list.BorderThickness = new Thickness(0);
            _list.Foreground = Ui.Br("B.Muted");
            _list.FontFamily = Ui.F("F.Mono");
            _list.FontSize = 11.5;
            _list.ItemsSource = AppLog.Lines;
            _list.DisplayMemberPath = "Text";
            _list.Height = 460;
            Root.Children.Add(_list);
        }

        private void OpenLogs()
        {
            try
            {
                var dir = Path.Combine(AppContext.BaseDirectory, "logs");
                Directory.CreateDirectory(dir);
                System.Diagnostics.Process.Start("explorer.exe", dir);
            }
            catch { }
        }

        private void CopyAll()
        {
            try
            {
                Clipboard.SetText(string.Join(Environment.NewLine, AppLog.Lines.Select(x => x.Text)));
                Toast("已复制 " + AppLog.Lines.Count + " 行日志");
            }
            catch (Exception ex) { Toast("复制失败：" + ex.Message, false); }
        }

        public override void Tick()
        {
            if (AppLog.Lines.Count != _lastCount)
            {
                _lastCount = AppLog.Lines.Count;
                if (_list.Items.Count > 0) _list.ScrollIntoView(_list.Items[_list.Items.Count - 1]);
            }
        }
    }
}