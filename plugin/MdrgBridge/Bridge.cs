using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using BepInEx;
using BepInEx.Unity.IL2CPP;

namespace MdrgBridge
{
    [BepInPlugin("mdrg.trainer.bridge", "MDRG Trainer Bridge", "1.0.0")]
    public class BridgePlugin : BasePlugin
    {
        public static string PipeName = "MDRG_TRAINER_BRIDGE_" + System.Diagnostics.Process.GetCurrentProcess().Id;
        public const int Port = 49517;

        public override void Load()
        {
            Log.LogInfo("[MDRG] Bridge plugin loading...");
            var t = new Thread(BridgeHost.Run) { IsBackground = true, Name = "MdrgBridge" };
            t.Start();
            Log.LogInfo("[MDRG] Bridge thread started, pipe=" + PipeName);
        }
    }

    internal static class BridgeHost
    {
        private static readonly object LogLock = new object();
        public static string LogPath;

        public static void LogLine(string msg)
        {
            try
            {
                if (LogPath == null)
                {
                    string dir = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) + "Low",
                        "IncontinentCell", "My Dystopian Robot Girlfriend");
                    try { if (!Directory.Exists(dir)) Directory.CreateDirectory(dir); } catch { }
                    LogPath = Path.Combine(dir, "mdrg_bridge.log");
                }
                lock (LogLock)
                    File.AppendAllText(LogPath, DateTime.Now.ToString("HH:mm:ss.fff") + "  " + msg + Environment.NewLine, Encoding.UTF8);
            }
            catch { }
        }

        public static void Run()
        {
            LogLine("bridge thread start");
            try
            {
                IntPtr dom = Il2.il2cpp_domain_get();
                IntPtr th = Il2.il2cpp_thread_attach(dom);
                LogLine("thread attached dom=0x" + dom.ToInt64().ToString("X") + " th=0x" + th.ToInt64().ToString("X"));
            }
            catch (Exception ex) { LogLine("thread attach failed: " + ex.Message); }
            string err;
            bool ok = false;
            for (int i = 0; i < 30 && !ok; i++)
            {
                ok = Engine.Init(out err);
                if (!ok) { LogLine("engine init failed: " + err); Thread.Sleep(1000); }
            }
            LogLine("engine ready=" + ok + " classes=" + Engine.Classes.Count);
            if (ok) Hooks.Install();

            System.Net.Sockets.TcpListener listener;
            try
            {
                listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, BridgePlugin.Port);
                listener.Start();
                LogLine("tcp listening 127.0.0.1:" + BridgePlugin.Port);
            }
            catch (Exception ex)
            {
                LogLine("tcp bind failed: " + ex.Message);
                return;
            }

            while (true)
            {
                try
                {
                    var client = listener.AcceptTcpClient();
                    client.NoDelay = true;
                    LogLine("trainer connected");
                    var th = new Thread(() => ServeClient(client)) { IsBackground = true };
                    th.Start();
                }
                catch (Exception ex)
                {
                    LogLine("accept error: " + ex.Message);
                    Thread.Sleep(200);
                }
            }
        }

        private const int MaxLineLength = 1 << 20;   // 1 MB：正常请求只有几百字节，超过视为异常客户端

        private static void ServeClient(System.Net.Sockets.TcpClient client)
        {
            try
            {
                // 挂接失败就不要继续处理命令：在未挂接的线程上调 il2cpp 接口属于未定义行为，
                // 与其让前端看到「已连接」却在读垃圾值甚至崩进程，不如直接回一条明确的错误。
                if (!Engine.AttachCurrentThread())
                {
                    LogLine("thread attach failed, rejecting client");
                    try
                    {
                        var w0 = new StreamWriter(client.GetStream(), new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
                        w0.WriteLine("{\"id\":0,\"ok\":false,\"error\":\"引擎线程挂接失败，请重启游戏\"}");
                    }
                    catch { }
                    return;
                }
                var stream = client.GetStream();
                var writer = new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
                var readBuf = new byte[8192];
                int bufStart = 0, bufLen = 0;
                while (true)
                {
                    bool tooLong;
                    string line = ReadLineBounded(stream, readBuf, ref bufStart, ref bufLen, out tooLong);
                    if (tooLong)
                    {
                        // 边读边判长度：只读 1MB 就断开，避免异常客户端发超长行把内存打满
                        LogLine("client sent oversized line, dropping connection");
                        try { writer.WriteLine("{\"id\":0,\"ok\":false,\"error\":\"请求过大\"}"); } catch { }
                        break;
                    }
                    if (line == null) break;
                    if (line.Trim().Length == 0) continue;
                    string resp = Dispatcher.Handle(line);
                    try { writer.WriteLine(resp); }
                    catch { break; }
                }
            }
            catch (Exception ex)
            {
                LogLine("client error: " + ex.Message);
            }
            finally
            {
                LogLine("trainer disconnected");
                // 通信线程挂接过 IL2CPP 运行时，离开前必须解挂，否则线程对象会长期挂在域里
                Engine.DetachCurrentThread();
                try { client.Close(); } catch { }
            }
        }

        /// <summary>按字节读取一行（\n 结尾，容忍 \r），超过 MaxLineLength 立即放弃，不会先分配整行。</summary>
        private static string ReadLineBounded(Stream stream, byte[] buf, ref int start, ref int len, out bool tooLong)
        {
            tooLong = false;
            var ms = new MemoryStream(1024);
            while (true)
            {
                for (int i = start; i < len; i++)
                {
                    if (buf[i] != (byte)'\n') continue;
                    int cnt = i - start;
                    if (cnt > 0 && buf[i - 1] == (byte)'\r') cnt--;
                    ms.Write(buf, start, cnt);
                    start = i + 1;
                    if (ms.Length > MaxLineLength) { tooLong = true; return null; }
                    return Encoding.UTF8.GetString(ms.GetBuffer(), 0, (int)ms.Length);
                }
                int avail = len - start;
                if (avail > 0)
                {
                    ms.Write(buf, start, avail);
                    if (ms.Length > MaxLineLength) { tooLong = true; return null; }
                }
                start = 0; len = 0;
                int r = stream.Read(buf, 0, buf.Length);
                if (r <= 0)
                {
                    if (ms.Length == 0) return null;      // 对端正常关闭
                    return Encoding.UTF8.GetString(ms.GetBuffer(), 0, (int)ms.Length);   // 最后一行没有换行符
                }
                len = r;
            }
        }
    }

    internal static class Dispatcher
    {
        internal static JsonDocumentOptions DocOpts = new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };

        private static readonly object ExecLock = new object();

        public static string Handle(string line)
        {
            long id = 0;
            try
            {
                using (var doc = JsonDocument.Parse(line, DocOpts))
                {
                    var root = doc.RootElement;
                    if (root.TryGetProperty("id", out var idEl))
                    {
                        if (idEl.ValueKind == JsonValueKind.Number) id = idEl.GetInt64();
                        else if (idEl.ValueKind == JsonValueKind.String) long.TryParse(idEl.GetString(), out id);
                    }
                    string cmd = root.TryGetProperty("cmd", out var c) ? c.GetString() : "";
                    var args = root.TryGetProperty("args", out var a) ? a : default;
                    object data;
                    // 所有 il2cpp 调用必须串行，避免多客户端并发访问运行时
                    lock (ExecLock) { data = Execute(cmd, args); }
                    return Ok(id, data);
                }
            }
            catch (Exception ex)
            {
                BridgeHost.LogLine("cmd error: " + ex);
                return Err(id, ex.GetType().Name + ": " + ex.Message);
            }
        }

        private static string Ok(long id, object data)
        {
            var payload = new Dictionary<string, object>
            {
                ["id"] = id,
                ["ok"] = true,
                ["data"] = data
            };
            return JsonSerializer.Serialize(payload);
        }

        private static string Err(long id, string msg)
        {
            var payload = new Dictionary<string, object>
            {
                ["id"] = id,
                ["ok"] = false,
                ["error"] = msg
            };
            return JsonSerializer.Serialize(payload);
        }

        private static string S(JsonElement a, string name, string def = null)
        {
            if (a.ValueKind == JsonValueKind.Object && a.TryGetProperty(name, out var v))
                return v.ValueKind == JsonValueKind.String ? v.GetString() : v.ToString();
            return def;
        }

        private static long L(JsonElement a, string name, long def = 0)
        {
            if (a.ValueKind == JsonValueKind.Object && a.TryGetProperty(name, out var v))
            {
                if (v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out long x)) return x;
                if (v.ValueKind == JsonValueKind.String && long.TryParse(v.GetString(), out long y)) return y;
            }
            return def;
        }

        private static object Execute(string cmd, JsonElement a)
        {
            var feat = Features.TryHandle(cmd, a);
            if (feat != null) return feat;
            switch (cmd)
            {
                case "ping":
                    return new Dictionary<string, object> { ["pong"] = true, ["ready"] = Engine.Ready, ["classes"] = Engine.Classes.Count };

                case "env":
                    {
                        // UnityEngine.Application.* 只能在主线程访问，通信线程直接读有崩溃风险。
                        // 因此这里只返回纯 .NET 数据（PID / 就绪状态），版本信息由前端读 exe 文件属性获得。
                        int pid = 0;
                        try { pid = System.Diagnostics.Process.GetCurrentProcess().Id; } catch { }
                        return new Dictionary<string, object>
                        {
                            ["ready"] = Engine.Ready,
                            ["classes"] = Engine.Classes.Count,
                            ["unity"] = "",
                            ["game"] = "",
                            ["version"] = "",
                            ["pid"] = pid,
                            ["dataPath"] = "",
                            ["persistent"] = "",
                        };
                    }

                case "classes":
                    {
                        string filter = S(a, "filter", "");
                        string image = S(a, "image", "");
                        var list = new List<Dictionary<string, object>>();
                        foreach (var c in Engine.Classes)
                        {
                            if (!string.IsNullOrEmpty(image) && c.Image != image) continue;
                            if (!string.IsNullOrEmpty(filter) && c.Full.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) continue;
                            list.Add(new Dictionary<string, object>
                            {
                                ["full"] = c.Full,
                                ["name"] = c.Name,
                                ["ns"] = c.Namespace,
                                ["image"] = c.Image,
                            });
                        }
                        return list;
                    }

                case "findat":
                    {
                        string cls = S(a, "cls");
                        long root = L(a, "root", 0);
                        return Map(Engine.FindInstances(cls, (int)L(a, "max", 8), (int)L(a, "nodes", 80000), (int)L(a, "depth", 6), root));
                    }

                case "info":
                    {
                        var cd2 = Engine.Find(S(a, "cls"));
                        if (cd2 == null) throw new Exception("class not found");
                        return new Dictionary<string, object>
                        {
                            ["full"] = cd2.Full,
                            ["image"] = cd2.Image,
                            ["ptr"] = cd2.Ptr.ToInt64(),
                            ["size"] = Il2.il2cpp_class_instance_size(cd2.Ptr),
                            ["fields"] = Engine.Fields(cd2.Ptr).Count
                        };
                    }

                case "hex":
                    return Engine.HexDump(L(a, "obj", 0), (int)L(a, "off", 0), (int)L(a, "len", 512));

                case "scanv":
                    // 全内存数值扫描会在拷贝过程中撞上 GC 释放/搬迁内存页，实测必崩：
                    //   Fatal error. Internal CLR error (0x80131506) at Buffer.__Memmove <- Marshal.Copy <- Engine.ScanValue
                    // 这是 .NET 内部错误，catch 不住，进程直接消失，因此永久禁用（修改器前端也不使用该能力）。
                    throw new Exception("全内存扫描会触发游戏崩溃（CLR 内部错误），已禁用；请用 read/write 按字段读写");

                case "scan":
                    throw new Exception("全内存扫描会触发游戏崩溃（CLR 内部错误），已禁用；请用 read/write 按字段读写");

                case "writeaddr":
                    {
                        long at = L(a, "addr", 0);
                        string t = S(a, "type", "i4"), v = S(a, "value", "0");
                        // 宽度必须和真实写入宽度一致：之前一律按 8 校验、却只写 4，
                        // 既让 u2/u4/u8 这类无符号值写不进去，也可能多写 4 字节影响相邻字段。
                        int sz = t == "i1" || t == "u1" ? 1
                               : t == "i2" || t == "u2" ? 2
                               : t == "f4" || t == "i4" || t == "u4" ? 4
                               : 8;
                        // 可读 ≠ 可写：只读页/代码页能通过 IsReadable，写入会抛保护异常
                        if (!Engine.IsWritable(at, sz)) throw new Exception("地址不可写");
                        var inv = System.Globalization.CultureInfo.InvariantCulture;
                        var p = new IntPtr(at);
                        switch (t)
                        {
                            case "f4": Marshal.WriteInt32(p, BitConverter.SingleToInt32Bits(float.Parse(v, inv))); break;
                            case "f8": Marshal.WriteInt64(p, BitConverter.DoubleToInt64Bits(double.Parse(v, inv))); break;
                            case "i8": Marshal.WriteInt64(p, long.Parse(v, inv)); break;
                            case "u8": Marshal.WriteInt64(p, unchecked((long)ulong.Parse(v, inv))); break;
                            case "u4":
                                {
                                    uint uv = uint.Parse(v, inv);
                                    Marshal.WriteInt32(p, unchecked((int)uv));
                                    break;
                                }
                            case "u2":
                                {
                                    ushort uv = ushort.Parse(v, inv);
                                    Marshal.WriteInt16(p, unchecked((short)uv));
                                    break;
                                }
                            case "u1": Marshal.WriteByte(p, byte.Parse(v, inv)); break;
                            case "i1":
                                {
                                    sbyte sv = sbyte.Parse(v, inv);
                                    Marshal.WriteByte(p, unchecked((byte)sv));
                                    break;
                                }
                            case "i2":
                                {
                                    short sv = short.Parse(v, inv);
                                    Marshal.WriteInt16(p, sv);
                                    break;
                                }
                            default:
                                {
                                    long iv = long.Parse(v, inv);
                                    if (iv < int.MinValue || iv > int.MaxValue) throw new Exception("数值超出 32 位有符号范围");
                                    Marshal.WriteInt32(p, (int)iv);
                                    break;
                                }
                        }
                        return true;
                    }

                case "readaddr":
                    {
                        long at = L(a, "addr", 0);
                        string t = S(a, "type", "i4");
                        if (!Engine.IsReadable(at, 8)) throw new Exception("地址不可读");
                        if (t == "f4") return (double)BitConverter.Int32BitsToSingle(Marshal.ReadInt32(new IntPtr(at)));
                        if (t == "f8") return BitConverter.Int64BitsToDouble(Marshal.ReadInt64(new IntPtr(at)));
                        if (t == "i8") return Marshal.ReadInt64(new IntPtr(at));
                        return Marshal.ReadInt32(new IntPtr(at));
                    }

                case "classof":
                    {
                        long op = L(a, "obj", 0);
                        if (op == 0 || !Engine.IsReadable(op, 0x10)) return "invalid";
                        IntPtr k = Il2.il2cpp_object_get_class(new IntPtr(op));
                        if (!Engine.IsKnownClass(k)) return "invalid";
                        return Il2.ClassName(k);
                    }

                case "staticsvalues":
                    {
                        var cd = Engine.Find(S(a, "cls"));
                        if (cd == null) throw new Exception("class not found");
                        var res = new Dictionary<string, object>();
                        foreach (var fd in Engine.Fields(cd.Ptr))
                        {
                            if (!fd.Static) continue;
                            try
                            {
                                IntPtr addr = Engine.Addr(IntPtr.Zero, fd);
                                if (Engine.StaticBase(fd.DeclKlass) == 0) continue;
                                object v = Engine.ReadValue(addr, fd);
                                if (v is Engine.StructRef) continue;
                                res[fd.Name + "  [" + fd.TypeName + "]"] = v;
                            }
                            catch { }
                        }
                        return res;
                    }

                case "searchfield":
                    {
                        string t = S(a, "type", "");
                        string img = S(a, "image", "");
                        var list = new List<Dictionary<string, object>>();
                        foreach (var c in Engine.Classes)
                        {
                            if (!string.IsNullOrEmpty(img) && c.Image != img) continue;
                            List<FieldDesc> fs;
                            try { fs = Engine.Fields(c.Ptr); } catch { continue; }
                            foreach (var fd in fs)
                            {
                                if (fd.TypeName.IndexOf(t, StringComparison.OrdinalIgnoreCase) < 0) continue;
                                list.Add(new Dictionary<string, object>
                                {
                                    ["cls"] = c.Full,
                                    ["field"] = fd.Name,
                                    ["type"] = fd.TypeName,
                                    ["static"] = fd.Static,
                                });
                                if (list.Count > 400) return list;
                            }
                        }
                        return list;
                    }

                case "images":
                    {
                        var list = new List<Dictionary<string, object>>();
                        IntPtr dom = Il2.il2cpp_domain_get();
                        UIntPtr size;
                        IntPtr arr = Il2.il2cpp_domain_get_assemblies(dom, out size);
                        int n = (int)size.ToUInt64();
                        for (int i = 0; i < n; i++)
                        {
                            IntPtr asm = Marshal.ReadIntPtr(arr, i * IntPtr.Size);
                            IntPtr img = Il2.il2cpp_assembly_get_image(asm);
                            uint cnt = 0;
                            try { cnt = Il2.il2cpp_image_get_class_count(img); } catch { }
                            list.Add(new Dictionary<string, object>
                            {
                                ["name"] = Il2.Str(Il2.il2cpp_image_get_name(img)),
                                ["file"] = Il2.Str(Il2.il2cpp_image_get_filename(img)),
                                ["classes"] = cnt,
                            });
                        }
                        return list;
                    }

                case "lookup":
                    {
                        string ns = S(a, "ns", "");
                        string name = S(a, "name", S(a, "cls"));
                        IntPtr dom = Il2.il2cpp_domain_get();
                        UIntPtr size;
                        IntPtr arr = Il2.il2cpp_domain_get_assemblies(dom, out size);
                        int n = (int)size.ToUInt64();
                        for (int i = 0; i < n; i++)
                        {
                            IntPtr asm = Marshal.ReadIntPtr(arr, i * IntPtr.Size);
                            IntPtr img = Il2.il2cpp_assembly_get_image(asm);
                            IntPtr k = Il2.il2cpp_class_from_name(img, ns ?? "", name);
                            if (k != IntPtr.Zero)
                                return new Dictionary<string, object> { ["ptr"] = (long)k, ["image"] = Il2.Str(Il2.il2cpp_image_get_name(img)), ["full"] = Il2.ClassName(k) };
                        }
                        return null;
                    }

                case "fields":
                    {
                        var cd = Engine.Find(S(a, "cls"));
                        if (cd == null) throw new Exception("class not found: " + S(a, "cls"));
                        var list = new List<Dictionary<string, object>>();
                        foreach (var fd in Engine.Fields(cd.Ptr))
                        {
                            list.Add(new Dictionary<string, object>
                            {
                                ["n"] = fd.Name,
                                ["t"] = fd.TypeName,
                                ["k"] = fd.Kind,
                                ["o"] = fd.Offset,
                                ["s"] = fd.Static,
                            });
                        }
                        return list;
                    }

                case "find":
                    {
                        string cls = S(a, "cls");
                        int max = (int)L(a, "max", 8);
                        int depth = (int)L(a, "depth", 6);
                        int nodes = (int)L(a, "nodes", 80000);
                        var hits = Engine.FindInstances(cls, max, nodes, depth);
                        return Map(hits);
                    }

                case "statics":
                    return Map(Engine.StaticRefs(S(a, "image", "GameAssembly")));

                case "gv":
                    {
                        long ptr = Engine.GvPtr;
                        return new Dictionary<string, object> { ["ptr"] = ptr };
                    }

                case "read":
                    {
                        var cd = Engine.Find(S(a, "cls"));
                        if (cd == null) throw new Exception("class not found");
                        var fd = Engine.Field(cd.Ptr, S(a, "field"));
                        if (fd == null) throw new Exception("field not found: " + S(a, "field"));
                        long objPtr = L(a, "obj", 0);
                        if (!fd.Static && objPtr == 0) return null;   // 空引用：直接返回 null，避免小地址访问导致游戏崩溃
                        // 读档/切场景后旧指针会被释放或复用，继续读只会把别人的内存当成本字段的旧值显示出来
                        if (!fd.Static && !Engine.IsLiveObject(objPtr)) return null;
                        IntPtr addr = fd.Static ? Engine.Addr(IntPtr.Zero, fd) : new IntPtr(objPtr + fd.Offset);
                        if (fd.Static && Engine.StaticBase(fd.DeclKlass) == 0) return null;
                        object rv = Engine.ReadValue(addr, fd);
                        // StructRef 里的 IntPtr 序列化不了，会让整条响应变成 error
                        return rv is Engine.StructRef ? "<struct>" : rv;
                    }

                case "write":
                    {
                        var cd = Engine.Find(S(a, "cls"));
                        if (cd == null) throw new Exception("class not found");
                        var fd = Engine.Field(cd.Ptr, S(a, "field"));
                        if (fd == null) throw new Exception("field not found: " + S(a, "field"));
                        long objPtr = L(a, "obj", 0);
                        if (!fd.Static && objPtr == 0) throw new Exception("对象为空，游戏尚未初始化该数据");
                        if (!fd.Static && !Engine.IsLiveObject(objPtr))
                            return new Dictionary<string, object> { ["ok"] = false, ["value"] = null, ["error"] = "对象指针已失效（可能已读档/切场景），请刷新后重试" };
                        IntPtr addr = fd.Static ? Engine.Addr(IntPtr.Zero, fd) : new IntPtr(objPtr + fd.Offset);
                        if (fd.Static && Engine.StaticBase(fd.DeclKlass) == 0) throw new Exception("静态字段地址未就绪");
                        // 对象/数组引用字段不支持直接写指针：写错就是野指针，游戏下一步就崩
                        if (fd.TypeEnum == 0x12 || fd.TypeEnum == 0x14 || fd.TypeEnum == 0x1d || fd.TypeEnum == 0x15)
                            throw new Exception("这是对象引用字段（" + fd.TypeName + "），不支持写入数值，请在游戏内操作");
                        // 字符串字段也不允许改：在通信线程上新建 string 并把指针塞回游戏对象，
                        // 轻则界面显示乱码，重则游戏里对 null 做字符串操作抛异常。要改文本请用存档级手段。
                        if (fd.TypeEnum == 0x0e)
                            throw new Exception("字符串字段不支持写入，请勿改动文本数据");
                        string val = S(a, "value", "0");
                        bool ok = Engine.WriteValue(addr, fd, val);
                        object now = ok ? Engine.ReadValue(addr, fd) : null;
                        return new Dictionary<string, object> { ["ok"] = ok, ["value"] = now };
                    }

                case "snapshot":
                    {
                        var cd = Engine.Find(S(a, "cls"));
                        if (cd == null) throw new Exception("class not found");
                        long objPtr = L(a, "obj", 0);
                        if (objPtr == 0) throw new Exception("obj required");
                        // 读档/回主菜单后前端缓存的 GameVariables 指针会失效，但那段内存往往仍然"可读"，
                        // 以前这里只判 objPtr==0，结果把已释放对象里的旧数据当当前值一直显示（数值错误还不报错）。
                        // 校验失败直接抛，前端 Poll 收到失败会把 GvPtr 清零并重新接管。
                        if (!Engine.IsLiveObject(objPtr))
                            throw new Exception("对象指针已失效（可能已读档/切场景），请稍后重试");
                        var res = new Dictionary<string, object>();
                        foreach (var fd in Engine.Fields(cd.Ptr))
                        {
                            if (fd.Static) continue;
                            try
                            {
                                object v = Engine.ReadValue(new IntPtr(objPtr + fd.Offset), fd);
                                res[fd.Name] = v is Engine.StructRef sr ? (object)("<struct>" ) : v;
                            }
                            catch { }
                        }
                        return res;
                    }

                case "collection":
                    {
                        long objPtr = L(a, "obj", 0);
                        if (objPtr == 0) throw new Exception("obj required");
                        string kind;
                        var items = Engine.ReadCollection(new IntPtr(objPtr), out kind);
                        var outp = new List<object>();
                        foreach (var it in items)
                        {
                            if (it is Engine.DictionaryEntry de)
                                outp.Add(new Dictionary<string, object> { ["k"] = de.Key, ["v"] = de.Value });
                            else if (it is Engine.StructRef) outp.Add("<struct>");
                            else outp.Add(it);
                        }
                        return new Dictionary<string, object> { ["kind"] = kind, ["items"] = outp };
                    }

                case "invoke":
                    {
                        // 任何在 TCP 线程上执行的 il2cpp_runtime_invoke 都会 100% AccessViolation 直接闪退（多次实证）。
                        // 修改器前端完全不需要该能力（读写走内存偏移即可），因此永久封死，避免任何调用把游戏搞崩。
                        return new Dictionary<string, object>
                        {
                            ["disabled"] = true,
                            ["error"] = "运行时反调（invoke）在 TCP 线程会闪退，已禁用；请用 read/write 直接改内存"
                        };
                    }

                case "ptr":
                    {
                        var cd = Engine.Find(S(a, "cls"));
                        return cd == null ? 0L : (long)cd.Ptr;
                    }

                default:
                    throw new Exception("unknown command: " + cmd);
            }
        }

        private static List<Dictionary<string, object>> Map(List<Engine.NodeHit> hits)
        {
            var list = new List<Dictionary<string, object>>();
            foreach (var h in hits)
                list.Add(new Dictionary<string, object> { ["ptr"] = h.Ptr, ["cls"] = h.Class });
            return list;
        }

        private static IntPtr ArgToNative(JsonElement el)
        {
            if (el.ValueKind == JsonValueKind.Object && el.TryGetProperty("ptr", out var pe))
            {
                var pb = Marshal.AllocHGlobal(8);
                Marshal.WriteInt64(pb, pe.GetInt64());
                return pb;
            }
            if (el.ValueKind == JsonValueKind.String)
            {
                IntPtr s = Il2.il2cpp_string_new(el.GetString());
                var box = Marshal.AllocHGlobal(IntPtr.Size);
                Marshal.WriteIntPtr(box, s);
                return box;
            }
            var buf = Marshal.AllocHGlobal(8);
            if (el.ValueKind == JsonValueKind.Number)
            {
                Marshal.WriteInt64(buf, (long)el.GetDouble());
                return buf;
            }
            if (el.ValueKind == JsonValueKind.True) { Marshal.WriteInt32(buf, 1); return buf; }
            if (el.ValueKind == JsonValueKind.False) { Marshal.WriteInt32(buf, 0); return buf; }
            Marshal.WriteIntPtr(buf, IntPtr.Zero);
            return buf;
        }
    }
}
