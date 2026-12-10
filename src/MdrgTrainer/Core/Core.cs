using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace MdrgTrainer
{
    /// <summary>Line-delimited JSON client for the in-game bridge plugin.</summary>
    public sealed class BridgeClient : IDisposable
    {
        public const int BridgePort = 49517;
        private System.Net.Sockets.TcpClient _tcp;
        private StreamWriter _w;
        private StreamReader _r;
        private int _id;
        private readonly object _lock = new object();
        private volatile bool _alive;

        /// <summary>
        /// TcpClient.Connected 只是"上次 IO 的结果"，对端异常关闭后仍可能是 true。
        /// 这里改成主动探测：Poll 报告可读但可用字节为 0，说明对端已关闭。
        /// </summary>
        public bool IsConnected
        {
            get
            {
                if (!_alive) return false;
                var t = _tcp;
                if (t == null) return false;
                try
                {
                    var sock = t.Client;
                    if (sock == null) return false;
                    if (sock.Poll(0, System.Net.Sockets.SelectMode.SelectRead) && sock.Available == 0) return false;
                    return true;
                }
                catch { return false; }
            }
        }
        public string LastError { get; private set; }

        public bool Connect(int timeoutMs = 700, int pid = 0)
        {
            lock (_lock)          // 后台自动接管与 UI 请求可能同时进来，连接过程必须串行
            {
                Dispose();
                try
                {
                    var t = new System.Net.Sockets.TcpClient();
                    t.NoDelay = true;
                    var task = t.ConnectAsync("127.0.0.1", BridgePort);
                    if (!task.Wait(timeoutMs)) { t.Close(); LastError = "连接超时"; return false; }
                    _tcp = t;
                    var st = t.GetStream();
                    _w = new StreamWriter(st, new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
                    _r = new StreamReader(st, new UTF8Encoding(false));
                    _alive = true;
                    return true;
                }
                catch (Exception ex)
                {
                    LastError = ex.InnerException?.Message ?? ex.Message;
                    Dispose();
                    return false;
                }
            }
        }

        public JsonNode Request(string cmd, JsonObject args = null, int timeoutMs = 6000)
        {
            lock (_lock)
            {
                if (_tcp == null || !_alive) { LastError = "未连接"; return null; }
                int id = ++_id;
                var req = new JsonObject { ["id"] = id, ["cmd"] = cmd, ["args"] = args ?? new JsonObject() };
                string line = req.ToJsonString();
                JsonNode result = null;
                bool okResp = false;
                var sw = System.Diagnostics.Stopwatch.StartNew();
                try
                {
                    var task = Task.Run(() =>
                    {
                        _w.WriteLine(line);
                        return _r.ReadLine();
                    });
                    if (!task.Wait(timeoutMs))
                    {
                        LastError = "请求超时";
                        Dispose();
                        // 超时的任务可能还阻塞在 ReadLine 上，异常必须被观察，否则会污染后续响应/进程退出时报错
                        task.ContinueWith(t => { var _ = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
                        return null;
                    }
                    string resp = task.Result;
                    if (resp == null) { LastError = "连接已断开"; Dispose(); return null; }
                    var node = JsonNode.Parse(resp);
                    if (node is JsonObject obj && obj["ok"]?.GetValue<bool>() == true)
                    {
                        // data 为 JSON null 是合法结果（空引用字段），不能当失败；
                        // 否则日志里会刷出大量“失败：”空消息，容易被误判成桥接故障。
                        okResp = true;
                        result = obj["data"];
                    }
                    else
                        LastError = node?["error"]?.GetValue<string>() ?? "未知错误";
                }
                catch (Exception ex)
                {
                    LastError = ex.Message;
                    Dispose();
                }
                AppLog.Trace(cmd, sw.ElapsedMilliseconds, okResp, okResp ? null : LastError);
                return result;
            }
        }

        public void Dispose()
        {
            lock (_lock)
            {
                _alive = false;
                try { _r?.Dispose(); } catch { }
                try { _w?.Dispose(); } catch { }
                try { _tcp?.Close(); } catch { }
                _r = null; _w = null; _tcp = null;
            }
        }
    }

    public sealed class StatDef
    {
        public string Field;
        public string Label;
        public string Group;
        public string Kind = "float";     // int | float | bool | string
        public double Min, Max = 100, Step = 1;
        public string Note;
        public int Risk;                  // 0 normal, 1 caution, 2 risky
        public string Unit;

        public StatDef(string field, string label, string group, string kind, double min, double max, double step = 1, string note = null, int risk = 0, string unit = null)
        {
            Field = field; Label = label; Group = group; Kind = kind; Min = min; Max = max; Step = step; Note = note; Risk = risk; Unit = unit;
        }
    }

    public sealed class GameSession
    {
        public BridgeClient Bridge { get; } = new BridgeClient();
        public string GameRoot;
        public string GameVersion = "-";
        public string ProductName = "-";
        public int Pid;
        public bool Connected => Bridge.IsConnected;
        public bool InGame => GvPtr != 0;

        public long GameScriptPtr;
        public long GvPtr;
        public long SaveSingletonPtr;
        public long SaveContainerPtr;
        public long AchievementsPtr;
        public long ItemsPtr;

        private DateTime _pidCheckAt = DateTime.MinValue;
        private DateTime _lastResolve = DateTime.MinValue;

        /// <summary>把所有指针清零（游戏重启/退出时必须调用，防止拿野指针去读）。</summary>
        public void ResetPointers()
        {
            GameScriptPtr = 0; GvPtr = 0; SaveSingletonPtr = 0;
            SaveContainerPtr = 0; AchievementsPtr = 0; ItemsPtr = 0;
            Snapshot = new JsonObject();
            // 这里在后台轮询线程上执行，而界面可能正在枚举成就列表：
            // 直接 Clear() 会让 UI 抛"集合已修改"，所以整体换一个新列表，旧列表交给 UI 慢慢读。
            Achievements = new List<AchievementInfo>();
        }

        /// <summary>最近一次快照。只在后台轮询线程整体替换引用，界面线程只读，避免读到半份数据。</summary>
        public volatile JsonObject Snapshot = new JsonObject();
        public string Status = "未连接";
        public string SubStatus = "";
        public DateTime LastPoll = DateTime.MinValue;
        public bool PollOk;

        public List<StatDef> Stats { get; set; } = Defaults.Stats();
        public List<AchievementInfo> Achievements { get; private set; } = new List<AchievementInfo>();

        public static readonly string[] ExeNames = { "My Dystopian Robot Girlfriend.exe" };

        // ---------------- discovery / attach ----------------
        public static string GuessGameRoot()
        {
            var candidates = new List<string>();
            try
            {
                string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                candidates.Add(Path.Combine(desktop, "factorial-omega-win-64"));
                foreach (var d in Directory.GetDirectories(desktop))
                    if (d.IndexOf("dystopian", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        d.IndexOf("factorial", StringComparison.OrdinalIgnoreCase) >= 0)
                        candidates.Add(d);
            }
            catch { }
            try
            {
                foreach (var drv in new[] { "C", "D", "E", "F" })
                {
                    candidates.Add($"{drv}:\\factorial-omega-win-64");
                    candidates.Add($"{drv}:\\Games\\factorial-omega-win-64");
                    candidates.Add($"{drv}:\\game\\factorial-omega-win-64");
                }
            }
            catch { }
            foreach (var c in candidates)
            {
                if (LooksLikeGameRoot(c)) return c;
            }
            // fall back: running process path
            try
            {
                foreach (var p in System.Diagnostics.Process.GetProcessesByName("My Dystopian Robot Girlfriend"))
                {
                    var dir = Path.GetDirectoryName(p.MainModule?.FileName);
                    if (dir != null && LooksLikeGameRoot(dir)) return dir;
                }
            }
            catch { }
            return null;
        }

        public static bool LooksLikeGameRoot(string dir)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return false;
            foreach (var exe in ExeNames)
                if (File.Exists(Path.Combine(dir, exe))) return true;
            // 兜底：必须是 Unity 目录结构（exe + 同名 _Data + UnityPlayer.dll），随便一个 exe 不算
            if (!File.Exists(Path.Combine(dir, "UnityPlayer.dll"))) return false;
            try
            {
                foreach (var e in Directory.GetFiles(dir, "*.exe"))
                {
                    var dataDir = Path.Combine(dir, Path.GetFileNameWithoutExtension(e) + "_Data");
                    if (Directory.Exists(dataDir)) return true;
                }
            }
            catch { }
            return false;
        }

        /// <summary>
        /// 读游戏版本（0.97.12）。插件不再从通信线程调用 UnityEngine.Application，
        /// 这里直接从 _Data/globalgamemanagers 里取 bundleVersion（Unity 就在这里存）。
        /// </summary>
        public string ReadGameVersion()
        {
            try
            {
                if (string.IsNullOrEmpty(GameRoot)) return "-";
                foreach (var dataDir in Directory.GetDirectories(GameRoot, "*_Data"))
                {
                    var gg = Path.Combine(dataDir, "globalgamemanagers");
                    if (!File.Exists(gg)) continue;
                    using (var fs = File.OpenRead(gg))
                    {
                        int n = (int)Math.Min(fs.Length, 65536);
                        var buf = new byte[n];
                        int got = 0;
                        while (got < n)
                        {
                            int r = fs.Read(buf, got, n - got);
                            if (r <= 0) break;
                            got += r;
                        }
                        for (int i = 0; i + 6 < got; i++)
                        {
                            int len = buf[i];
                            if (len < 5 || len > 24) continue;
                            if (buf[i + 1] != 0 || buf[i + 2] != 0 || buf[i + 3] != 0) continue;
                            if (i + 4 + len > got) break;
                            bool okChar = true;
                            int dots = 0;
                            for (int k = 0; k < len; k++)
                            {
                                byte c = buf[i + 4 + k];
                                if (c == '.') { dots++; continue; }
                                if (c < '0' || c > '9') { okChar = false; break; }
                            }
                            // 必须形如 x.y.z，且长度前缀与实际长度一致（排除误命中）
                            if (!okChar || dots != 2) continue;
                            var ver = System.Text.Encoding.ASCII.GetString(buf, i + 4, len);
                            return ver;
                        }
                    }
                }
                // 退路：app.info 第三行
                foreach (var dataDir in Directory.GetDirectories(GameRoot, "*_Data"))
                {
                    var ai = Path.Combine(dataDir, "app.info");
                    if (!File.Exists(ai)) continue;
                    var lines = File.ReadAllLines(ai);
                    if (lines.Length >= 3 && !string.IsNullOrWhiteSpace(lines[2])) return lines[2].Trim();
                }
            }
            catch { }
            return "-";
        }

        /// <summary>读 app.info 第二行的产品名（拿不到就返回 null）。</summary>
        public string ReadProductName()
        {
            try
            {
                if (string.IsNullOrEmpty(GameRoot)) return null;
                foreach (var dataDir in Directory.GetDirectories(GameRoot, "*_Data"))
                {
                    var ai = Path.Combine(dataDir, "app.info");
                    if (!File.Exists(ai)) continue;
                    var lines = File.ReadAllLines(ai);
                    if (lines.Length >= 2 && !string.IsNullOrWhiteSpace(lines[1])) return lines[1].Trim();
                }
            }
            catch { }
            return null;
        }

        public bool BridgeInstalled()
        {
            if (string.IsNullOrEmpty(GameRoot)) return false;
            return File.Exists(Path.Combine(GameRoot, "BepInEx", "plugins", "MdrgBridge.dll"))
                && File.Exists(Path.Combine(GameRoot, "winhttp.dll"));
        }

        public bool InstallBridge(string payloadRoot, out string message)
        {
            message = "";
            if (string.IsNullOrEmpty(GameRoot) || !Directory.Exists(GameRoot))
            {
                message = "游戏目录无效";
                return false;
            }
            // 安装会往目录里写 winhttp.dll 和 BepInEx，必须确认这真是本作根目录，避免把别的文件夹写脏
            if (!LooksLikeGameRoot(GameRoot))
            {
                message = "这个目录看起来不是游戏根目录（没找到游戏 exe / UnityPlayer.dll），已停止安装";
                return false;
            }
            try
            {
                if (!Directory.Exists(payloadRoot))
                {
                    message = "内置组件缺失：" + payloadRoot;
                    return false;
                }
                if (!Directory.Exists(Path.Combine(payloadRoot, "BepInEx", "core")))
                {
                    message = "payload 不完整（缺少 BepInEx\\core），请重新解压整套修改器";
                    return false;
                }
                if (GameProcessRunning())
                {
                    message = "请先退出游戏再安装：插件 dll 正被占用";
                    return false;
                }
                // 目录里可能已有别人的 winhttp.dll（其他 BepInEx 残留），覆盖前先备份一份
                var wh = Path.Combine(GameRoot, "winhttp.dll");
                if (File.Exists(wh))
                {
                    try { File.Copy(wh, wh + ".bak_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"), true); } catch { }
                }
                int n = CopyDirCount(payloadRoot, GameRoot);
                var miss = new List<string>();
                if (!File.Exists(Path.Combine(GameRoot, "BepInEx", "plugins", "MdrgBridge.dll"))) miss.Add("BepInEx\\plugins\\MdrgBridge.dll");
                if (!File.Exists(Path.Combine(GameRoot, "BepInEx", "core", "BepInEx.Core.dll"))) miss.Add("BepInEx\\core\\BepInEx.Core.dll");
                if (!File.Exists(Path.Combine(GameRoot, "winhttp.dll"))) miss.Add("winhttp.dll");
                if (!File.Exists(Path.Combine(GameRoot, "doorstop_config.ini"))) miss.Add("doorstop_config.ini");
                if (miss.Count > 0)
                {
                    message = "复制完成但缺少关键文件：" + string.Join("、", miss) + "（可能被安全软件拦截），请加入白名单后重试";
                    return false;
                }
                message = "组件已安装（" + n + " 个文件），首次启动游戏约需 20~40 秒生成互操作程序集";
                return true;
            }
            catch (Exception ex)
            {
                message = "安装失败：" + ex.Message;
                return false;
            }
        }

        private static bool SameContent(string a, string b)
        {
            try
            {
                if (new FileInfo(a).Length != new FileInfo(b).Length) return false;
                using var ha = System.Security.Cryptography.SHA256.Create();
                using var hb = System.Security.Cryptography.SHA256.Create();
                byte[] fa, fb;
                using (var s = File.OpenRead(a)) fa = ha.ComputeHash(s);
                using (var s = File.OpenRead(b)) fb = hb.ComputeHash(s);
                if (fa.Length != fb.Length) return false;
                for (int i = 0; i < fa.Length; i++) if (fa[i] != fb[i]) return false;
                return true;
            }
            catch { return false; }
        }

        /// <summary>
        /// 游戏没在跑的时候，把内置 payload 里的桥接插件同步到游戏目录（版本不同才覆盖）。
        /// 这样用户升级修改器后不用手动点安装，插件也会跟着更新。
        /// </summary>
        public bool TrySyncPlugin(out string message)
        {
            message = null;
            try
            {
                if (string.IsNullOrEmpty(GameRoot) || !Directory.Exists(GameRoot)) return false;
                if (GameProcessRunning()) return false;

                var installed = Path.Combine(GameRoot, "BepInEx", "plugins", "MdrgBridge.dll");
                string src = null;
                foreach (var root in new[] { AppDomain.CurrentDomain.BaseDirectory, GameRoot })
                {
                    if (string.IsNullOrEmpty(root)) continue;
                    var p = Path.Combine(root, "payload", "BepInEx", "plugins", "MdrgBridge.dll");
                    if (File.Exists(p)) { src = p; break; }
                }
                if (src == null) return false;

                // 只比文件大小会漏掉"同大小不同内容"的更新，这里比 SHA-256（插件只有 40 KB，代价可忽略）
                if (File.Exists(installed) && SameContent(src, installed)) return false;

                Directory.CreateDirectory(Path.GetDirectoryName(installed));
                File.Copy(src, installed, true);
                message = "桥接插件已更新到最新版，下次启动游戏生效";
                AppLog.Add("安装", message);
                return true;
            }
            catch (Exception ex)
            {
                message = "插件同步失败：" + ex.Message;
                return false;
            }
        }

        private static int CopyDirCount(string src, string dst)
        {
            int n = 0;
            Directory.CreateDirectory(dst);
            foreach (var f in Directory.GetFiles(src))
            {
                File.Copy(f, Path.Combine(dst, Path.GetFileName(f)), true);
                n++;
            }
            foreach (var d in Directory.GetDirectories(src))
                n += CopyDirCount(d, Path.Combine(dst, Path.GetFileName(d)));
            return n;
        }

        public void Attach()
        {
            if (Bridge.Connect(1200))
            {
                var env = Bridge.Request("env", null, 4000);
                if (env is JsonObject e)
                {
                    // 插件不再从通信线程访问 UnityEngine.Application（有崩溃风险），
                    // 版本号改由 exe 文件属性兜底。
                    GameVersion = ReadGameVersion();
                    var product = ReadProductName();
                    if (string.IsNullOrEmpty(product)) product = e["game"]?.ToString();
                    ProductName = string.IsNullOrEmpty(product) ? "My Dystopian Robot Girlfriend" : product;
                    int pid = 0;
                    var pv = e["pid"];
                    if (pv != null) int.TryParse(pv.ToString(), out pid);
                    if (pid > 0) Pid = pid;
                    else
                    {
                        var ids = GameProcessIds();
                        if (ids.Count == 1) Pid = ids[0];
                    }
                    Resolve();
                    return;
                }
                Bridge.Dispose();
            }
            int procs = GameProcessIds().Count;
            if (procs == 0)
            {
                Status = "游戏未运行 / 组件未加载";
                SubStatus = "启动游戏后自动接管";
            }
            else if (procs > 1)
            {
                Status = "检测到 " + procs + " 个游戏进程（多开）";
                SubStatus = "端口 49517 只能被一个进程占用，请关掉多余的游戏窗口后点「应用并连接」";
            }
            else
            {
                Status = "游戏已运行，但还没接管";
                SubStatus = BridgeInstalled()
                    ? "等待插件就绪：首次启动约需 20~40 秒生成 IL2CPP 互操作程序集"
                    : "游戏目录里没有桥接插件，请先点「安装 / 修复组件」";
            }
        }

        /// <summary>读取某类的静态实例指针（_instance / Instance / s_Instance）。</summary>
        public long StaticInstance(string cls)
        {
            var r = Bridge.Request("staticsvalues", new JsonObject { ["cls"] = cls });
            if (r is not JsonObject o) return 0;
            foreach (var kv in o)
            {
                var k = kv.Key;
                if (k.StartsWith("_instance") || k.StartsWith("Instance") || k.StartsWith("s_Instance"))
                {
                    if (long.TryParse(kv.Value?.ToString(), out long v) && v > 4096) return v;
                }
            }
            return 0;
        }

        /// <summary>在对象的字段里找第一个类型匹配的引用字段值。</summary>
        public long FieldPtrOfType(string cls, long obj, string typeName)
        {
            if (obj == 0) return 0;
            var f = Bridge.Request("fields", new JsonObject { ["cls"] = cls });
            if (f is not JsonArray fa) return 0;
            foreach (var it in fa)
            {
                if (it?["s"]?.GetValue<bool>() == true) continue;
                var t = it?["t"]?.ToString() ?? "";
                if (!t.Equals(typeName, StringComparison.Ordinal)) continue;
                var n = it?["n"]?.ToString();
                if (string.IsNullOrEmpty(n) || n.StartsWith("<")) continue;
                var v = Read(cls, obj, n);
                if (v != null && long.TryParse(v.ToString(), out long p) && p > 4096) return p;
            }
            return 0;
        }

        /// <summary>当前所有真实存在的游戏进程 ID（用于多开检测）。</summary>
        public static List<int> GameProcessIds()
        {
            var ids = new List<int>();
            try
            {
                foreach (var name in ExeNames)
                {
                    var procs = System.Diagnostics.Process.GetProcessesByName(Path.GetFileNameWithoutExtension(name));
                    foreach (var p in procs)
                    {
                        try
                        {
                            if (!p.HasExited && p.WorkingSet64 > 1024 * 1024) ids.Add(p.Id);
                        }
                        catch { }
                        finally { try { p.Dispose(); } catch { } }
                    }
                }
            }
            catch { }
            return ids;
        }

        /// <summary>是否有游戏进程在运行（仅用于界面提示）。</summary>
        public static bool GameProcessRunning()
        {
            return GameProcessIds().Count > 0;
        }

        /// <summary>
        /// 用引擎里真实的字段类型校正界面上的 Kind。
        /// 之前 _sympathy 在表里按 float 声明，实际是 Int32：滑块给 0.5，写进去变成 0，
        /// 表现就是"这个字段怎么改都没反应"。以后游戏更新改了字段类型也能自动跟上。
        /// </summary>
        public void SyncStatKinds()
        {
            if (_kindsSynced || !Bridge.IsConnected) return;
            try
            {
                var f = Bridge.Request("fields", new JsonObject { ["cls"] = "GameVariables" }, 3000);
                if (f is not JsonArray fa) return;
                var map = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var it in fa)
                {
                    var n = it?["n"]?.ToString();
                    var t = it?["t"]?.ToString();
                    if (string.IsNullOrEmpty(n) || t == null) continue;
                    string k = t == "System.Int32" ? "int"
                             : t == "System.Single" ? "float"
                             : t == "System.Boolean" ? "bool"
                             : t == "System.String" ? "string"
                             : null;
                    if (k != null) map[n] = k;
                }
                foreach (var s in Stats)
                {
                    if (s?.Field == null) continue;
                    if (!map.TryGetValue(s.Field, out var k) || s.Kind == k) continue;
                    var old = s.Kind;
                    s.Kind = k;
                    if (k == "int" && s.Step < 1) s.Step = 1;   // 整数字段步进还留着 0.05，加减按钮会像失灵
                    AppLog.Add("字段", "类型校正：" + s.Field + " " + old + " → " + k, true);
                }
                _kindsSynced = true;
            }
            catch { }
        }

        private bool _kindsSynced;

        public void Resolve()
        {
            ResetPointers();

            // 0) 优先使用插件 Harmony 钩子捕获的真实 GameVariables 实例（最可靠）
            try
            {
                var g = Bridge.Request("gv", new JsonObject(), 1500);
                if (g is JsonObject go && go.ContainsKey("ptr"))
                {
                    var s = go["ptr"]?.ToString();
                    if (long.TryParse(s, out long gp0) && gp0 > 4096) GvPtr = gp0;
                }
            }
            catch { }
            if (GvPtr != 0)
            {
                Status = "已接管 · 游戏中";
                SubStatus = $"{GameVersion} · PID {Pid} · 实时读写";
                try { ItemsPtr = Read("GameVariables", GvPtr, "itemManager")?.GetValue<long>() ?? 0; } catch { }
                SyncStatKinds();
                return;
            }

            // 1) 静态实例（GameScript 为主）
            GameScriptPtr = StaticInstance("GameScript");

            // 2) 从 GameScript 上取 _gameVariables
            if (GameScriptPtr != 0)
            {
                var gv = Read("GameScript", GameScriptPtr, "_gameVariables");
                if (gv != null && long.TryParse(gv.ToString(), out long gp) && gp > 4096) GvPtr = gp;
            }

            // 3) 静态失效时，沿其它单例（StreamManager / 直播管理 / GUI）找持有 GameVariables 的对象
            if (GvPtr == 0)
            {
                foreach (var holder in new[] { "GameStaticGui", "StreamManager", "JoinUsBlogManager", "CocktractManager", "StartStory" })
                {
                    long hp = StaticInstance(holder);
                    if (hp == 0) continue;
                    long g = FieldPtrOfType(holder, hp, "GameVariables");
                    if (g != 0) { GvPtr = g; break; }
                }
            }

            var ss = Bridge.Request("staticsvalues", new JsonObject { ["cls"] = "SaveSingleton" });
            if (ss is JsonObject so)
            {
                foreach (var kv in so)
                {
                    if (kv.Key.StartsWith("_instance"))
                    {
                        long.TryParse(kv.Value?.ToString(), out SaveSingletonPtr);
                        break;
                    }
                }
            }
            if (SaveSingletonPtr != 0)
            {
                SaveContainerPtr = FindFieldOfClass(SaveSingletonPtr, "SaveContainer");
            }
            AchievementsPtr = FindFieldOfClass(SaveSingletonPtr, "SaveAchievementHandler");

            if (GvPtr != 0)
            {
                Status = "已接管 · 游戏中";
                SubStatus = $"v{GameVersion} · PID {Pid}";
                var items = Read("GameVariables", GvPtr, "itemManager");
                ItemsPtr = items != null && long.TryParse(items.ToString(), out long ip) && ip > 4096 ? ip : 0;
                SyncStatKinds();
            }
            else
            {
                Status = "已连接 · 尚未进入存档";
                SubStatus = "在新游戏/读档后自动载入数据";
            }
        }

        private long FindFieldOfClass(long objPtr, string className)
        {
            var fields = Bridge.Request("fields", new JsonObject { ["cls"] = "SaveSingleton" });
            if (fields is JsonArray fa)
            {
                foreach (var f in fa)
                {
                    var name = f?["n"]?.ToString();
                    var kind = f?["k"]?.ToString();
                    var isStatic = f?["s"]?.GetValue<bool>() ?? false;
                    if (string.IsNullOrEmpty(name) || isStatic) continue;
                    if (kind != "class") continue;
                    var v = Read("SaveSingleton", objPtr, name);
                    if (v == null) continue;
                    long ptr;
                    if (!long.TryParse(v.ToString(), out ptr) || ptr == 0) continue;
                    var cls = Bridge.Request("classof", new JsonObject { ["obj"] = ptr })?.ToString();
                    if (cls == className) return ptr;
                }
            }
            return 0;
        }

        // ---------------- field io ----------------
        public JsonNode Read(string cls, long obj, string field)
        {
            return Bridge.Request("read", new JsonObject { ["cls"] = cls, ["obj"] = obj, ["field"] = field });
        }

        public bool Write(string cls, long obj, string field, string value, out string now)
        {
            now = null;
            var r = Bridge.Request("write", new JsonObject { ["cls"] = cls, ["obj"] = obj, ["field"] = field, ["value"] = value });
            if (r is JsonObject o)
            {
                now = o["value"]?.ToString();
                return o["ok"]?.GetValue<bool>() ?? false;
            }
            return false;
        }

        public bool Poll()
        {
            // 游戏被关掉/重开时，旧进程的指针在新进程里是野指针，读下去会让游戏 AV 崩溃。
            // 每 3 秒核一次 PID，对不上就整体复位重新接管。
            if (Pid != 0 && (DateTime.Now - _pidCheckAt).TotalSeconds > 3)
            {
                _pidCheckAt = DateTime.Now;
                if (!GameProcessIds().Contains(Pid))
                {
                    Bridge.Dispose();
                    ResetPointers();
                    Pid = 0;
                    Status = "游戏已退出";
                    SubStatus = "重新启动游戏后自动接管";
                    PollOk = false;
                    return false;
                }
            }

            if (!Bridge.IsConnected)
            {
                PollOk = false;
                if (!Bridge.Connect(300, Pid)) return false;
                Resolve();
            }
            if (GvPtr == 0)
            {
                // 标题界面没有 GameVariables，Resolve 会发十几条请求；限制到 2 秒一次，别把桥接端刷爆
                if ((DateTime.Now - _lastResolve).TotalSeconds > 2)
                {
                    _lastResolve = DateTime.Now;
                    Resolve();
                }
                PollOk = false;
                return false;
            }
            var snap = Bridge.Request("snapshot", new JsonObject { ["cls"] = "GameVariables", ["obj"] = GvPtr }, 1500);
            if (snap is JsonObject so)
            {
                Snapshot = so;
                PollOk = true;
                LastPoll = DateTime.Now;
                return true;
            }
            // 读失败通常意味着对象已经换代（读档/切场景/GC），继续拿旧指针读写只会一直失败。
            // 这里主动作废指针，下一轮 Resolve 重新定位，属于自愈而不是报错等人处理。
            GvPtr = 0;
            PollOk = false;
            return false;
        }

        public double Num(string field, double def = 0)
        {
            var v = Snapshot?[field];
            if (v == null) return def;
            // 插件返回整数时是 JsonElement 数字，GetValue<double> 有可能抛，兜底解析必须固定 InvariantCulture，
            // 否则地区设置用逗号做小数点时 "0.97" 会解析失败，界面上所有数值都变成 0。
            try { return v.GetValue<double>(); } catch { }
            try { return double.Parse(v.ToString(), System.Globalization.CultureInfo.InvariantCulture); } catch { }
            return def;
        }

        public string Str(string field)
        {
            var v = Snapshot?[field];
            return v?.ToString() ?? "";
        }

        // ---------------- achievements ----------------
        public sealed class AchievementInfo
        {
            public string Id;
            public string English;
            public bool Unlocked;
            public long ObjPtr;
        }

        public void LoadAchievements()
        {
            Achievements.Clear();
            if (AchievementsPtr == 0) return;
            var arr = Read("AchievementSingleton", AchievementsPtr, "AllAchievements");
            long arrPtr;
            if (arr == null || !long.TryParse(arr.ToString(), out arrPtr) || arrPtr == 0) return;
            var list = Bridge.Request("collection", new JsonObject { ["obj"] = arrPtr });
            var unlocked = ReadUnlockedAchievements();
            if (list is JsonObject lo && lo["items"] is JsonArray items)
            {
                foreach (var it in items)
                {
                    long p;
                    if (!long.TryParse(it?.ToString(), out p) || p == 0) continue;
                    var info = new AchievementInfo { ObjPtr = p };
                    info.Id = Read("Achievement", p, "_Id_k__BackingField")?.ToString();
                    info.English = Read("Achievement", p, "EnglishName")?.ToString();
                    info.Unlocked = info.Id != null && unlocked.Contains(info.Id);
                    Achievements.Add(info);
                }
            }
        }

        public HashSet<string> ReadUnlockedAchievements()
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            if (SaveContainerPtr == 0) return set;
            var ach = Read("SaveContainer", SaveContainerPtr, "achievements");
            long p;
            if (ach == null || !long.TryParse(ach.ToString(), out p) || p == 0) return set;
            // SerializableHashSetString wraps a HashSet<string>
            var fields = Bridge.Request("fields", new JsonObject { ["cls"] = "SerializableHashSetString" });
            if (fields is JsonArray fa)
            {
                foreach (var f in fa)
                {
                    var name = f?["n"]?.ToString();
                    var kind = f?["k"]?.ToString();
                    if (string.IsNullOrEmpty(name) || kind == null || kind == "class") continue;
                    if (kind != "other" && kind != "class") continue;
                    var v = Read("SerializableHashSetString", p, name);
                    long inner;
                    if (v == null || !long.TryParse(v.ToString(), out inner) || inner == 0) continue;
                    var coll = Bridge.Request("collection", new JsonObject { ["obj"] = inner });
                    if (coll is JsonObject co && co["items"] is JsonArray its)
                    {
                        foreach (var x in its)
                        {
                            var s = x?.ToString();
                            if (!string.IsNullOrEmpty(s)) set.Add(s);
                        }
                    }
                }
            }
            return set;
        }
    }

    public static class Defaults
    {
        public static List<StatDef> Stats()
        {
            var l = new List<StatDef>
            {
                new StatDef("money", "金钱", "经济", "int", 0, 999999, 100, "游戏内货币，直接决定购买力", 0, "₵"),
                new StatDef("casinoTokens", "赌场代币", "经济", "int", 0, 999999, 50, "赌场专用代币"),
                new StatDef("_stamina", "体力", "身体", "float", 0, 1, 0.05, "0~1，归零会强制睡觉", 0),
                new StatDef("_health", "健康", "身体", "float", 0, 1, 0.05, "0~1，过低会进医院结局", 1),
                new StatDef("_satiation", "饱食度", "身体", "float", 0, 1, 0.05, "0~1，过低会饿死", 1),
                new StatDef("_remainingCum", "剩余存量", "身体", "float", 0, 100, 1, "影响部分互动结算", 1),
                new StatDef("_maxCum", "存量上限", "身体", "float", 1, 200, 1, "上限值，改大后容量更高", 1),
                new StatDef("_lust", "欲望值", "心理", "int", 0, 100, 5, "0~100，越高越容易触发相关事件", 1),
                new StatDef("_longing", "思念值", "心理", "float", 0, 100, 5, "与机器人亲密度相关", 1),
                new StatDef("_currentHorniness", "躁动值", "心理", "float", 0, 100, 5, "即时情绪参数", 1),
                new StatDef("_mentalHealth", "精神状态", "心理", "float", 0, 1, 0.05, "0~1，过低会走精神崩溃线", 1),
                new StatDef("_mentalHealthTemporary", "临时精神值", "心理", "float", -1, 1, 0.05, "临时修正，通常保持 0", 1),
                new StatDef("_sympathy", "共情", "心理", "int", 0, 1, 1, "引擎里是 Int32（实测 offset 372），影响对话判定；以前按 float 显示，写 0.5 会被截成 0", 1),
                new StatDef("_mood", "心情", "心理", "float", 0, 1, 0.05, "影响日常互动成功率", 1),
                new StatDef("inteligence", "智力", "心理", "int", 0, 100, 1, "影响解谜/棋类判定", 0),
                new StatDef("followers", "关注数", "社交", "int", 0, 9999999, 100, "直播平台粉丝总量", 0),
                new StatDef("subs", "订阅数", "社交", "int", 0, 999999, 10, "付费订阅人数", 0),
                new StatDef("search", "搜索热度", "社交", "float", 0, 100, 1, "BotStatus 应用的搜索指数", 0),
                new StatDef("streamCount", "直播次数", "社交", "int", 0, 9999, 1, "累计直播场次", 0),
                new StatDef("longestStream", "最长直播", "社交", "int", 0, 100000, 60, "单位：秒", 0),
                new StatDef("moneyEarnedFromDonations", "打赏总额", "社交", "int", 0, 9999999, 100, "累计打赏收入", 0),
                new StatDef("priestBotPoints", "神父好感", "社交", "int", 0, 9999, 10, "教会线关键好感", 0),
                new StatDef("nunPoints", "修女好感", "社交", "int", 0, 9999, 10, "教会线关键好感", 0),
                new StatDef("time", "游戏时间", "时间", "int", 0, 100000, 60, "以分钟计，改大会推进日程", 2),
                new StatDef("stage", "剧情阶段", "时间", "int", 0, 99, 1, "主线进度，改大可能跳过关键事件", 2),
                new StatDef("_uniqueConversationsLeft", "剩余独有对话", "时间", "int", 0, 99, 1, "当天可触发的特殊对话次数", 1),
            };
            return l;
        }

        public static readonly string[] Groups = { "经济", "身体", "心理", "社交", "时间" };
    }
}