using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MdrgTrainer
{
// =====================================================================
    public sealed class ItemsPage : PageBase
    {
        private sealed class Row
        {
            public long Ptr;
            public int Id;
            public int Count;
            public double Quality;
            public int Loc;
            public bool Fav;
            public string Name = "?";
            public int Price;
            public bool Stackable = true;
            public double Value { get { return Price * (double)Count; } }
        }

        private readonly StackPanel _list = new StackPanel();
        private readonly Dictionary<long, string> _names = new Dictionary<long, string>();
        private readonly Dictionary<long, int> _prices = new Dictionary<long, int>();
        private readonly Dictionary<long, bool> _stackable = new Dictionary<long, bool>();
        private readonly List<Row> _rows = new List<Row>();
        private TextBlock _count, _hint, _summary;
        private TextBox _search;
        private CheckBox _owned;
        private bool _busy;

        public ItemsPage(GameSession s) : base(s) { Build(); }

        private void Build()
        {
            var head = new Grid();
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var l = new StackPanel();
            l.Children.Add(Ui.Text("背包与物品", 22, "B.Text", true));
            var sub = Ui.Text("读取游戏内存里的物品实例，改数量与品质立即生效，无需读档重进", 12, "B.Muted");
            sub.Margin = new Thickness(0, 6, 0, 0);
            l.Children.Add(sub);
            _count = Ui.Text("", 11.5, "B.Muted");
            _count.Margin = new Thickness(0, 8, 0, 0);
            l.Children.Add(_count);
            head.Children.Add(l);

            var btns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            btns.Children.Add(Ui.Button("刷新背包", (s, e) => Load(true)));
            var all999 = Ui.Button("全部数量 999", (s, e) => BulkCount(), false, 12);
            all999.Margin = new Thickness(8, 0, 0, 0);
            btns.Children.Add(all999);
            var allq = Ui.Button("全部满品质", (s, e) => BulkQuality(), false, 12);
            allq.Margin = new Thickness(8, 0, 0, 0);
            btns.Children.Add(allq);
            Grid.SetColumn(btns, 1);
            head.Children.Add(btns);

            Root.Children.Add(head);
            Root.Children.Add(new Border { Height = 12 });

            var bar = new StackPanel();
            _search = new TextBox
            {
                Style = (Style)Application.Current.Resources["In.Text"],
                Width = 230,
                ToolTip = "输入物品名称的一部分，或直接输入物品 id 精确查找"
            };
            _search.TextChanged += (s, e) => Render();
            var searchLabel = Ui.Text("搜索", 12, "B.Muted");
            searchLabel.VerticalAlignment = VerticalAlignment.Center;
            _owned = new CheckBox { Content = "只看持有", Foreground = Ui.Br("B.Muted"), IsChecked = true, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0), FontSize = 12 };
            _owned.Checked += (s, e) => Render();
            _owned.Unchecked += (s, e) => Render();
            bar.Children.Add(Ui.HStack(8, searchLabel, _search, _owned));
            _summary = Ui.Text("", 11.5, "B.Muted");
            _summary.Margin = new Thickness(0, 8, 0, 0);
            bar.Children.Add(_summary);
            _hint = Ui.Text("", 11, "B.Muted");
            _hint.Margin = new Thickness(0, 4, 0, 0);
            _hint.TextWrapping = TextWrapping.Wrap;
            bar.Children.Add(_hint);
            Root.Children.Add(Ui.Card(bar));
            Root.Children.Add(new Border { Height = 12 });

            Root.Children.Add(_list);
        }

        public override void OnShow() { Load(false); }

        private void Load(bool force)
        {
            // 单飞：绝不允许两个读取同时跑（会互相覆盖 _rows）。force 只决定要不要给用户一句提示。
            if (_busy)
            {
                if (force && _hint != null) _hint.Text = "上一次读取还没结束，请稍候…";
                return;
            }
            _busy = true;
            _count.Text = "读取中…";
            _hint.Text = "正在从游戏内存枚举物品，请稍候";
            // 每件物品要发 6~8 次请求，几十件就是几百次往返，绝不能放在 UI 线程上做
            var rows = new List<Row>();
            string status = null, hint = null;
            Task.Run(() =>
            {
                try { Fetch(rows, out status, out hint); }
                catch (Exception ex) { status = "读取背包失败"; hint = ex.Message; }
            }).ContinueWith(_ =>
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    try
                    {
                        _rows.Clear();
                        _rows.AddRange(rows);
                        if (status != null) _count.Text = status;
                        _hint.Text = hint ?? "";
                        Render();
                    }
                    finally { _busy = false; }
                }));
            });
        }

        /// <summary>在后台线程枚举物品，只写局部变量，不碰任何 UI 元素。</summary>
        private void Fetch(List<Row> rows, out string status, out string hint)
        {
            status = null; hint = null;
            if (!S.InGame)
            {
                status = "尚未进入存档";
                hint = "进入游戏并载入存档后，这里会按真实内存列出背包里的每一件物品。";
                return;
            }
            var im = S.Read("GameVariables", S.GvPtr, "itemManager");
            long imPtr;
            if (!TryPtr(im, out imPtr))
            {
                status = "无法定位物品管理器";
                hint = "当前存档可能还没创建物品系统，试着在游戏里打开一次背包再刷新。";
                return;
            }
            var itemsField = S.Read("ItemManager", imPtr, "items");
            long itemsPtr;
            if (!TryPtr(itemsField, out itemsPtr))
            {
                status = "背包为空";
                hint = "物品管理器还没有生成背包列表（通常读档后才会建立）。";
                return;
            }
            var coll = S.Bridge.Request("collection", new JsonObject { ["obj"] = itemsPtr });
            if (!(coll is JsonObject co) || !(co["items"] is JsonArray arr))
            {
                status = "读取背包列表失败";
                hint = S.Bridge.LastError ?? "";
                return;
            }

            int raw = 0;
            foreach (var it in arr)
            {
                long p;
                if (!long.TryParse(it?.ToString(), out p) || p == 0) continue;
                raw++;
                // 判定「是不是真空位」只看预制体：这个游戏的背包物品 _id 恒为 -1、刚买来 _count 还是 0，
                // 但 _prefab 一定指向真实 ItemPrefab；以前用 id<0 && cnt<=0 判断，会把真实物品全当成空占位丢掉。
                long prefabPtr;
                if (!TryPtr(S.Read("Item", p, "_prefab"), out prefabPtr)) continue;
                int id = ToInt(S.Read("Item", p, "_id"));
                int cnt = ToInt(S.Read("Item", p, "_count"));
                var row = new Row
                {
                    Ptr = p,
                    Id = id,
                    Count = cnt,
                    Quality = ToDouble(S.Read("Item", p, "_quality")),
                    Loc = ToInt(S.Read("Item", p, "itemLocation")),
                    Fav = IsTrue(S.Read("Item", p, "IsFavourite"))
                };
                int price;
                bool stackable;
                row.Name = ResolvePrefab(p, out price, out stackable);
                row.Price = price;
                row.Stackable = stackable;
                rows.Add(row);
            }

            status = rows.Count == 0
                ? "没有读到可用的物品对象（枚举到 " + raw + " 个槽位）"
                : "共 " + rows.Count + " 件物品，其中持有 " + rows.Count(r => r.Count > 0) + " 件";
            if (rows.Count == 0)
                hint = "在游戏里买点东西或捡起物品后点「刷新背包」；换存档会自动重读。";
        }

        private static string LocName(int loc)
        {
            // ItemLocationEnum：0=AtHome 1=Carried 2=BorrowedFromShop
            switch (loc)
            {
                case 0: return "在家";
                case 1: return "随身";
                case 2: return "借自商店";
                default: return "未知(" + loc + ")";
            }
        }

        private string ResolvePrefab(long itemPtr, out int price, out bool stackable)
        {
            price = 0;
            stackable = true;
            long p;
            if (!TryPtr(S.Read("Item", itemPtr, "_prefab"), out p)) return "未绑定预制体";
            bool sc;
            if (_stackable.TryGetValue(p, out sc)) stackable = sc;
            else
            {
                stackable = IsTrue(S.Read("ItemPrefab", p, "<IsStackable>k__BackingField"));
                _stackable[p] = stackable;
            }
            string cached;
            if (_names.TryGetValue(p, out cached))
            {
                int cp;
                if (_prices.TryGetValue(p, out cp)) price = cp;
                return cached;
            }
            var nmNode = S.Read("ItemPrefab", p, "<Name>k__BackingField");
            if (nmNode == null && !string.IsNullOrEmpty(S.Bridge.LastError)) return "名称读取失败";
            var nm = nmNode?.ToString();
            if (string.IsNullOrWhiteSpace(nm)) nm = "未命名物品";
            int pv = ToInt(S.Read("ItemPrefab", p, "<Price>k__BackingField"));
            _names[p] = nm;
            _prices[p] = pv;
            price = pv;
            return nm;
        }

        private void Render()
        {
            _list.Children.Clear();
            if (_rows.Count == 0) { _summary.Text = "显示 0 件"; return; }

            string kw = (_search?.Text ?? "").Trim();
            bool owned = _owned != null && _owned.IsChecked == true;
            var view = _rows.Where(r =>
                (kw.Length == 0 || r.Name.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0 || r.Id.ToString() == kw) &&
                (!owned || r.Count > 0)).ToList();

            double total = 0;
            foreach (var r in _rows) if (r.Count > 0) total += r.Value;
            _summary.Text = "显示 " + view.Count + " / " + _rows.Count + " 件　·　持有总估值 " + total.ToString("#,0") + " ₵";

            if (view.Count == 0)
            {
                var empty = Ui.Text(kw.Length > 0 ? "没有匹配的物品" : "没有持有的物品", 12, "B.Muted");
                empty.Margin = new Thickness(4, 8, 0, 0);
                _list.Children.Add(empty);
                return;
            }

            foreach (var r in view) _list.Children.Add(Card(r));
        }

        private UIElement Card(Row r)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var left = new StackPanel();
            var title = new StackPanel { Orientation = Orientation.Horizontal };
            title.Children.Add(Ui.Text(r.Name, 13.5, "B.Text", true));
            if (r.Fav)
            {
                var fav = Ui.Pill("收藏", "B.Pink");
                fav.Margin = new Thickness(8, 0, 0, 0);
                title.Children.Add(fav);
            }
            var lp = Ui.Pill("位置 " + LocName(r.Loc), "B.Violet");
            lp.Margin = new Thickness(8, 0, 0, 0);
            title.Children.Add(lp);
            left.Children.Add(title);

            var meta = Ui.Text("id " + (r.Id >= 0 ? r.Id.ToString() : "—") + "　数量 " + r.Count + "　品质 " + r.Quality.ToString("0.00") + "　单价 " + r.Price + " ₵"
                + (r.Stackable ? "" : "　不可堆叠"), 11.5, "B.Muted", false, "F.Mono");
            meta.Margin = new Thickness(0, 6, 0, 0);
            left.Children.Add(meta);
            Grid.SetColumn(left, 0);
            g.Children.Add(left);

            var cntBox = new TextBox { Style = (Style)Application.Current.Resources["In.Text"], Text = r.Count.ToString(), Width = 68 };
            var qBox = new TextBox { Style = (Style)Application.Current.Resources["In.Text"], Text = r.Quality.ToString("0.00"), Width = 68 };

            var ops = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            ops.Children.Add(cntBox);
            var setCnt = Ui.Button("改数量", (s, e) => SetCount(r, cntBox.Text), true, 11.5);
            setCnt.Margin = new Thickness(6, 0, 0, 0);
            ops.Children.Add(setCnt);
            var p999 = Ui.Button("999", (s, e) => SetCount(r, "999"), false, 11.5);
            p999.Margin = new Thickness(4, 0, 0, 0);
            ops.Children.Add(p999);
            ops.Children.Add(new Border { Width = 14, Height = 1 });
            ops.Children.Add(qBox);
            var setQ = Ui.Button("改品质", (s, e) => SetQuality(r, qBox.Text), false, 11.5);
            setQ.Margin = new Thickness(6, 0, 0, 0);
            ops.Children.Add(setQ);
            var qmax = Ui.Button("满", (s, e) => SetQuality(r, "1"), false, 11.5);
            qmax.Margin = new Thickness(4, 0, 0, 0);
            ops.Children.Add(qmax);
            Grid.SetColumn(ops, 1);
            g.Children.Add(ops);

            var card = Ui.Card(g, 12, 8);
            card.Margin = new Thickness(0, 0, 0, 8);
            return card;
        }

        private void SetCount(Row r, string text)
        {
            int v;
            if (!int.TryParse((text ?? "").Trim(), out v) || v < 0)
            {
                ToastRelay?.Invoke("数量必须是 0 或正整数", false);
                return;
            }
            // 一次写入就是一次 socket 往返，放后台；写完再回 UI 线程刷新这一行
            Task.Run(() =>
            {
                string now;
                bool ok = S.Write("Item", r.Ptr, "_count", v.ToString(), out now);
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    ToastRelay?.Invoke(ok ? r.Name + " 数量 → " + now : "写入失败：" + S.Bridge.LastError, ok);
                    if (ok) { r.Count = v; Load(true); }
                }));
            });
        }

        private void SetQuality(Row r, string text)
        {
            double v;
            if (!double.TryParse((text ?? "").Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out v)
                && !double.TryParse((text ?? "").Trim(), out v))
            {
                ToastRelay?.Invoke("品质要填 0~1 之间的小数", false);
                return;
            }
            if (v < -0.01 || v > 1.01)
            {
                ToastRelay?.Invoke("品质范围是 0~1", false);
                return;
            }
            string val = v.ToString("0.###", CultureInfo.InvariantCulture);
            Task.Run(() =>
            {
                string now;
                bool ok = S.Write("Item", r.Ptr, "_quality", val, out now);
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    ToastRelay?.Invoke(ok ? r.Name + " 品质 → " + now : "写入失败：" + S.Bridge.LastError, ok);
                    if (ok) { r.Quality = v; Load(true); }
                }));
            });
        }

        private void BulkCount()
        {
            var holders = _rows.Where(r => r.Count > 0).ToList();
            if (holders.Count == 0) { ToastRelay?.Invoke("背包里没有持有的物品", false); return; }
            int stackableN = holders.Count(r => r.Stackable);
            if (MessageBox.Show("把持有的 " + holders.Count + " 件物品的数量全部设为 999？\n（其中不可堆叠的 " + (holders.Count - stackableN) + " 件会被跳过）", "批量修改",
                    MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            var targets = holders.Where(r => r.Stackable).Select(r => r.Ptr).ToList();
            Task.Run(() =>
            {
                int n = 0;
                foreach (var p in targets)
                {
                    string now;
                    if (S.Write("Item", p, "_count", "999", out now)) n++;
                }
                int done = n;
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    ToastRelay?.Invoke("已改写 " + done + " 件可堆叠物品的数量（跳过 " + (holders.Count - stackableN) + " 件不可堆叠）", done > 0);
                    Load(true);
                }));
            });
        }

        private void BulkQuality()
        {
            var holders = _rows.Where(r => r.Count > 0).ToList();
            if (holders.Count == 0) { ToastRelay?.Invoke("背包里没有持有的物品", false); return; }
            if (MessageBox.Show("把持有的 " + holders.Count + " 件物品的品质全部拉满（1.00）？\n品质会影响售价与属性加成。", "批量修改",
                    MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            var targets = holders.Select(r => r.Ptr).ToList();
            Task.Run(() =>
            {
                int n = 0;
                foreach (var p in targets)
                {
                    string now;
                    if (S.Write("Item", p, "_quality", "1", out now)) n++;
                }
                int done = n;
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    ToastRelay?.Invoke("已改写 " + done + " 件物品的品质", done > 0);
                    Load(true);
                }));
            });
        }

        private static bool TryPtr(JsonNode node, out long ptr)
        {
            ptr = 0;
            if (node == null) return false;
            return long.TryParse(node.ToString(), out ptr) && ptr > 4096;
        }

        private static int ToInt(JsonNode node)
        {
            int v;
            if (node == null) return 0;
            return int.TryParse(node.ToString(), out v) ? v : 0;
        }

        private static double ToDouble(JsonNode node)
        {
            double v;
            if (node == null) return 0;
            return double.TryParse(node.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : 0;
        }

        private static bool IsTrue(JsonNode node)
        {
            var s = node?.ToString();
            return string.Equals(s, "true", StringComparison.OrdinalIgnoreCase);
        }
    }


    // =====================================================================
    public sealed class FieldsPage : PageBase
    {
        private readonly ListBox _classList = new ListBox();
        private readonly StackPanel _fieldPanel = new StackPanel();
        private readonly TextBox _search = new TextBox();
        private TextBlock _clsTitle, _clsMeta;
        private string _currentClass;
        private long _instancePtr;
        private readonly Dictionary<string, TextBlock> _valueTexts = new Dictionary<string, TextBlock>();

        public FieldsPage(GameSession s) : base(s) { Build(); }

        private void Build()
        {
            var head = new StackPanel();
            head.Children.Add(Ui.Text("变量百科（全字段浏览器）", 22, "B.Text", true));
            var sub = Ui.Text("直接检索游戏程序集里的任意类与字段，读取并改写真实内存值 —— 高级功能的最后一道保险", 12, "B.Muted");
            sub.Margin = new Thickness(0, 6, 0, 0);
            sub.TextWrapping = TextWrapping.Wrap;
            head.Children.Add(sub);
            Root.Children.Add(head);
            Root.Children.Add(new Border { Height = 14 });

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(300) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // left: search + class list
            var left = new StackPanel();
            _search.Style = (Style)Application.Current.Resources["In.Text"];
            _search.Text = "";
            _search.KeyDown += (s, e) => { if (e.Key == System.Windows.Input.Key.Enter) DoSearch(); };
            left.Children.Add(_search);
            var sb = Ui.Button("搜索类名", (s, e) => DoSearch(), true, 12);
            sb.Margin = new Thickness(0, 8, 0, 10);
            left.Children.Add(sb);

            _classList.Height = 520;
            _classList.Background = Brushes.Transparent;
            _classList.Foreground = Ui.Br("B.Text");
            _classList.BorderThickness = new Thickness(0);
            _classList.SelectionChanged += (s, e) => { if (_classList.SelectedItem is ClassItem ci) SelectClass(ci.Full); };
            var lbStyle = new Style(typeof(ListBoxItem));
            lbStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(8, 5, 8, 5)));
            lbStyle.Setters.Add(new Setter(Control.FontFamilyProperty, Ui.F("F.Mono")));
            lbStyle.Setters.Add(new Setter(Control.FontSizeProperty, 11.5));
            lbStyle.Setters.Add(new Setter(Control.ForegroundProperty, Ui.Br("B.Text")));
            lbStyle.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
            _classList.ItemContainerStyle = lbStyle;
            left.Children.Add(_classList);
            var leftCard = Ui.Card(left, 12);
            Grid.SetColumn(leftCard, 0);
            grid.Children.Add(leftCard);

            // right: fields
            var right = new StackPanel();
            _clsTitle = Ui.Text("选择左侧的类", 15, "B.Text", true);
            right.Children.Add(_clsTitle);
            _clsMeta = Ui.Text("例如搜索 GameVariables / Item / FlagEntry", 11.5, "B.Muted");
            _clsMeta.Margin = new Thickness(0, 4, 0, 10);
            right.Children.Add(_clsMeta);

            var toolbar = new StackPanel { Orientation = Orientation.Horizontal };
            toolbar.Children.Add(Ui.Button("定位实例", (s, e) => FindInstance(), true, 12));
            var readAll = Ui.Button("刷新数值", (s, e) => RefreshValues(), false, 12);
            readAll.Margin = new Thickness(8, 0, 0, 0);
            toolbar.Children.Add(readAll);
            right.Children.Add(toolbar);

            var sv = new ScrollViewer { Height = 500, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 10, 0, 0) };
            sv.Content = _fieldPanel;
            right.Children.Add(sv);

            var rightCard = Ui.Card(right, 12);
            Grid.SetColumn(rightCard, 2);
            grid.Children.Add(rightCard);

            Root.Children.Add(grid);
        }

        private sealed class ClassItem
        {
            public string Full;
            public override string ToString() => Full;
        }

        private void DoSearch()
        {
            var q = _search.Text?.Trim() ?? "";
            if (q.Length < 2) q = "Game";
            var res = S.Bridge.Request("classes", new JsonObject { ["filter"] = q, ["image"] = "GameAssembly" });
            _classList.Items.Clear();
            if (res is JsonArray arr)
            {
                foreach (var c in arr.Take(300))
                    _classList.Items.Add(new ClassItem { Full = c?["full"]?.ToString() });
            }
        }

        private void SelectClass(string full)
        {
            _currentClass = full;
            _clsTitle.Text = full;
            _fieldPanel.Children.Clear();
            _valueTexts.Clear();
            _instancePtr = 0;

            var res = S.Bridge.Request("fields", new JsonObject { ["cls"] = full });
            if (!(res is JsonArray arr))
            {
                _clsMeta.Text = "读取字段失败：" + S.Bridge.LastError;
                return;
            }
            _clsMeta.Text = $"{arr.Count} 个字段 · 点击「定位实例」后可编辑";

            foreach (var f in arr)
            {
                var n = f?["n"]?.ToString();
                var t = f?["t"]?.ToString();
                var k = f?["k"]?.ToString();
                var isStatic = f?["s"]?.GetValue<bool>() ?? false;
                if (string.IsNullOrEmpty(n) || n.StartsWith("Native")) continue;

                var row = new Grid { Margin = new Thickness(0, 0, 0, 5) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(170) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var nl = Ui.Text(n, 11.5, isStatic ? "B.Violet" : "B.Text", false, "F.Mono");
                nl.ToolTip = t;
                Grid.SetColumn(nl, 0);
                row.Children.Add(nl);

                var tl = Ui.Text((k ?? "?") + (isStatic ? " · static" : ""), 10.5, "B.Muted", false, "F.Mono");
                Grid.SetColumn(tl, 1);
                row.Children.Add(tl);

                var val = Ui.Text("—", 11.5, "B.Cyan", false, "F.Mono");
                Grid.SetColumn(val, 2);
                row.Children.Add(val);
                _valueTexts[n] = val;

                var box = new TextBox { Style = (Style)Application.Current.Resources["In.Text"], Width = 90, Text = "" };
                var set = Ui.Button("写入", (s, e) =>
                {
                    if (_instancePtr == 0 && !isStatic) { Toast("请先定位实例", false); return; }
                    string typeHint = k ?? "";
                    string raw = (box.Text ?? "").Trim();
                    if (raw.Length == 0) { Toast("请先填入要写入的值", false); return; }
                    // 按字段类型先做一次形状校验，避免把 1.5 写进 int、把文字写进 float
                    if (typeHint.IndexOf("Int", StringComparison.OrdinalIgnoreCase) >= 0
                        || typeHint.Equals("short", StringComparison.OrdinalIgnoreCase)
                        || typeHint.Equals("byte", StringComparison.OrdinalIgnoreCase)
                        || typeHint.Equals("bool", StringComparison.OrdinalIgnoreCase))
                    {
                        if (typeHint.Equals("bool", StringComparison.OrdinalIgnoreCase))
                        {
                            if (!(raw == "0" || raw == "1" || raw.Equals("true", StringComparison.OrdinalIgnoreCase)
                                || raw.Equals("false", StringComparison.OrdinalIgnoreCase) || raw == "是" || raw == "否"))
                            { Toast("布尔字段只能填 0/1/true/false", false); return; }
                        }
                        else if (long.TryParse(raw, out long _iv) == false)
                        { Toast(typeHint + " 字段必须填整数", false); return; }
                    }
                    else if (typeHint.StartsWith("Single", StringComparison.OrdinalIgnoreCase)
                        || typeHint.StartsWith("Double", StringComparison.OrdinalIgnoreCase)
                        || typeHint.StartsWith("float", StringComparison.OrdinalIgnoreCase)
                        || typeHint.StartsWith("double", StringComparison.OrdinalIgnoreCase))
                    {
                        if (!double.TryParse(raw, NumberStyles.Any, CultureInfo.InvariantCulture, out double _dv)
                            && !double.TryParse(raw, out _dv))
                        { Toast(typeHint + " 字段必须填数字", false); return; }
                    }
                    string now;
                    bool ok = S.Write(_currentClass, _instancePtr, n, raw, out now);
                    Toast(ok ? $"{n} → {now}" : "写入失败：" + S.Bridge.LastError, ok);
                    if (ok) val.Text = now;
                }, false, 11);
                set.Padding = new Thickness(9, 3, 9, 3);
                var ops = Ui.HStack(5, box, set);
                Grid.SetColumn(ops, 3);
                row.Children.Add(ops);

                _fieldPanel.Children.Add(row);
            }
        }

        private void FindInstance()
        {
            if (string.IsNullOrEmpty(_currentClass)) { Toast("先选择一个类", false); return; }
            // 以前这里是同步请求：遍历 12 万个节点、最长 12 秒全压在 UI 线程，
            // 期间窗口完全无响应（定时器、热键、拖动全停），看着就像卡死。
            string cls = _currentClass;
            _clsMeta.Text = "正在遍历对象图…（后台进行，可继续操作）";
            System.Threading.Tasks.Task.Run(() =>
            {
                JsonNode res = null;
                try
                {
                    res = S.Bridge.Request("find", new JsonObject { ["cls"] = cls, ["max"] = 4, ["depth"] = 7, ["nodes"] = 120000 }, 12000);
                }
                catch { }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (cls != _currentClass) return;   // 等待期间用户换了类，结果作废
                    ApplyFindResult(res);
                }));
            });
        }

        private void ApplyFindResult(JsonNode res)
        {
            try
            {
                if (res is JsonArray arr && arr.Count > 0)
                {
                    long ptr;
                    long.TryParse(arr[0]?["ptr"]?.ToString(), out ptr);
                    if (ptr <= 4096)
                    {
                        // 以前解析失败会显示 "实例 0x0"，看起来像找到了但实际不能用
                        _instancePtr = 0;
                        _clsMeta.Text = "返回的实例地址无效，请重新查找";
                        RefreshValues();
                        return;
                    }
                    _instancePtr = ptr;
                    _clsMeta.Text = $"实例 0x{ptr:X} · 共发现 {arr.Count} 个（取第一个）";
                    RefreshValues();
                }
                else
                {
                    _instancePtr = 0;
                    _clsMeta.Text = "未找到实例（对象可能尚未创建；静态字段仍可读取）";
                    RefreshValues();
                }
            }
            catch (Exception ex)
            {
                _clsMeta.Text = "查找失败：" + ex.Message;
            }
        }

        private void RefreshValues()
        {
            if (string.IsNullOrEmpty(_currentClass)) return;
            foreach (var kv in _valueTexts)
            {
                var v = S.Read(_currentClass, _instancePtr, kv.Key);
                kv.Value.Text = v?.ToString() ?? "null";
                if (kv.Value.Text.Length > 40) kv.Value.Text = kv.Value.Text.Substring(0, 40) + "…";
            }
        }


        public override void OnShow()
        {
            if (_classList.Items.Count == 0) DoSearch();
        }
    }

    // =====================================================================
    public sealed class SettingsPage : PageBase
    {
        /// <summary>游戏目录被改动时通知主窗口写回配置，避免重启后回退到旧路径。</summary>
        public static event Action<string> RootChanged;

        private TextBox _rootBox;
        private TextBlock _stateText;
        private readonly GameSession _s;
        private Switch _swLive, _swAuto, _swHidden;
        private TextBlock _intText;
        public TrainerConfig Cfg;

        public SettingsPage(GameSession s) : base(s) { _s = s; Build(); }

        private void Build()
        {
            var head = new StackPanel();
            head.Children.Add(Ui.Text("设置与维护", 22, "B.Text", true));
            var sub = Ui.Text("游戏路径、组件安装、存档备份与诊断", 12, "B.Muted");
            sub.Margin = new Thickness(0, 6, 0, 0);
            head.Children.Add(sub);
            Root.Children.Add(head);
            Root.Children.Add(new Border { Height = 16 });

            // game root
            var sp = new StackPanel();
            sp.Children.Add(Ui.Text("游戏目录", 13.5, "B.Text", true));
            _rootBox = new TextBox { Style = (Style)Application.Current.Resources["In.Text"], Text = _s.GameRoot ?? "" };
            _rootBox.Margin = new Thickness(0, 10, 0, 8);
            sp.Children.Add(_rootBox);
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(Ui.Button("浏览…", (s, e) => Browse(), false, 12));
            var save = Ui.Button("应用并连接", (s, e) =>
            {
                _s.GameRoot = _rootBox.Text?.Trim();
                RootChanged?.Invoke(_s.GameRoot);
                // Attach 内部有 1.2s 连接 + 4s 环境查询超时，不能放在 UI 线程上
                Toast("正在连接…", true);
                System.Threading.Tasks.Task.Run(() => _s.Attach()).ContinueWith(_ =>
                {
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        UpdateState();
                        Toast("已重新连接：" + _s.Status, _s.Connected);
                    }));
                });
            }, true, 12);
            save.Margin = new Thickness(8, 0, 0, 0);
            row.Children.Add(save);
            var inst = Ui.Button("安装 / 修复组件", (s, e) => Install(), false, 12);
            inst.Margin = new Thickness(8, 0, 0, 0);
            row.Children.Add(inst);
            var open = Ui.Button("打开目录", (s, e) =>
            {
                try { Process.Start(new ProcessStartInfo("explorer.exe", _s.GameRoot ?? ".") { UseShellExecute = true }); } catch { }
            }, false, 12);
            open.Margin = new Thickness(8, 0, 0, 0);
            row.Children.Add(open);
            sp.Children.Add(row);

            _stateText = Ui.Text("", 11.5, "B.Muted");
            _stateText.Margin = new Thickness(0, 10, 0, 0);
            _stateText.TextWrapping = TextWrapping.Wrap;
            sp.Children.Add(_stateText);
            Root.Children.Add(Ui.Card(sp));
            Root.Children.Add(new Border { Height = 14 });

            // 实时刷新（开关即时生效，不需要重启修改器）
            var live = new StackPanel();
            live.Children.Add(Ui.Text("实时刷新与连接", 13.5, "B.Text", true));
            var lv = Ui.Text("关闭实时同步后，后台线程不再访问游戏内存，界面停在最后一帧；再次打开立即恢复。", 11.5, "B.Muted");
            lv.Margin = new Thickness(0, 6, 0, 10);
            lv.TextWrapping = TextWrapping.Wrap;
            live.Children.Add(lv);

            SwitchRow(live, "实时同步", "每 750ms 从游戏读一次状态并刷新界面", true, out _swLive, v =>
            {
                if (Cfg == null) return;
                Cfg.LiveSync = v; Cfg.Save();
                Toast(v ? "实时同步已开启" : "实时同步已暂停", true);
            });
            SwitchRow(live, "自动接管", "检测到游戏启动后自动连上，不用手点", false, out _swAuto, v =>
            {
                if (Cfg == null) return;
                Cfg.AutoAttach = v; Cfg.Save();
                Toast(v ? "已开启自动接管" : "已关闭自动接管：需手动点「应用并连接」", true);
            });
            SwitchRow(live, "窗口隐藏时继续刷新", "关闭可省一点 CPU，但锁定数值会暂停维持", false, out _swHidden, v =>
            {
                if (Cfg == null) return;
                Cfg.PollWhileHidden = v; Cfg.Save();
                Toast(v ? "隐藏窗口时仍在刷新" : "隐藏窗口后暂停刷新与锁定", true);
            });

            var intRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            var intLabel = Ui.Text("刷新间隔", 12.5, "B.Text");
            intLabel.Width = 118;
            intRow.Children.Add(intLabel);
            _intText = Ui.Text("", 11.5, "B.Muted");
            _intText.Margin = new Thickness(10, 0, 0, 0);
            foreach (var ms in new[] { 300, 750, 1500, 3000 })
            {
                int val = ms;
                var b = Ui.Button(ms + "ms", (s, e) =>
                {
                    if (Cfg == null) return;
                    Cfg.PollMs = val; Cfg.Save();
                    SyncLiveUi();
                    Toast("刷新间隔：" + val + "ms", true);
                }, false, 11.5);
                b.Margin = new Thickness(6, 0, 0, 0);
                b.Padding = new Thickness(10, 4, 10, 4);
                intRow.Children.Add(b);
            }
            intRow.Children.Add(_intText);
            live.Children.Add(intRow);
            Root.Children.Add(Ui.Card(live));
            Root.Children.Add(new Border { Height = 14 });

            // backup
            var bk = new StackPanel();
            bk.Children.Add(Ui.Text("存档备份与回滚", 13.5, "B.Text", true));
            var bks = Ui.Text("备份只复制 Saves 目录（存档本体），体积小、速度快。改动数值或走剧情分支前建议先备份一次，随时可回滚。", 11.5, "B.Muted");
            bks.Margin = new Thickness(0, 6, 0, 10);
            bks.TextWrapping = TextWrapping.Wrap;
            bk.Children.Add(bks);
            var brow = new StackPanel { Orientation = Orientation.Horizontal };
            brow.Children.Add(Ui.Button("立即备份存档", (s, e) => Backup(), true, 12));
            var of = Ui.Button("打开备份目录", (s, e) => Backups.OpenFolder(), false, 12);
            of.Margin = new Thickness(8, 0, 0, 0);
            brow.Children.Add(of);
            var rf = Ui.Button("刷新列表", (s, e) => LoadBackups(), false, 12);
            rf.Margin = new Thickness(8, 0, 0, 0);
            brow.Children.Add(rf);
            bk.Children.Add(brow);

            _backupBox = new ListBox
            {
                Height = 120,
                Margin = new Thickness(0, 10, 0, 0),
                Background = new SolidColorBrush(Color.FromRgb(0x10, 0x08, 0x1B)),
                BorderThickness = new Thickness(0),
                Foreground = Ui.Br("B.Text"),
                FontSize = 11.5
            };
            _backupBox.DisplayMemberPath = "Summary";
            bk.Children.Add(_backupBox);

            var rrow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
            rrow.Children.Add(Ui.Button("回滚到所选备份", (s, e) => RestoreSelected(), false, 12));
            var hint = Ui.Text("回滚会覆盖当前存档，建议先在游戏内退出到标题界面", 11, "B.Muted");
            hint.Margin = new Thickness(10, 0, 0, 0);
            rrow.Children.Add(hint);
            bk.Children.Add(rrow);
            Root.Children.Add(Ui.Card(bk));
            Root.Children.Add(new Border { Height = 14 });

            // diagnosis
            var diag = new StackPanel();
            diag.Children.Add(Ui.Text("运行诊断", 13.5, "B.Text", true));
            var dg = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            _diagLines = dg;
            diag.Children.Add(dg);
            var dbtns = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
            dbtns.Children.Add(Ui.Button("重新诊断", (s, e) => RunDiagnosis(), true, 12));
            diag.Children.Add(dbtns);
            Root.Children.Add(Ui.Card(diag));
            Root.Children.Add(new Border { Height = 14 });

            var about = new StackPanel();
            about.Children.Add(Ui.Text("关于", 13.5, "B.Text", true));
            var a1 = Ui.Text(
                "MDRG 修改器 v" + typeof(SettingsPage).Assembly.GetName().Version.ToString(3) +
                " · 面向 My Dystopian Robot Girlfriend (Unity 6 / IL2CPP) 的运行时修改工具。\n" +
                "实现方式：进程内桥接插件直接调用 IL2CPP 运行时 API，按「类名 + 字段名」定位内存，不写死地址，游戏小版本更新后依然可用。\n" +
                "全部功能均为本地读写，不联网、不改游戏文件本体。",
                11.5, "B.Muted");
            a1.TextWrapping = TextWrapping.Wrap;
            a1.Margin = new Thickness(0, 8, 0, 0);
            about.Children.Add(a1);
            Root.Children.Add(Ui.Card(about));

            RunDiagnosis();
        }

        private StackPanel _diagLines;

        private void RunDiagnosis()
        {
            _diagLines.Children.Clear();
            void Line(string label, bool ok, string detail)
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
                row.Children.Add(Ui.Dot(ok ? "B.Ok" : "B.Bad", 7));
                var t = Ui.Text(label, 12, "B.Text");
                t.Margin = new Thickness(8, 0, 0, 0);
                row.Children.Add(t);
                var d = Ui.Text(detail, 11.5, "B.Muted", false, "F.Mono");
                d.Margin = new Thickness(10, 0, 0, 0);
                row.Children.Add(d);
                _diagLines.Children.Add(row);
            }

            bool hasRoot = GameSession.LooksLikeGameRoot(_s.GameRoot);
            Line("游戏目录", hasRoot, _s.GameRoot ?? "未找到");
            Line("桥接组件", _s.BridgeInstalled(), _s.BridgeInstalled() ? "已安装" : "未安装（点击上方安装按钮）");
            int procs = GameSession.GameProcessIds().Count;
            Line("多开检测", procs <= 1, procs == 0 ? "没有游戏进程" : procs == 1 ? "1 个进程，正常" : procs + " 个进程，只保留一个");
            Line("TCP 连接", _s.Connected, _s.Connected ? "已连接" : "等待游戏启动");
            Line("存档载入", _s.InGame, _s.InGame ? "已载入游戏变量" : "在标题界面或未载入存档");
            Line("游戏版本", _s.GameVersion != "-", _s.GameVersion);
        }

        private void Browse()
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "选择游戏主程序",
                Filter = "可执行文件|*.exe",
                CheckFileExists = true
            };
            if (dlg.ShowDialog() == true)
            {
                _rootBox.Text = Path.GetDirectoryName(dlg.FileName);
                _s.GameRoot = _rootBox.Text;
                RootChanged?.Invoke(_s.GameRoot);
                UpdateState();
                RunDiagnosis();
            }
        }

        private void Install()
        {
            var payload = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "payload");
            if (!Directory.Exists(payload) && !string.IsNullOrEmpty(_s.GameRoot))
            {
                var alt = Path.Combine(_s.GameRoot, "payload");
                if (Directory.Exists(alt)) payload = alt;
            }
            bool running = SaveStore.GameRunning();
            if (running) { Toast("请先退出游戏再安装：插件 dll 正被占用", false); return; }
            // 160+ 个文件、8MB 左右，放后台线程，避免窗口「未响应」
            Toast("正在安装组件…", true);
            string payloadDir = payload;
            System.Threading.Tasks.Task.Run(() =>
            {
                string msg;
                bool ok = _s.InstallBridge(payloadDir, out msg);
                if (ok) { try { _s.Attach(); } catch { } }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    Toast(msg, ok);
                    RunDiagnosis();
                }));
            });
        }

        private ListBox _backupBox;
        private List<BackupInfo> _backups = new List<BackupInfo>();

        private void Backup()
        {
            string err;
            var info = Backups.Create(out err);
            if (info == null) { Toast("备份失败：" + err, false); return; }
            Toast($"已备份 {info.Files} 个文件（{info.SizeText}）", true);
            LoadBackups();
        }

        private void LoadBackups()
        {
            _backups = Backups.List();
            _backupBox.ItemsSource = _backups;
            if (_backups.Count == 0)
                Toast("还没有备份记录", false);
        }

        private void RestoreSelected()
        {
            if (_backupBox.SelectedIndex < 0 || _backupBox.SelectedIndex >= _backups.Count)
            {
                Toast("请先在列表中选择一个备份", false);
                return;
            }
            var b = _backups[_backupBox.SelectedIndex];
            if (SaveStore.GameRunning())
            {
                Toast("请先退出游戏再回滚存档：游戏运行时会用内存里的存档把你的写入覆盖回去", false);
                return;
            }
            var r = MessageBox.Show($"确定把存档回滚到 {b.Label}？\n当前存档会被覆盖。", "确认回滚",
                MessageBoxButton.OKCancel, MessageBoxImage.Warning);
            if (r != MessageBoxResult.OK) return;
            string err;
            bool ok = Backups.Restore(b, out err);
            Toast(ok ? "已回滚到 " + b.Label : "回滚失败：" + err, ok);
        }

        private void UpdateState()
        {
            _stateText.Text = $"状态：{_s.Status}   {_s.SubStatus}";
        }


        public override void OnShow()
        {
            _rootBox.Text = _s.GameRoot ?? "";
            SyncLiveUi();
            UpdateState();
            RunDiagnosis();
        }

        /// <summary>把开关状态同步成真实配置（配置对象在构造后才注入）。</summary>
        private void SyncLiveUi()
        {
            if (Cfg == null) return;
            _swLive?.SetSilent(Cfg.LiveSync);
            _swAuto?.SetSilent(Cfg.AutoAttach);
            _swHidden?.SetSilent(Cfg.PollWhileHidden);
            if (_intText != null) _intText.Text = "当前 " + Cfg.PollMs + "ms";
        }

        private static void SwitchRow(StackPanel host, string title, string desc, bool initialOn, out Switch sw, Action<bool> onChange)
        {
            var g = new Grid { Margin = new Thickness(0, 10, 0, 0) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var t = new StackPanel();
            t.Children.Add(Ui.Text(title, 12.5, "B.Text"));
            var d = Ui.Text(desc, 11, "B.Muted");
            d.Margin = new Thickness(0, 2, 0, 0);
            d.TextWrapping = TextWrapping.Wrap;
            t.Children.Add(d);
            g.Children.Add(t);
            var s = new Switch(initialOn, onChange, 38, 20, title);
            Grid.SetColumn(s, 1);
            g.Children.Add(s);
            host.Children.Add(g);
            sw = s;
        }
    }
}
