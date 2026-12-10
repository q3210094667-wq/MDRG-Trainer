using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MdrgTrainer
{
    // =====================================================================
    //  外置配置：字段表 / 热键 / 界面模式 / 游戏路径
    // =====================================================================
    public sealed class TrainerConfig
    {
        public string GameRoot { get; set; }
        public string Mode { get; set; } = "advanced";
        public bool AutoAttach { get; set; } = true;
        public bool PollWhileHidden { get; set; } = true;
        public int PollMs { get; set; } = 750;
        public string Accent { get; set; } = "pink";
        /// <summary>实时同步：关闭后后台轮询完全停下，界面停在最后一帧。</summary>
        public bool LiveSync { get; set; } = true;
        /// <summary>锁定的数值字段（后台轮询时自动维持满值）。</summary>
        public List<string> LockedStats { get; set; } = new List<string>();

        // 后台轮询线程会遍历 LockedStats，界面线程会增删它；不串行化会在枚举中抛
        // InvalidOperationException（"集合已修改"），表现为实时刷新偶发停摆。
        [JsonIgnore] private readonly object _lockObj = new object();

        public string[] LockedSnapshot()
        {
            lock (_lockObj)
                return LockedStats == null ? Array.Empty<string>() : LockedStats.ToArray();
        }

        public bool IsLocked(string field)
        {
            lock (_lockObj)
                return LockedStats != null && LockedStats.Contains(field);
        }

        public void SetLocked(string field, bool on)
        {
            lock (_lockObj)
            {
                if (LockedStats == null) LockedStats = new List<string>();
                bool has = LockedStats.Contains(field);
                if (on && !has) LockedStats.Add(field);
                else if (!on && has) LockedStats.Remove(field);
            }
        }
        public Dictionary<string, string> Hotkeys { get; set; } = new Dictionary<string, string>
        {
            ["toggle"] = "Ctrl+Alt+M",
            ["stamina"] = "Ctrl+Alt+1",
            ["satiation"] = "Ctrl+Alt+2",
            ["restore"] = "Ctrl+Alt+3",
            ["money"] = "Ctrl+Alt+4"
        };
        public List<StatDef> Stats { get; set; }

        [JsonIgnore] public string PathFile => System.IO.Path.Combine(Dir, "mdrg.json");
        [JsonIgnore] public static string Dir => System.IO.Path.Combine(AppContext.BaseDirectory, "config");
        [JsonIgnore] public static string BackupRoot => System.IO.Path.Combine(AppContext.BaseDirectory, "backups");
        [JsonIgnore] public static string GalleryRoot => System.IO.Path.Combine(AppContext.BaseDirectory, "gallery");

        private static readonly JsonSerializerOptions Opts = new JsonSerializerOptions
        {
            WriteIndented = true,
            IncludeFields = true,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        public static TrainerConfig Load(out bool created)
        {
            created = false;
            try
            {
                if (File.Exists(System.IO.Path.Combine(Dir, "mdrg.json")))
                {
                    var json = File.ReadAllText(System.IO.Path.Combine(Dir, "mdrg.json"));
                    var cfg = JsonSerializer.Deserialize<TrainerConfig>(json, Opts);
                    if (cfg != null)
                    {
                        if (cfg.Stats == null || cfg.Stats.Count == 0) cfg.Stats = Defaults.Stats();
                        if (cfg.LockedStats == null) cfg.LockedStats = new List<string>();
                        // 旧配置里可能只有部分热键：把默认键补齐，否则新增的快捷功能没有键位也没提示
                        var dft = new TrainerConfig().Hotkeys;
                        if (cfg.Hotkeys == null) cfg.Hotkeys = new Dictionary<string, string>();
                        foreach (var kv in dft)
                            if (!cfg.Hotkeys.ContainsKey(kv.Key)) cfg.Hotkeys[kv.Key] = kv.Value;
                        return cfg;
                    }
                }
            }
            catch (Exception ex)
            {
                AppLog.Add("配置", "读取配置失败，已使用内置默认：" + ex.Message, false);
            }
            created = true;
            var c = new TrainerConfig { Stats = Defaults.Stats() };
            try { c.Save(); } catch { }
            return c;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                var dst = System.IO.Path.Combine(Dir, "mdrg.json");
                var tmp = dst + ".tmp";
                // 序列化会遍历 LockedStats，必须和后台轮询/界面线程的改动互斥
                string json;
                lock (_lockObj) json = JsonSerializer.Serialize(this, Opts);
                // 先写临时文件再替换，避免写到一半断电把配置写坏（写坏后 Load 会用默认值覆盖，用户设置全丢）
                File.WriteAllText(tmp, json, new System.Text.UTF8Encoding(false));
                try { File.Replace(tmp, dst, null, true); }
                catch
                {
                    File.Copy(tmp, dst, true);
                    try { File.Delete(tmp); } catch { }
                }
            }
            catch (Exception ex)
            {
                AppLog.Add("配置", "保存配置失败：" + ex.Message, false);
            }
        }
    }

    // =====================================================================
    //  运行日志
    // =====================================================================
    public sealed class LogLine
    {
        public DateTime Time { get; set; } = DateTime.Now;
        public string Scope { get; set; } = "";
        public string Message { get; set; } = "";
        public bool Ok { get; set; } = true;
        public string Stamp => Time.ToString("HH:mm:ss");
        public string Text => $"{Stamp}  [{Scope}]  {Message}";
    }

    public static class AppLog
    {
        public static readonly ObservableCollection<LogLine> Lines = new ObservableCollection<LogLine>();
        private static readonly object Lock = new object();
        private static int _day = DateTime.Now.DayOfYear;

        public static void Add(string scope, string msg, bool ok = true)
        {
            var line = new LogLine { Scope = scope, Message = msg ?? "", Ok = ok };
            var app = System.Windows.Application.Current;
            if (app != null && !app.Dispatcher.CheckAccess())
            {
                app.Dispatcher.BeginInvoke(new Action(() => Append(line)));
                return;
            }
            Append(line);
        }

        private static int _appendCount;
        private const long MaxLogBytes = 8L * 1024 * 1024;

        private static void Append(LogLine line)
        {
            lock (Lock)
            {
                Lines.Add(line);
                while (Lines.Count > 800) Lines.RemoveAt(0);
            }
            try
            {
                var dir = Path.Combine(AppContext.BaseDirectory, "logs");
                Directory.CreateDirectory(dir);
                var f = Path.Combine(dir, $"trainer-{DateTime.Now:yyyyMMdd}.log");
                // 单文件上限 8MB：以前没有任何上限，一天跑下来就 5MB+，长期挂着会白占几百兆。
                // 每 200 条查一次大小，够及时发现，也不会每条都 stat 一次文件。
                if ((++_appendCount & 0x7F) == 0)
                {
                    var fi = new FileInfo(f);
                    if (fi.Exists && fi.Length > MaxLogBytes)
                    {
                        try { File.Move(f, f + ".1", true); } catch { }
                    }
                }
                File.AppendAllText(f, line.Text + Environment.NewLine, System.Text.Encoding.UTF8);
                if (DateTime.Now.DayOfYear != _day) _day = DateTime.Now.DayOfYear;
            }
            catch { }
        }

        public static void Trace(string cmd, long ms, bool ok, string err = null)
        {
            if (cmd == "snapshot") return;          // 轮询太频繁，不记
            Add("桥接", ok ? $"{cmd}  {ms}ms" : $"{cmd}  失败：{err}  {ms}ms", ok);
        }
    }

    // =====================================================================
    //  存档备份 / 回滚
    // =====================================================================
    public sealed class BackupInfo
    {
        public string Dir { get; set; }
        public DateTime Time { get; set; }
        public long Bytes { get; set; }
        public int Files { get; set; }
        public string Label => Time.ToString("yyyy-MM-dd HH:mm:ss");
        public string SizeText => Bytes > 1024 * 1024 ? $"{Bytes / 1024.0 / 1024.0:0.0} MB" : $"{Bytes / 1024} KB";
        public string Summary => $"{Label}   {Files} 个文件 · {SizeText}";
    }

    public static class Backups
    {
        public static string SaveDir
        {
            get
            {
                var p = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) + "Low",
                    "IncontinentCell", "My Dystopian Robot Girlfriend", "Saves");
                return p;
            }
        }

        public static BackupInfo Create(out string error, string note = null)
        {
            error = null;
            try
            {
                if (!Directory.Exists(SaveDir))
                {
                    error = "当前没有存档目录（先在游戏里保存一次）";
                    return null;
                }
                var stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
                var dst = Path.Combine(TrainerConfig.BackupRoot, stamp);
                Directory.CreateDirectory(dst);
                long bytes = 0;
                int files = 0;
                foreach (var f in Directory.GetFiles(SaveDir, "*", SearchOption.AllDirectories))
                {
                    var rel = f.Substring(SaveDir.Length).TrimStart('\\');
                    var target = Path.Combine(dst, "Saves", rel);
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    File.Copy(f, target, true);
                    bytes += new FileInfo(f).Length;
                    files++;
                }
                File.WriteAllText(Path.Combine(dst, "note.txt"), note ?? ("手动备份 " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")));
                return new BackupInfo { Dir = dst, Time = DateTime.Now, Bytes = bytes, Files = files };
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return null;
            }
        }

        public static List<BackupInfo> List()
        {
            var list = new List<BackupInfo>();
            try
            {
                if (!Directory.Exists(TrainerConfig.BackupRoot)) return list;
                foreach (var d in Directory.GetDirectories(TrainerConfig.BackupRoot))
                {
                    try
                    {
                        var files = Directory.GetFiles(d, "*", SearchOption.AllDirectories)
                            .Where(x => !x.EndsWith("note.txt")).ToList();
                        list.Add(new BackupInfo
                        {
                            Dir = d,
                            Time = Directory.GetCreationTime(d),
                            Bytes = files.Sum(f => new FileInfo(f).Length),
                            Files = files.Count
                        });
                    }
                    catch { }
                }
            }
            catch { }
            return list.OrderByDescending(x => x.Time).ToList();
        }

        public static bool Restore(BackupInfo b, out string error)
        {
            error = null;
            try
            {
                var src = Path.Combine(b.Dir, "Saves");
                if (!Directory.Exists(src)) { error = "备份内容缺失"; return false; }
                // 回滚前先把当前存档再存一份，选错备份也能退回来
                string preErr;
                var pre = Create(out preErr, "回滚前自动备份");
                if (pre == null && !string.IsNullOrEmpty(preErr))
                    AppLog.Add("备份", "回滚前自动备份失败（不影响回滚）：" + preErr, false);
                Directory.CreateDirectory(SaveDir);
                foreach (var f in Directory.GetFiles(src, "*", SearchOption.AllDirectories))
                {
                    var rel = f.Substring(src.Length).TrimStart('\\');
                    var target = Path.Combine(SaveDir, rel);
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    File.Copy(f, target, true);
                }
                AppLog.Add("备份", "已回滚存档：" + b.Label);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public static void OpenFolder()
        {
            try
            {
                Directory.CreateDirectory(TrainerConfig.BackupRoot);
                System.Diagnostics.Process.Start("explorer.exe", TrainerConfig.BackupRoot);
            }
            catch { }
        }
    }
}