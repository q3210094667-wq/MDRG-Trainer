using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MdrgTrainer
{
    // =====================================================================
    public sealed class StoryPage : PageBase
    {
        private readonly StackPanel _rows = new StackPanel();
        private readonly List<SaveStore.FlagEntry> _all = new List<SaveStore.FlagEntry>();
        private TextBlock _stageText, _timeText, _count, _hint;
        private TextBox _search, _addKey;

        public StoryPage(GameSession s) : base(s) { Build(); }

        private void Build()
        {
            var head = new StackPanel();
            head.Children.Add(Ui.Text("剧情与标记", 22, "B.Text", true));
            var sub = Ui.Text("阶段 / 时间需要进入游戏后才能改；剧情标记直接读写存档 save.mdrg，随时可增删改", 12, "B.Muted");
            sub.Margin = new Thickness(0, 6, 0, 0);
            head.Children.Add(sub);
            Root.Children.Add(head);
            Root.Children.Add(new Border { Height = 14 });

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var stageCard = new StackPanel();
            stageCard.Children.Add(Ui.Text("主线阶段", 13.5, "B.Text", true));
            _stageText = Ui.Text("—", 32, "B.Pink", true, "F.Mono");
            _stageText.Margin = new Thickness(0, 6, 0, 8);
            stageCard.Children.Add(_stageText);
            var warn = Ui.Text("阶段推进不可逆：跳过后部分事件判定可能失效（需在游戏内）", 11, "B.Warn");
            warn.TextWrapping = TextWrapping.Wrap;
            stageCard.Children.Add(warn);
            var stageBox = new TextBox { Style = (Style)Application.Current.Resources["In.Text"], Text = "1", Width = 80 };
            var stageSet = Ui.Button("设定", (s2, e) => WriteThen("stage", stageBox.Text, "阶段已设为 "), true, 12);
            var stageRow = Ui.HStack(8, stageBox, stageSet);
            stageRow.Margin = new Thickness(0, 12, 0, 0);
            stageCard.Children.Add(stageRow);
            var sc = Ui.Card(stageCard);
            grid.Children.Add(sc);

            var timeCard = new StackPanel();
            timeCard.Children.Add(Ui.Text("游戏时间", 13.5, "B.Text", true));
            _timeText = Ui.Text("—", 20, "B.Cyan", true, "F.Mono");
            _timeText.Margin = new Thickness(0, 8, 0, 8);
            timeCard.Children.Add(_timeText);
            var timeBox = new TextBox { Style = (Style)Application.Current.Resources["In.Text"], Text = "0", Width = 100 };
            var timeSet = Ui.Button("设为", (s2, e) => WriteThen("time", timeBox.Text, "时间已设为 "), true, 12);
            timeCard.Children.Add(Ui.HStack(8, timeBox, timeSet));
            var jump = Ui.HStack(8,
                Ui.Button("次日 08:00", (s2, e) => Shift(1440 - (long)(S.Num("time") % 1440) + 480)),
                Ui.Button("+6 小时", (s2, e) => Shift(360)));
            jump.Margin = new Thickness(0, 10, 0, 0);
            timeCard.Children.Add(jump);
            var tc = Ui.Card(timeCard);
            tc.Margin = new Thickness(14, 0, 0, 0);
            Grid.SetColumn(tc, 2);
            grid.Children.Add(tc);

            Root.Children.Add(grid);
            Root.Children.Add(new Border { Height = 14 });

            var card = new StackPanel();
            var h = new StackPanel { Orientation = Orientation.Horizontal };
            h.Children.Add(Ui.Text("剧情标记（存档 flags）", 13.5, "B.Text", true));
            _count = Ui.Text("", 12, "B.Muted");
            _count.Margin = new Thickness(10, 0, 0, 0);
            h.Children.Add(_count);
            card.Children.Add(h);
            _hint = Ui.Text("", 11, "B.Muted");
            _hint.Margin = new Thickness(0, 6, 0, 8);
            _hint.TextWrapping = TextWrapping.Wrap;
            card.Children.Add(_hint);

            _search = new TextBox { Style = (Style)Application.Current.Resources["In.Text"], Width = 200 };
            _search.TextChanged += (s2, e) => Render();
            _search.ToolTip = "按标记名筛选，支持下划线不敏感匹配";
            var searchLabel = Ui.Text("搜索", 11.5, "B.Muted");
            searchLabel.VerticalAlignment = VerticalAlignment.Center;
            var searchRow = Ui.HStack(8, searchLabel, _search, Ui.Button("刷新", (s2, e) => LoadAll()));
            card.Children.Add(searchRow);

            _addKey = new TextBox { Style = (Style)Application.Current.Resources["In.Text"], Width = 200 };
            _addKey.ToolTip = "填游戏内部标记名（如 shower、met_lucy），不确定就先去游戏里触发一次再回来照抄";
            var addLabel = Ui.Text("新标记", 11.5, "B.Muted");
            addLabel.VerticalAlignment = VerticalAlignment.Center;
            var addRow = Ui.HStack(8, addLabel, _addKey,
                Ui.Button("添加标记", (s2, e) => AddFlag(_addKey.Text), true),
                Ui.Button("清空全部", (s2, e) => ClearAll()));
            addRow.Margin = new Thickness(0, 8, 0, 0);
            card.Children.Add(addRow);

            var scroll = new ScrollViewer
            {
                MaxHeight = 340,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = _rows
            };
            scroll.Margin = new Thickness(0, 10, 0, 0);
            card.Children.Add(scroll);

            Root.Children.Add(Ui.Card(card));
        }

        private void Shift(long minutes)
        {
            if (S.GvPtr == 0) { ToastRelay?.Invoke("请先进入游戏再改时间", false); return; }
            long t = (long)S.Num("time") + minutes;
            if (t < 0) t = 0;
            WriteThen("time", t.ToString(), "时间已跳到 ");
        }

        /// <summary>
        /// 写 GameVariables 的数值字段：请求走后台线程（一次往返可能几十毫秒，UI 线程不能等），
        /// 写完顺手补一帧，再回到 UI 线程刷新显示。
        /// </summary>
        private void WriteThen(string field, string value, string okPrefix)
        {
            if (!S.InGame || S.GvPtr == 0) { ToastRelay?.Invoke("请先进入游戏再改数值", false); return; }
            long gv = S.GvPtr;
            string v = value ?? "";
            string f = field;
            System.Threading.Tasks.Task.Run(() =>
            {
                string now;
                bool ok = S.Write("GameVariables", gv, f, v, out now);
                if (ok) { try { S.Poll(); } catch { } }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (ok) { Tick(); ToastRelay?.Invoke(okPrefix + now, true); }
                    else ToastRelay?.Invoke("写入失败：" + S.Bridge.LastError, false);
                }));
            });
        }

        public override void OnShow() { LoadAll(); Tick(); }

        public override void Tick()
        {
            if (S.GvPtr == 0 || _stageText == null) return;
            try
            {
                _stageText.Text = ((long)S.Num("stage")).ToString();
                long t = (long)S.Num("time");
                long day = t / 1440 + 1, hh = t % 1440 / 60, mm = t % 60;
                _timeText.Text = "第 " + day + " 天  " + hh.ToString("00") + ":" + mm.ToString("00");
            }
            catch { }
        }

        private void LoadAll()
        {
            string err;
            var list = SaveStore.ReadFlags(out err);
            _all.Clear();
            _all.AddRange(list);
            _hint.Text = err ?? (SaveStore.GameRunning()
                ? "游戏正在运行：改动会被自动保存覆盖，请先退出游戏再编辑"
                : "写入前自动备份到 Saves\\TrainerBackup（保留最近 10 份）；删除某条即取消该段剧情记忆");
            Render();
        }

        private void Render()
        {
            _rows.Children.Clear();
            string kw = (_search?.Text ?? "").Trim();
            var view = string.IsNullOrEmpty(kw)
                ? _all
                : _all.Where(x => x.Key.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            _count.Text = "共 " + _all.Count + " 条" + (view.Count != _all.Count ? "，筛选出 " + view.Count : "");

            foreach (var f in view)
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };

                var key = Ui.Text(f.Key, 12, "B.Text", false, "F.Mono");
                key.Width = 210;
                key.TextTrimming = TextTrimming.CharacterEllipsis;
                row.Children.Add(key);

                var cnt = Ui.Pill("x" + f.Count, f.Count > 0 ? "B.Violet" : "B.Line");
                cnt.Width = 56;
                cnt.Margin = new Thickness(0, 0, 8, 0);
                row.Children.Add(cnt);

                var t = Ui.Text(TimeText(f.Last), 11, "B.Muted");
                t.Width = 130;
                row.Children.Add(t);

                var plus = Ui.Button("+1", (s2, e) => Bump(f), false, 11);
                plus.Padding = new Thickness(10, 3, 10, 3);
                row.Children.Add(plus);

                var del = Ui.Button("删除", (s2, e) => Remove(f), false, 11);
                del.Padding = new Thickness(10, 3, 10, 3);
                del.Margin = new Thickness(6, 0, 0, 0);
                row.Children.Add(del);

                _rows.Children.Add(row);
            }

            if (view.Count == 0)
            {
                var empty = Ui.Text(_all.Count == 0 ? "存档里还没有剧情标记（新档通常只有 prologueseen）" : "没有匹配的标记", 12, "B.Muted");
                empty.Margin = new Thickness(0, 8, 0, 0);
                _rows.Children.Add(empty);
            }
        }

        private static string TimeText(long ticks)
        {
            if (ticks <= 0) return "—";
            try { return new DateTime(ticks).ToString("yyyy-MM-dd HH:mm"); }
            catch { return ticks.ToString(); }
        }

        private bool Guard()
        {
            if (!SaveStore.GameRunning()) return false;
            ToastRelay?.Invoke("请先退出游戏：运行中改存档会被自动保存覆盖", false);
            return true;
        }

        private void Commit(List<SaveStore.FlagEntry> list, string msg)
        {
            string err;
            if (SaveStore.WriteFlags(list, out err)) { ToastRelay?.Invoke(msg, true); LoadAll(); }
            else ToastRelay?.Invoke("写入失败：" + err, false);
        }

        private void Bump(SaveStore.FlagEntry f)
        {
            if (Guard()) return;
            var list = new List<SaveStore.FlagEntry>(_all);
            var t = list.FirstOrDefault(x => x.Key == f.Key);
            if (t == null) return;
            t.Count = t.Count + 1;
            t.Last = DateTime.Now.Ticks;
            Commit(list, f.Key + " 次数 -> " + t.Count);
        }

        private void Remove(SaveStore.FlagEntry f)
        {
            if (Guard()) return;
            var list = _all.Where(x => x.Key != f.Key).ToList();
            Commit(list, "已删除标记：" + f.Key);
        }

        private void AddFlag(string key)
        {
            key = (key ?? "").Trim();
            if (key.Length == 0) { ToastRelay?.Invoke("请输入标记名", false); return; }
            if (Guard()) return;
            var list = new List<SaveStore.FlagEntry>(_all);
            if (list.Any(x => x.Key == key)) { ToastRelay?.Invoke("该标记已存在", false); return; }
            long now = DateTime.Now.Ticks;
            list.Add(new SaveStore.FlagEntry { Key = key, First = now, Last = now, Count = 1 });
            Commit(list, "已添加标记：" + key);
            if (_addKey != null) _addKey.Text = "";
        }

        private void ClearAll()
        {
            if (Guard()) return;
            if (MessageBox.Show("确认清空全部 " + _all.Count + " 条剧情标记？\n（游戏可能因此认为你没走过任何剧情）", "确认",
                    MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            Commit(new List<SaveStore.FlagEntry>(), "已清空全部标记");
        }
    }

    // =====================================================================
    // 存档级成就读写：直接改 save.mdrg 的 achievements.values（游戏原生格式，零崩溃风险）
    internal static class SaveStore
    {
        public static string Dir
        {
            get
            {
                return System.IO.Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                    "AppData", "LocalLow", "IncontinentCell", "My Dystopian Robot Girlfriend", "Saves");
            }
        }

        public static string FilePath => System.IO.Path.Combine(Dir, "save.mdrg");

        public static string BackupDir => System.IO.Path.Combine(Dir, "TrainerBackup");

        /// <summary>
        /// 游戏是否真的在跑。必须排除 0MB 的僵尸进程（本机实测会残留十几个 0MB 同名进程，
        /// 用 GetProcessesByName().Length 判断会永远返回 true，导致存档永远写不进去）。
        /// </summary>
        public static bool GameRunning()
        {
            return GameSession.GameProcessIds().Count > 0;
        }

        /// <summary>写文件前把当前存档复制到 Saves\TrainerBackup，最多保留 10 份。</summary>
        private static void Backup()
        {
            try
            {
                if (!System.IO.File.Exists(FilePath)) return;
                System.IO.Directory.CreateDirectory(BackupDir);
                var name = "save_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".mdrg";
                var dst = System.IO.Path.Combine(BackupDir, name);
                System.IO.File.Copy(FilePath, dst, true);
                var olds = System.IO.Directory.GetFiles(BackupDir, "save_*.mdrg");
                if (olds.Length > 10)
                {
                    Array.Sort(olds, StringComparer.Ordinal);
                    for (int i = 0; i < olds.Length - 10; i++)
                    {
                        try { System.IO.File.Delete(olds[i]); } catch { }
                    }
                }
            }
            catch { }
        }

        /// <summary>先写临时文件再替换，避免写一半断电把存档写坏。</summary>
        private static void SafeWrite(string json)
        {
            var tmp = FilePath + ".tmp";
            // UTF-8 无 BOM：游戏侧按字节读，带 BOM 会让首字段解析失败
            System.IO.File.WriteAllText(tmp, json, new System.Text.UTF8Encoding(false));
            try
            {
                System.IO.File.Replace(tmp, FilePath, null, true);
            }
            catch
            {
                System.IO.File.Copy(tmp, FilePath, true);
                try { System.IO.File.Delete(tmp); } catch { }
            }
        }

        /// <summary>存档是游戏自己的压缩串，里面全是 base64，必须原样输出，不能把 + / &amp; 转义成 \uXXXX。</summary>
        internal static readonly System.Text.Json.JsonSerializerOptions JsonOpt = new System.Text.Json.JsonSerializerOptions
        {
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            WriteIndented = false,
            // SingleFile/裁剪环境下必须显式给解析器，否则 ToJsonString 会抛
            // "must specify a TypeInfoResolver setting before being marked as read-only"
            TypeInfoResolver = new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver()
        };

        /// <summary>宽松取整数：数字/数字字符串都接受，其它一律 0（避免一处脏数据抛异常导致整页空白）。</summary>
        private static long AsLong(JsonNode n)
        {
            if (n is JsonValue v)
            {
                if (v.TryGetValue<long>(out var l)) return l;
                if (v.TryGetValue<double>(out var d)) return (long)d;
                if (v.TryGetValue<string>(out var s) && long.TryParse(s, out var p)) return p;
            }
            return 0;
        }

        public static HashSet<string> ReadIds(out string err)
        {
            err = null;
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (!System.IO.File.Exists(FilePath)) { err = "未找到存档文件：" + FilePath; return set; }
                var root = JsonNode.Parse(System.IO.File.ReadAllText(FilePath)) as JsonObject;
                if (root?["achievements"]?["values"] is JsonArray arr)
                {
                    foreach (var n in arr)
                    {
                        // 存档里混进数字/对象时 GetValue<string>() 会抛，整页成就直接读不出来
                        string v = null;
                        if (n is JsonValue jv) jv.TryGetValue<string>(out v);
                        if (!string.IsNullOrEmpty(v)) set.Add(v);
                    }
                }
            }
            catch (Exception ex) { err = ex.Message; }
            return set;
        }

        public static bool WriteIds(IEnumerable<string> ids, out string err)
        {
            err = null;
            try
            {
                if (!System.IO.File.Exists(FilePath)) { err = "未找到存档文件：" + FilePath; return false; }
                var root = JsonNode.Parse(System.IO.File.ReadAllText(FilePath)) as JsonObject;
                if (root == null) { err = "存档内容不是有效 JSON"; return false; }
                var list = new JsonArray();
                foreach (var id in ids) list.Add(id);
                if (root["achievements"] is JsonObject ach) ach["values"] = list;
                else root["achievements"] = new JsonObject { ["values"] = list };
                Backup();
                SafeWrite(root.ToJsonString(SaveStore.JsonOpt));
                return true;
            }
            catch (Exception ex) { err = ex.Message; return false; }
        }

        public sealed class FlagEntry
        {
            public string Key;
            public long First;
            public long Last;
            public int Count;
        }

        public static List<FlagEntry> ReadFlags(out string err)
        {
            err = null;
            var list = new List<FlagEntry>();
            try
            {
                if (!System.IO.File.Exists(FilePath)) { err = "未找到存档文件：" + FilePath; return list; }
                var root = JsonNode.Parse(System.IO.File.ReadAllText(FilePath)) as JsonObject;
                var flags = root?["flags"] as JsonObject;
                if (flags?["keys"] is JsonArray keys && flags?["values"] is JsonArray vals)
                {
                    for (int i = 0; i < keys.Count; i++)
                    {
                        string k = null;
                        if (keys[i] is JsonValue kj) kj.TryGetValue<string>(out k);
                        if (string.IsNullOrEmpty(k)) continue;
                        var fe = new FlagEntry { Key = k };
                        if (i < vals.Count && vals[i] is JsonObject vo)
                        {
                            fe.First = AsLong(vo["f"]);
                            fe.Last = AsLong(vo["l"]);
                            fe.Count = (int)AsLong(vo["c"]);
                        }
                        list.Add(fe);
                    }
                }
            }
            catch (Exception ex) { err = ex.Message; }
            return list;
        }

        public static bool WriteFlags(List<FlagEntry> flags, out string err)
        {
            err = null;
            try
            {
                if (!System.IO.File.Exists(FilePath)) { err = "未找到存档文件：" + FilePath; return false; }
                var root = JsonNode.Parse(System.IO.File.ReadAllText(FilePath)) as JsonObject;
                if (root == null) { err = "存档内容不是有效 JSON"; return false; }
                var keys = new JsonArray();
                var vals = new JsonArray();
                foreach (var f in flags)
                {
                    keys.Add(f.Key);
                    vals.Add(new JsonObject { ["f"] = f.First, ["l"] = f.Last, ["c"] = f.Count });
                }
                root["flags"] = new JsonObject { ["keys"] = keys, ["values"] = vals };
                Backup();
                SafeWrite(root.ToJsonString(SaveStore.JsonOpt));
                return true;
            }
            catch (Exception ex) { err = ex.Message; return false; }
        }
    }

    public sealed class AchievementsPage : PageBase
    {
        private sealed class Item
        {
            public readonly string Id;
            public readonly string Cn;
            public readonly string En;
            public readonly int Kind;
            public Item(string id, string cn, string en, int kind) { Id = id; Cn = cn; En = en; Kind = kind; }
        }

        /// <summary>全部成就 id（去重后），供其它页面做批量解锁。</summary>
        public static List<string> AllIds()
        {
            return Catalog.Select(x => x.Id).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        private static readonly Item[] Catalog = new Item[]
        {
            new Item("ending-ballsexploded", "果汁过量", "Too much juice...", 0),
            new Item("ending-goodEnd1", "把机器人卖掉", "Selling your bot", 0),
            new Item("ending-badEnd1", "终止租约", "Termination of tenancy", 0),
            new Item("ending-badEnd2", "失败", "Failure...", 0),
            new Item("ending-badEnd3", "懦夫", "Coward...", 0),
            new Item("ending-badEnd4.1", "终止租约v2：流浪", "Termination of tenancy v2: hobo", 0),
            new Item("ending-badEnd4.2", "终止租约v2：谋杀", "Termination of tenancy v2: murder", 0),
            new Item("ending-healthEnd", "饥饿", "Starvation", 0),
            new Item("ending-fedEnd", "被抓", "Got caught...", 0),
            new Item("ending-schizoEnd", "我没疯", "I'm not crazy...", 0),
            new Item("ending-genericSchizoEnd", "墙君", "Wall-kun", 0),
            new Item("ending-KilledByADirtyCop1", "别信警察", "Never trust the cops...", 0),
            new Item("ending-KilledByADirtyCop2", "又被警察杀了", "Never trust the cops... AGAIN", 0),
            new Item("ending-theyKnowOblivious", "他们知道（无知）", "They know... (oblivious)", 0),
            new Item("ending-theyKnow", "他们知道", "They know...", 0),
            new Item("ending-unluckyEncounterWithLead", "不幸中弹", "Unlucky encounter with lead", 0),
            new Item("ending-itWasntSupposedToEndLikeThis", "不该这样结束", "It wasn't supposed to end like this...", 0),
            new Item("ending-friendsTillTheVeryEnd", "至死是朋友", "At least, to the end, we were friends...", 0),
            new Item("ending-victimOfARevolution", "革命的牺牲品", "Victim of a revolution", 0),
            new Item("ending-grenade", "手雷失手", "Unlucky catch...", 0),
            new Item("ending-revengeOfTheHomeless", "流浪汉的复仇", "Revenge of the homeless", 0),
            new Item("ending-revengeOfTheHomelessBeforeTheFlight", "逃亡前的复仇", "Revenge of the homeless before the flight", 0),
            new Item("ending-veryBadTrip", "糟糕的旅程", "Very bad trip", 0),
            new Item("ending-islandAnnalie", "天堂岛：Annalie", "Paradisium... with Annalie", 1),
            new Item("ending-islandLandlord", "天堂岛：房东", "Paradisium... with Landlord", 1),
            new Item("ending-islandLandlordEveryone", "天堂岛：所有人", "Paradisium... with Everyone", 1),
            new Item("church-endSpotkanie2B", "无知结局", "The oblivious ending", 2),
            new Item("church-endTheWorstEnd", "最坏结局", "The worst ending", 2),
            new Item("church-endIdontknow", "真结局", "The true ending", 2),
            new Item("church-endJustGoThereGood", "教堂好结局", "The happy ending", 2),
            new Item("church-endJustGoThereBad", "不够好的结局", "The not good enough ending", 2),
            new Item("bigdaddyhurtSecretEpilogue", "秘密尾声", "Secret bigdaddyhurt epilogue", 3),
            new Item("badTripSavedByMelissa", "Melissa 相救", "Bad trip saved by Melissa", 3),
            new Item("lastTripMetDad", "钓鱼遇见父亲", "Met d** during the fishing trip", 3),
            new Item("defeatedBotInFishingDuel", "钓鱼决斗获胜", "Defeated bot in fishing duel", 3),
            new Item("helpedAnnalieDuringRiots", "暴乱中帮 Annalie", "Helped Annalie during the riots", 3),
            new Item("helpedPristbotDuringRiots", "暴乱中帮牧师", "Helped Priestbot during the riots", 3),
            new Item("melissaFriendsDead", "Melissa 结局 1", "Melissa ending 1", 3),
            new Item("melissaFriendsLeaves", "Melissa 结局 2", "Melissa ending 2", 3),
            new Item("melissaDestory", "Melissa 结局 3", "Melissa ending 3", 3),
            new Item("melissaLeave", "Melissa 结局 4", "Melissa ending 4", 3),
            new Item("shower", "淋浴场景", "Try the shower scene", 3),
            new Item("sleepingTogether", "一起睡", "Try sleeping together", 3),
            new Item("runway-Landlord", "跑道：房东", "See landlord on the runway", 3),
            new Item("runway-Shanice", "跑道：Shanice", "See Shanice on the runway", 3),
            new Item("runway-Fisher", "跑道：渔夫", "See fisher on the runway", 3),
            new Item("save-edited", "改档 / 作弊", "Edit your save or cheat the game!", 4),
        };

        private static readonly string[] KindNames = { "主线结局", "天堂岛", "教堂", "支线", "作弊" };

        private readonly WrapPanel _wrap = new WrapPanel();
        private readonly HashSet<string> _unlocked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private TextBlock _progress;
        private TextBlock _hint;

        public AchievementsPage(GameSession s) : base(s) { Build(); }

        private void Build()
        {
            var head = new Grid();
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var l = new StackPanel();
            l.Children.Add(Ui.Text("结局与成就", 22, "B.Text", true));
            var sub = Ui.Text("47 个游戏成就（每个 id 唯一）。此处直接写入存档的 achievements 列表，绕过会崩溃的运行时注入接口", 12, "B.Muted");
            sub.Margin = new Thickness(0, 6, 0, 0);
            l.Children.Add(sub);
            _progress = Ui.Text("", 12, "B.Text", true);
            _progress.Margin = new Thickness(0, 8, 0, 0);
            l.Children.Add(_progress);
            _hint = Ui.Text("", 11, "B.Muted");
            _hint.Margin = new Thickness(0, 4, 0, 0);
            l.Children.Add(_hint);
            head.Children.Add(l);

            var btns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            btns.Children.Add(Ui.Button("刷新", (s, e) => Refresh()));
            var all = Ui.Button("全部解锁", (s, e) => SetAll(true), true);
            all.Margin = new Thickness(8, 0, 0, 0);
            btns.Children.Add(all);
            var none = Ui.Button("全部取消", (s, e) => SetAll(false));
            none.Margin = new Thickness(8, 0, 0, 0);
            btns.Children.Add(none);
            Grid.SetColumn(btns, 1);
            head.Children.Add(btns);

            Root.Children.Add(head);
            Root.Children.Add(new Border { Height = 14 });
            var scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = _wrap
            };
            Root.Children.Add(scroll);
        }

        public override void OnShow() { Refresh(); }

        private void Refresh()
        {
            string err;
            var ids = SaveStore.ReadIds(out err);
            _unlocked.Clear();
            foreach (var id in ids) _unlocked.Add(id);

            _wrap.Children.Clear();
            foreach (var it in Catalog) _wrap.Children.Add(Card(it));

            if (err != null)
            {
                _progress.Text = "读取存档失败";
                _hint.Text = err;
                return;
            }
            // 只统计目录内的成就，避免存档里存在目录外 id 时出现"已解锁 50 / 47"
            int hit = Catalog.Count(x => _unlocked.Contains(x.Id));
            _progress.Text = $"已解锁 {hit} / {Catalog.Length}";
            _hint.Text = SaveStore.GameRunning()
                ? "游戏正在运行：运行时改存档会被它的自动保存覆盖，请先退出游戏再勾选"
                : "改动直接写入 save.mdrg（每次写入前备份到 Saves\\TrainerBackup，保留最近 10 份），启动游戏即为解锁状态";
        }

        private UIElement Card(Item it)
        {
            bool on = _unlocked.Contains(it.Id);
            var sp = new StackPanel();

            var top = new StackPanel { Orientation = Orientation.Horizontal };
            top.Children.Add(Ui.Dot(on ? "B.Ok" : "B.Line", 7));
            var cn = Ui.Text(it.Cn, 13, on ? "B.Text" : "B.Muted", true);
            cn.Margin = new Thickness(7, 0, 0, 0);
            top.Children.Add(cn);
            sp.Children.Add(top);

            var en = Ui.Text(it.En, 10.5, "B.Muted");
            en.Margin = new Thickness(14, 3, 0, 0);
            en.MaxWidth = 214;
            en.TextTrimming = TextTrimming.CharacterEllipsis;
            sp.Children.Add(en);

            var kind = Ui.Text(KindNames[it.Kind] + " · " + it.Id, 9.5, "B.Muted", false, "F.Mono");
            kind.Margin = new Thickness(14, 4, 0, 0);
            kind.MaxWidth = 214;
            kind.TextTrimming = TextTrimming.CharacterEllipsis;
            sp.Children.Add(kind);

            var bot = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(14, 8, 0, 0) };
            if (on) bot.Children.Add(Ui.Pill("已解锁", "B.Ok"));
            var b = Ui.Button(on ? "取消" : "解锁", (s, e) => Toggle(it, !on), !on, 11);
            b.Padding = new Thickness(12, 4, 12, 4);
            b.Margin = new Thickness(on ? 8 : 0, 0, 0, 0);
            bot.Children.Add(b);
            sp.Children.Add(bot);

            var card = Ui.Card(sp, 12, 8);
            card.Width = 252;
            card.Margin = new Thickness(0, 0, 10, 10);
            card.BorderBrush = new SolidColorBrush(on
                ? Color.FromArgb(0x66, 0x39, 0xE5, 0xA3)
                : Color.FromRgb(0x2E, 0x1B, 0x48));
            return card;
        }

        private bool GuardRunning()
        {
            if (!SaveStore.GameRunning()) return false;
            ToastRelay?.Invoke("请先退出游戏：运行中改存档会被自动保存覆盖", false);
            return true;
        }

        private void Toggle(Item it, bool on)
        {
            if (GuardRunning()) return;
            string err;
            var set = SaveStore.ReadIds(out err);
            if (on) set.Add(it.Id); else set.Remove(it.Id);
            if (SaveStore.WriteIds(set, out err)) ToastRelay?.Invoke((on ? "已解锁：" : "已取消：") + it.Cn, true);
            else ToastRelay?.Invoke("写入失败：" + err, false);
            Refresh();
        }

        private void SetAll(bool on)
        {
            if (GuardRunning()) return;
            string err;
            var existing = SaveStore.ReadIds(out err);
            if (err != null) { ToastRelay?.Invoke("读取存档失败：" + err, false); return; }
            // 以存档里已有的 id 为基底，Catalog 之外的成就（新版本/DLC 加的）不能被静默抹掉
            var set = new HashSet<string>(existing, StringComparer.OrdinalIgnoreCase);
            if (on) foreach (var it in Catalog) set.Add(it.Id);
            else foreach (var it in Catalog) set.Remove(it.Id);
            if (SaveStore.WriteIds(set, out err))
                ToastRelay?.Invoke(on ? $"已解锁全部 {Catalog.Length} 项，启动游戏即生效" : "已清空本目录内的成就", true);
            else ToastRelay?.Invoke("写入失败：" + err, false);
            Refresh();
        }
    }
}
