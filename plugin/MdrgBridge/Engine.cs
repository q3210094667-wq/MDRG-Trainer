using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace MdrgBridge
{
    internal sealed class FieldDesc
    {
        public string Name;
        public string TypeName;
        public int Offset;
        public bool Static;
        public int TypeEnum;
        public int Flags;
        public IntPtr Field;
        public IntPtr DeclKlass;
        public IntPtr ValueClass;   // for valuetype / class fields
        public int ValueSize;       // for valuetype fields
        public bool IsEnum;

        public string Kind
        {
            get
            {
                switch (TypeEnum)
                {
                    case 0x02: return "bool";
                    case 0x03: return "char";
                    case 0x04: return "sbyte";
                    case 0x05: return "byte";
                    case 0x06: return "int16";
                    case 0x07: return "uint16";
                    case 0x08: return "int32";
                    case 0x09: return "uint32";
                    case 0x0a: return "int64";
                    case 0x0b: return "uint64";
                    case 0x0c: return "float";
                    case 0x0d: return "double";
                    case 0x0e: return "string";
                    case 0x11: return IsEnum ? "enum" : "struct";
                    case 0x12: return "class";
                    case 0x14: return "class";
                    case 0x1d: return "array";
                    case 0x1c: return "class";
                    case 0x0f: return "ptr";
                    default: return "other";
                }
            }
        }
    }

    internal sealed class ClassDesc
    {
        public IntPtr Ptr;
        public string Namespace;
        public string Name;
        public string Full;
        public string Image;
        public List<FieldDesc> Fields;
    }

    internal static class Engine
    {
        private static bool _ready;
        private static IntPtr _domain;
        private static IntPtr _attachedThread;
        private static readonly object _lock = new object();

        internal static readonly Dictionary<string, ClassDesc> ClassesByName = new Dictionary<string, ClassDesc>(StringComparer.Ordinal);
        internal static readonly List<ClassDesc> Classes = new List<ClassDesc>();
        private static readonly Dictionary<IntPtr, List<FieldDesc>> _fieldCache = new Dictionary<IntPtr, List<FieldDesc>>();
        /// <summary>启动时枚举到的全部 il2cpp 类指针。用来判定指针是不是真对象，防止野指针被当成对象解引用把游戏打崩。</summary>
        internal static readonly HashSet<IntPtr> ClassPtrs = new HashSet<IntPtr>();
        private static readonly ClassCallback _classCb = OnClass;
        internal static string LastError = "";

        public static bool Ready => _ready;

        /// <summary>把当前线程挂到 IL2CPP 运行时上；未挂接的线程调用 il2cpp 接口行为未定义，可能直接杀进程。</summary>
        public static bool AttachCurrentThread()
        {
            try
            {
                if (_domain == IntPtr.Zero) return false;
                IntPtr t = Il2.il2cpp_thread_attach(_domain);
                if (t == IntPtr.Zero) return false;
                _threadLocal = t;
                return true;
            }
            catch { return false; }
        }

        /// <summary>通信线程退出前解挂，避免线程对象长期挂在 IL2CPP 域里。</summary>
        public static void DetachCurrentThread()
        {
            try
            {
                IntPtr t = _threadLocal;
                _threadLocal = IntPtr.Zero;
                if (t != IntPtr.Zero) Il2.il2cpp_thread_detach(t);
            }
            catch { }
        }

        [ThreadStatic] private static IntPtr _threadLocal;

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void ClassCallback(IntPtr klass, IntPtr userData);

        // 由 Harmony 钩子捕获的真实 GameVariables 实例指针
        public static long GvPtr;

        public static bool Init(out string error)
        {
            error = null;
            try
            {
                _domain = Il2.il2cpp_domain_get();
                if (_domain == IntPtr.Zero) { error = "il2cpp_domain_get returned null"; return false; }
                _attachedThread = Il2.il2cpp_thread_attach(_domain);

                IntPtr fn = Marshal.GetFunctionPointerForDelegate(_classCb);
                Il2.il2cpp_class_for_each(fn, IntPtr.Zero);
                GC.KeepAlive(_classCb);

                // Primary source: walk every image's class table (more complete than class_for_each).
                IntPtr dom = Il2.il2cpp_domain_get();
                UIntPtr asmCount;
                IntPtr asmArr = Il2.il2cpp_domain_get_assemblies(dom, out asmCount);
                int nAsm = (int)asmCount.ToUInt64();
                for (int i = 0; i < nAsm; i++)
                {
                    try
                    {
                        IntPtr asm = Marshal.ReadIntPtr(asmArr, i * IntPtr.Size);
                        IntPtr img = Il2.il2cpp_assembly_get_image(asm);
                        if (img == IntPtr.Zero) continue;
                        uint cnt = Il2.il2cpp_image_get_class_count(img);
                        for (uint j = 0; j < cnt; j++)
                        {
                            IntPtr k = Il2.il2cpp_image_get_class(img, j);
                            if (k == IntPtr.Zero) continue;
                            Register(k, Il2.Str(Il2.il2cpp_image_get_name(img)));
                        }
                    }
                    catch { }
                }

                if (Classes.Count == 0) { error = "no classes enumerated"; return false; }
                _ready = true;
                return true;
            }
            catch (Exception ex)
            {
                error = ex.GetType().Name + ": " + ex.Message;
                return false;
            }
        }

        private static void OnClass(IntPtr klass, IntPtr userData)
        {
            try
            {
                if (klass == IntPtr.Zero) return;
                Register(klass, Il2.ImageName(klass));
            }
            catch { }
        }

        private static void Register(IntPtr klass, string image)
        {
            ClassPtrs.Add(klass);
            string name = Il2.Str(Il2.il2cpp_class_get_name(klass));
            if (string.IsNullOrEmpty(name)) return;
            string ns = Il2.Str(Il2.il2cpp_class_get_namespace(klass));
            string full = string.IsNullOrEmpty(ns) ? name : ns + "." + name;
            if (ClassesByName.ContainsKey(full)) return;
            if (!string.IsNullOrEmpty(image) && image.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                image = image.Substring(0, image.Length - 4);
            var cd = new ClassDesc
            {
                Ptr = klass,
                Namespace = ns,
                Name = name,
                Full = full,
                Image = image,
            };
            Classes.Add(cd);
            ClassesByName[full] = cd;
        }

        public static ClassDesc Find(string full)
        {
            if (string.IsNullOrEmpty(full)) return null;
            if (ClassesByName.TryGetValue(full, out var cd)) return cd;
            // fallback: match by simple name
            string simple = full;
            int dot = full.LastIndexOf('.');
            if (dot >= 0) simple = full.Substring(dot + 1);
            foreach (var c in Classes)
                if (c.Name == simple) return c;
            return null;
        }

        public static IntPtr FindPtr(string full) => Find(full)?.Ptr ?? IntPtr.Zero;

        /// <summary>为 il2cpp_runtime_invoke 准备一个 IntPtr/引用参数槽（8 字节）。</summary>
        public static IntPtr AllocArg(IntPtr value)
        {
            IntPtr p = Marshal.AllocHGlobal(IntPtr.Size);
            Marshal.WriteIntPtr(p, value);
            return p;
        }

        public static void FreeArg(IntPtr p)
        {
            try { if (p != IntPtr.Zero) Marshal.FreeHGlobal(p); } catch { }
        }

        public static List<FieldDesc> Fields(IntPtr klass)
        {
            lock (_lock)
            {
                if (_fieldCache.TryGetValue(klass, out var cached)) return cached;
            }
            var list = new List<FieldDesc>();
            CollectFields(klass, list, 0);
            lock (_lock) { _fieldCache[klass] = list; }
            return list;
        }

        private static void CollectFields(IntPtr klass, List<FieldDesc> outList, int depth)
        {
            if (klass == IntPtr.Zero || depth > 12) return;
            IntPtr iter = IntPtr.Zero;
            while (true)
            {
                IntPtr f;
                try { f = Il2.il2cpp_class_get_fields(klass, ref iter); }
                catch { break; }
                if (f == IntPtr.Zero) break;
                try
                {
                    var fd = new FieldDesc
                    {
                        Field = f,
                        DeclKlass = klass,
                        Name = Il2.Str(Il2.il2cpp_field_get_name(f)),
                        Offset = Il2.il2cpp_field_get_offset(f),
                        Flags = Il2.il2cpp_field_get_flags(f),
                    };
                    fd.Static = (fd.Flags & 0x10) != 0;
                    IntPtr t = Il2.il2cpp_field_get_type(f);
                    fd.TypeEnum = Il2.il2cpp_type_get_type(t);
                    fd.TypeName = Il2.TypeName(t);
                    if (fd.TypeEnum == 0x11 || fd.TypeEnum == 0x12)
                    {
                        IntPtr vc = Il2.il2cpp_class_from_type(t);
                        fd.ValueClass = vc;
                        if (vc != IntPtr.Zero && Il2.il2cpp_class_is_enum(vc) != 0)
                        {
                            fd.IsEnum = true;
                            IntPtr bt = Il2.il2cpp_class_enum_basetype(vc);
                            if (bt != IntPtr.Zero) fd.TypeEnum = Il2.il2cpp_type_get_type(bt);
                        }
                        if (Il2.il2cpp_class_is_valuetype(vc) != 0 && !fd.IsEnum)
                        {
                            uint align;
                            fd.ValueSize = Il2.il2cpp_class_value_size(vc, out align);
                        }
                    }
                    if (string.IsNullOrEmpty(fd.Name)) continue;
                    outList.Add(fd);
                }
                catch { }
            }
            IntPtr parent;
            try { parent = Il2.il2cpp_class_get_parent(klass); } catch { parent = IntPtr.Zero; }
            CollectFields(parent, outList, depth + 1);
        }

        public static FieldDesc Field(IntPtr klass, string name)
        {
            foreach (var fd in Fields(klass))
                if (string.Equals(fd.Name, name, StringComparison.Ordinal)) return fd;
            // try raw api (works for statics too)
            IntPtr f = Il2.il2cpp_class_get_field_from_name(klass, name);
            if (f == IntPtr.Zero) return null;
            foreach (var fd in Fields(klass))
                if (fd.Field == f) return fd;
            return null;
        }

        internal static long StaticBase(IntPtr klass)
        {
            IntPtr p = Il2.il2cpp_class_get_static_field_data(klass);
            return p.ToInt64();
        }

        internal static IntPtr Addr(IntPtr obj, FieldDesc fd)
        {
            if (fd.Static)
            {
                long sb = StaticBase(fd.DeclKlass != IntPtr.Zero ? fd.DeclKlass : IntPtr.Zero);
                if (sb == 0) return IntPtr.Zero;
                return new IntPtr(sb + fd.Offset);
            }
            if (obj == IntPtr.Zero) return IntPtr.Zero;
            return new IntPtr(obj.ToInt64() + fd.Offset);
        }

        // ---------- value IO ----------
        public static object ReadValue(IntPtr addr, FieldDesc fd)
        {
            if (addr == IntPtr.Zero) return null;
            if (!IsReadable(addr.ToInt64(), 8)) return null;
            switch (fd.TypeEnum)
            {
                case 0x02: return Marshal.ReadByte(addr) != 0;
                case 0x03: return (char)Marshal.ReadInt16(addr);
                case 0x04: return (sbyte)Marshal.ReadByte(addr);
                case 0x05: return Marshal.ReadByte(addr);
                case 0x06: return Marshal.ReadInt16(addr);
                case 0x07: return (ushort)Marshal.ReadInt16(addr);
                case 0x08: return Marshal.ReadInt32(addr);
                case 0x09: return (uint)Marshal.ReadInt32(addr);
                case 0x0a: return Marshal.ReadInt64(addr);
                case 0x0b: return (ulong)Marshal.ReadInt64(addr);
                case 0x0c: return BitConverter.Int32BitsToSingle(Marshal.ReadInt32(addr));
                case 0x0d: return BitConverter.Int64BitsToDouble(Marshal.ReadInt64(addr));
                case 0x0e:
                    {
                        IntPtr s = Marshal.ReadIntPtr(addr);
                        if (s == IntPtr.Zero) return null;
                        if (!IsReadable(s.ToInt64(), 24)) return "<bad-string>";
                        return Il2.ReadString(s);
                    }
                case 0x11:
                    {
                        if (fd.IsEnum) return Marshal.ReadInt32(addr);
                        return new StructRef(addr, fd.ValueSize);
                    }
                default:
                    {
                        IntPtr p = Marshal.ReadIntPtr(addr);
                        return p == IntPtr.Zero ? null : (object)p.ToInt64();
                    }
            }
        }

        /// <summary>判断区间是否落在已提交且可读的内存里；所有指针解引用前都必须先过这一关，否则会 AV 崩线程。</summary>
        public static bool IsReadable(long addr, int len)
        {
            if (addr < 0x10000) return false;
            long end = addr + Math.Max(len, 8);
            long cur = addr;
            int mbiSize = Marshal.SizeOf(typeof(MEMORY_BASIC_INFORMATION));
            while (cur < end)
            {
                MEMORY_BASIC_INFORMATION mbi;
                if (VirtualQuery(new IntPtr(cur), out mbi, new IntPtr(mbiSize)) == IntPtr.Zero) return false;
                if (mbi.State != MEM_COMMIT) return false;
                if ((mbi.Protect & PAGE_GUARD) != 0 || mbi.Protect == PAGE_NOACCESS) return false;
                if ((mbi.Protect & 0x02) == 0 && (mbi.Protect & 0x04) == 0 && (mbi.Protect & 0x08) == 0 &&
                    (mbi.Protect & 0x20) == 0 && (mbi.Protect & 0x40) == 0 && (mbi.Protect & 0x80) == 0)
                    return false;
                long next = mbi.BaseAddress.ToInt64() + mbi.RegionSize.ToInt64();
                if (next <= cur) return false;
                cur = next;
            }
            return true;
        }

        /// <summary>指针是否等于启动时枚举到的某个 il2cpp 类。野指针/释放后的对象都会在这里被拦掉。</summary>
        public static bool IsKnownClass(IntPtr klass)
        {
            if (klass == IntPtr.Zero) return false;
            if ((klass.ToInt64() & 7) != 0) return false;          // 类指针必然 8 字节对齐，未对齐一定是垃圾
            if (ClassPtrs.Contains(klass)) return true;
            // 泛型实例化/新加载的程序集可能不在初始快照里，退一步做内存可读性检查
            return IsReadable(klass.ToInt64(), 0x20);
        }

        /// <summary>判断区间是否可写（写操作必须单独校验：只读页/代码页可读但一写就抛保护异常）。</summary>
        public static bool IsWritable(long addr, int len)
        {
            if (addr < 0x10000) return false;
            long end = addr + Math.Max(len, 8);
            long cur = addr;
            int mbiSize = Marshal.SizeOf(typeof(MEMORY_BASIC_INFORMATION));
            while (cur < end)
            {
                MEMORY_BASIC_INFORMATION mbi;
                if (VirtualQuery(new IntPtr(cur), out mbi, new IntPtr(mbiSize)) == IntPtr.Zero) return false;
                if (mbi.State != MEM_COMMIT) return false;
                if ((mbi.Protect & PAGE_GUARD) != 0 || mbi.Protect == PAGE_NOACCESS) return false;
                // 0x04 READWRITE、0x08 WRITECOPY、0x40 EXECUTE_READWRITE、0x80 EXECUTE_WRITECOPY
                if ((mbi.Protect & 0x04) == 0 && (mbi.Protect & 0x08) == 0 &&
                    (mbi.Protect & 0x40) == 0 && (mbi.Protect & 0x80) == 0) return false;
                long next = mbi.BaseAddress.ToInt64() + mbi.RegionSize.ToInt64();
                if (next <= cur) return false;
                cur = next;
            }
            return true;
        }

        /// <summary>对象指针是否仍然有效（可读 + 对象头里的类指针仍是已知类）。写操作前必查。</summary>
        public static bool IsLiveObject(long obj)
        {
            if (obj < 0x10000) return false;
            if (!IsReadable(obj, 0x10)) return false;
            return IsKnownClass(Marshal.ReadIntPtr(new IntPtr(obj)));
        }

        public static int FieldWriteSize(int typeEnum)
        {
            switch (typeEnum)
            {
                case 0x02: case 0x04: case 0x05: return 1;
                case 0x03: case 0x06: case 0x07: return 2;
                case 0x08: case 0x09: case 0x0c: case 0x12: case 0x14: return 4;
                default: return 8;
            }
        }

        public static bool WriteValue(IntPtr addr, FieldDesc fd, string text)
        {
            if (addr == IntPtr.Zero) return false;
            string s = (text ?? "").Trim();
            int size = FieldWriteSize(fd.TypeEnum);
            // 写之前必须先确认这段内存真的可写，否则页保护异常会直接崩掉通信线程甚至游戏
            if (!IsWritable(addr.ToInt64(), size)) return false;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            try
            {
                switch (fd.TypeEnum)
                {
                    case 0x02: Marshal.WriteByte(addr, (byte)(ParseBool(s) ? 1 : 0)); return true;
                    case 0x03: Marshal.WriteInt16(addr, (short)(s.Length > 0 ? s[0] : 0)); return true;
                    case 0x04:
                        {
                            long v = long.Parse(s, inv);
                            if (v < sbyte.MinValue || v > sbyte.MaxValue) return false;
                            Marshal.WriteByte(addr, (byte)(sbyte)v); return true;
                        }
                    case 0x05:
                        {
                            ulong v = ulong.Parse(s, inv);
                            if (v > byte.MaxValue) return false;
                            Marshal.WriteByte(addr, (byte)v); return true;
                        }
                    case 0x06:
                        {
                            long v = long.Parse(s, inv);
                            if (v < short.MinValue || v > short.MaxValue) return false;
                            Marshal.WriteInt16(addr, (short)v); return true;
                        }
                    case 0x07:
                        {
                            ulong v = ulong.Parse(s, inv);
                            if (v > ushort.MaxValue) return false;
                            Marshal.WriteInt16(addr, (short)(ushort)v); return true;
                        }
                    case 0x08:
                        {
                            double v = Math.Round(double.Parse(s, inv));
                            if (v < int.MinValue || v > int.MaxValue) return false;
                            Marshal.WriteInt32(addr, (int)v); return true;
                        }
                    case 0x09:
                        {
                            ulong v = ulong.Parse(s, inv);
                            if (v > uint.MaxValue) return false;
                            Marshal.WriteInt32(addr, (int)(uint)v); return true;
                        }
                    case 0x0a:
                        Marshal.WriteInt64(addr, (long)Math.Round(double.Parse(s, inv))); return true;
                    case 0x0b:
                        {
                            double d = double.Parse(s, inv);
                            if (d < 0) return false;
                            Marshal.WriteInt64(addr, (long)d); return true;
                        }
                    case 0x0c:
                        {
                            // NaN / Infinity 一旦写进状态值，游戏里所有 <>= 判定都会变成 false，
                            // 界面百分比换算也会炸（能把游戏卡死），这种值一律拒绝。
                            double d = double.Parse(s, inv);
                            if (double.IsNaN(d) || double.IsInfinity(d)) return false;
                            Marshal.WriteInt32(addr, BitConverter.SingleToInt32Bits((float)d)); return true;
                        }
                    case 0x0d:
                        {
                            double d = double.Parse(s, inv);
                            if (double.IsNaN(d) || double.IsInfinity(d)) return false;
                            Marshal.WriteInt64(addr, BitConverter.DoubleToInt64Bits(d)); return true;
                        }
                    case 0x0e:
                        {
                            // 字符串写入已在上层拒绝：跨线程 il2cpp_string_new + 覆盖引用，风险远大于收益
                            return false;
                        }
                    default:
                        return false;
                }
            }
            catch { return false; }
        }

        private static bool ParseBool(string s)
        {
            if (s == "1" || s.Equals("true", StringComparison.OrdinalIgnoreCase) || s == "是" || s == "开") return true;
            return false;
        }

        /// <summary>十六进制转储任意地址的原始字节（只做纯内存读取，不解引用任何指针，最安全）。</summary>
        public static string HexDump(long addr, int off, int len)
        {
            if (len <= 0 || len > 8192) len = 512;
            var sb = new StringBuilder();
            try
            {
                if (!IsReadable(addr + off, len)) return "ERR:unreadable";
                var buf = new byte[len];
                Marshal.Copy(new IntPtr(addr + off), buf, 0, len);
                sb.Append(BitConverter.ToString(buf).Replace("-", ""));
            }
            catch (Exception ex) { sb.Append("ERR:").Append(ex.Message); }
            return sb.ToString();
        }

        /// <summary>在进程可写内存中按数值扫描（int32 / float / int64 / double），实现经典修改器的首次扫描。</summary>
        public static Dictionary<string, object> ScanValue(string type, string value, int maxHits, long maxBytes)
        {
            var hits = new List<long>();
            long total = 0;
            int size = (type == "f8" || type == "i8") ? 8 : 4;
            byte[] pat;
            if (type == "f4") pat = BitConverter.GetBytes(float.Parse(value, System.Globalization.CultureInfo.InvariantCulture));
            else if (type == "f8") pat = BitConverter.GetBytes(double.Parse(value, System.Globalization.CultureInfo.InvariantCulture));
            else if (type == "i8") pat = BitConverter.GetBytes(long.Parse(value));
            else pat = BitConverter.GetBytes(int.Parse(value));

            long scanned = 0;
            IntPtr addr = new IntPtr(0x10000);
            IntPtr maxAddr = new IntPtr(0x00007FFFFFFF0000L);
            int mbiSize = Marshal.SizeOf(typeof(MEMORY_BASIC_INFORMATION));
            while (addr.ToInt64() < maxAddr.ToInt64() && scanned < maxBytes)
            {
                MEMORY_BASIC_INFORMATION mbi;
                if (VirtualQuery(addr, out mbi, new IntPtr(mbiSize)) == IntPtr.Zero) break;
                long baseAddr = mbi.BaseAddress.ToInt64();
                long size2 = mbi.RegionSize.ToInt64();
                if (size2 <= 0) break;
                long next = baseAddr + size2;
                bool readable = mbi.State == MEM_COMMIT && (mbi.Protect & PAGE_GUARD) == 0 &&
                                (mbi.Protect == PAGE_READWRITE || mbi.Protect == PAGE_WRITECOPY ||
                                 mbi.Protect == PAGE_EXECUTE_READWRITE || mbi.Protect == PAGE_EXECUTE_WRITECOPY);
                if (readable && size2 <= 512L * 1024 * 1024)
                {
                    int len = (int)size2;
                    var buf = new byte[len];
                    try
                    {
                        Marshal.Copy(new IntPtr(baseAddr), buf, 0, len);
                        scanned += len;
                        for (int off = 0; off + size <= len; off += 4)
                        {
                            bool eq = true;
                            for (int k = 0; k < size; k++) { if (buf[off + k] != pat[k]) { eq = false; break; } }
                            if (!eq) continue;
                            total++;
                            if (hits.Count < maxHits) hits.Add(baseAddr + off);
                        }
                    }
                    catch { }
                }
                if (next <= baseAddr) break;
                addr = new IntPtr(next);
            }
            return new Dictionary<string, object> { ["total"] = total, ["hits"] = hits, ["scanned"] = scanned };
        }

        // ---------- object graph ----------
        public sealed class NodeHit
        {
            public long Ptr;
            public string Class;
        }

        // ---------- raw memory scan ----------
        [StructLayout(LayoutKind.Sequential)]
        private struct MEMORY_BASIC_INFORMATION
        {
            public IntPtr BaseAddress;
            public IntPtr AllocationBase;
            public uint AllocationProtect;
            public ushort PartitionId;
            public IntPtr RegionSize;
            public uint State;
            public uint Protect;
            public uint Type;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr VirtualQuery(IntPtr lpAddress, out MEMORY_BASIC_INFORMATION lpBuffer, IntPtr dwLength);

        private const uint MEM_COMMIT = 0x1000;
        private const uint PAGE_GUARD = 0x100;
        private const uint PAGE_NOACCESS = 0x01;
        private const uint PAGE_READWRITE = 0x04;
        private const uint PAGE_WRITECOPY = 0x08;
        private const uint PAGE_EXECUTE_READWRITE = 0x40;
        private const uint PAGE_EXECUTE_WRITECOPY = 0x80;

        /// <summary>扫描整个进程可写内存，找出所有 IL2CPP 对象头（首字段 = class 指针）命中目标类的实例。
        /// 不依赖 Unity API、不需要主线程，因此不会让游戏崩溃。</summary>
        public static List<NodeHit> ScanInstances(string className, int maxHits, long maxBytes = 3L * 1024 * 1024 * 1024)
        {
            var results = new List<NodeHit>();
            ClassDesc target = Find(className);
            if (target == null) return results;

            var wanted = new HashSet<long> { target.Ptr.ToInt64() };
            foreach (var c in Classes)
            {
                IntPtr p = c.Ptr; int guard = 0;
                while (p != IntPtr.Zero && guard++ < 32)
                {
                    if (p == target.Ptr) { wanted.Add(c.Ptr.ToInt64()); break; }
                    try { p = Il2.il2cpp_class_get_parent(p); } catch { break; }
                }
            }

            var seen = new HashSet<long>();
            long scanned = 0;
            IntPtr addr = new IntPtr(0x10000);
            IntPtr maxAddr = new IntPtr(0x00007FFFFFFF0000L);
            int mbiSize = Marshal.SizeOf(typeof(MEMORY_BASIC_INFORMATION));

            while (addr.ToInt64() < maxAddr.ToInt64() && scanned < maxBytes && results.Count < maxHits)
            {
                MEMORY_BASIC_INFORMATION mbi;
                if (VirtualQuery(addr, out mbi, new IntPtr(mbiSize)) == IntPtr.Zero) break;
                long baseAddr = mbi.BaseAddress.ToInt64();
                long size = mbi.RegionSize.ToInt64();
                if (size <= 0) break;
                long next = baseAddr + size;

                bool readable = mbi.State == MEM_COMMIT && (mbi.Protect & PAGE_GUARD) == 0 &&
                                (mbi.Protect == PAGE_READWRITE || mbi.Protect == PAGE_WRITECOPY ||
                                 mbi.Protect == PAGE_EXECUTE_READWRITE || mbi.Protect == PAGE_EXECUTE_WRITECOPY);
                if (readable && size <= 512L * 1024 * 1024)
                {
                    int len = (int)size;
                    var buf = new byte[len];
                    try
                    {
                        Marshal.Copy(new IntPtr(baseAddr), buf, 0, len);
                        scanned += len;
                        for (int off = 0; off + 32 <= len; off += 8)
                        {
                            long word = BitConverter.ToInt64(buf, off);
                            if (word == 0 || !wanted.Contains(word)) continue;
                            // 真实 IL2CPP 对象：+0 = klass 指针，+8 = 同步块/monitor（通常为 0）
                            if (BitConverter.ToInt64(buf, off + 8) != 0) continue;
                            long objAddr = baseAddr + off;
                            if (seen.Add(objAddr) && results.Count < maxHits)
                                results.Add(new NodeHit { Ptr = objAddr, Class = target.Name });
                        }
                    }
                    catch { }
                }
                if (next <= baseAddr) break;
                addr = new IntPtr(next);
            }
            return results;
        }

        /// <summary>Walk the live object graph from every static reference and collect objects of the wanted class.</summary>
        public static List<NodeHit> FindInstances(string className, int maxHits, int maxNodes, int maxDepth, long startPtr = 0)
        {
            var results = new List<NodeHit>();
            ClassDesc target = Find(className);
            if (target == null) return results;
            var wanted = new HashSet<IntPtr> { target.Ptr };
            // include subclasses by walking the parent chain manually (no fragile bool marshalling)
            foreach (var c in Classes)
            {
                IntPtr p = c.Ptr; int guard = 0;
                while (p != IntPtr.Zero && guard++ < 32)
                {
                    if (p == target.Ptr) { wanted.Add(c.Ptr); break; }
                    try { p = Il2.il2cpp_class_get_parent(p); } catch { break; }
                }
            }

            var seen = new HashSet<long>();
            var queue = new Queue<(long ptr, int depth)>();
            int nodes = 0;
            var sw = System.Diagnostics.Stopwatch.StartNew();

            foreach (var c in Classes)
            {
                if (c.Image != "GameAssembly" && c.Image != "Assembly-CSharp" && c.Image != "Fungus") continue;
                List<FieldDesc> fs;
                try { fs = Fields(c.Ptr); } catch { continue; }
                foreach (var fd in fs)
                {
                    if (!fd.Static) continue;
                    if (fd.TypeEnum != 0x12 && fd.TypeEnum != 0x1d && fd.TypeEnum != 0x14 && fd.TypeEnum != 0x1c) continue;
                    IntPtr a = Addr(IntPtr.Zero, fd);
                    if (a == IntPtr.Zero) continue;
                    IntPtr v;
                    if (!IsReadable(a.ToInt64(), IntPtr.Size)) continue;   // 静态槽地址可能落在未提交页
                    try { v = Marshal.ReadIntPtr(a); } catch { continue; }
                    if (v == IntPtr.Zero) continue;
                    if (seen.Add(v.ToInt64())) queue.Enqueue((v.ToInt64(), 0));
                }
            }

            if (startPtr != 0 && seen.Add(startPtr))
                queue.Enqueue((startPtr, 0));

            while (queue.Count > 0)
            {
                if (nodes++ > maxNodes || sw.ElapsedMilliseconds > 4000) break;
                var (ptr, depth) = queue.Dequeue();
                if (ptr == 0) continue;
                IntPtr obj = new IntPtr(ptr);
                if (!IsReadable(ptr, 0x10)) continue;
                IntPtr klass;
                try { klass = Il2.il2cpp_object_get_class(obj); } catch { continue; }
                if (klass == IntPtr.Zero || !IsKnownClass(klass)) continue;

                if (wanted.Contains(klass) && results.Count < maxHits)
                    results.Add(new NodeHit { Ptr = ptr, Class = Il2.ClassName(klass) });

                if (depth >= maxDepth) continue;
                List<FieldDesc> fields;
                try { fields = Fields(klass); } catch { continue; }
                foreach (var fd in fields)
                {
                    if (fd.Static) continue;
                    if (fd.TypeEnum != 0x12 && fd.TypeEnum != 0x1d && fd.TypeEnum != 0x14 && fd.TypeEnum != 0x1c) continue;
                    IntPtr v;
                    if (!IsReadable(obj.ToInt64() + fd.Offset, IntPtr.Size)) continue;  // 对象可能在遍历中被回收/搬迁
                    try { v = Marshal.ReadIntPtr(obj + fd.Offset); } catch { continue; }
                    if (v == IntPtr.Zero) continue;
                    long key = v.ToInt64();
                    if (key < 0x10000) continue;
                    if (seen.Add(key)) queue.Enqueue((key, depth + 1));
                }
            }
            return results;
        }

        public static List<NodeHit> StaticRefs(string imageFilter)
        {
            var list = new List<NodeHit>();
            foreach (var c in Classes)
            {
                if (!string.IsNullOrEmpty(imageFilter) && c.Image != imageFilter) continue;
                List<FieldDesc> fs;
                try { fs = Fields(c.Ptr); } catch { continue; }
                foreach (var fd in fs)
                {
                    if (!fd.Static) continue;
                    if (fd.TypeEnum != 0x12 && fd.TypeEnum != 0x1d && fd.TypeEnum != 0x14 && fd.TypeEnum != 0x1c) continue;
                    IntPtr a = Addr(IntPtr.Zero, fd);
                    if (a == IntPtr.Zero) continue;
                    IntPtr v;
                    if (!IsReadable(a.ToInt64(), IntPtr.Size)) continue;
                    try { v = Marshal.ReadIntPtr(a); } catch { continue; }
                    if (v == IntPtr.Zero) continue;
                    // 静态引用可能指向已释放对象：先验对象头，避免在已回收地址上取类名
                    if (!IsLiveObject(v.ToInt64())) continue;
                    string cn;
                    try { cn = Il2.ClassName(Il2.il2cpp_object_get_class(v)); } catch { cn = "?"; }
                    list.Add(new NodeHit { Ptr = v.ToInt64(), Class = c.Full + "::" + fd.Name + " => " + cn });
                }
            }
            return list;
        }

        public sealed class StructRef
        {
            public IntPtr Addr;
            public int Size;
            public StructRef(IntPtr a, int s) { Addr = a; Size = s; }
        }

        // ---------- collections ----------
        public static List<object> ReadCollection(IntPtr obj, out string kind)
        {
            kind = "";
            var items = new List<object>();
            if (obj == IntPtr.Zero) return items;
            if (!IsReadable(obj.ToInt64(), 0x30)) { kind = "invalid"; return items; }   // List/Dictionary 的 _size/_count 在 0x18~0x20
            IntPtr klass = Il2.il2cpp_object_get_class(obj);
            if (!IsKnownClass(klass)) { kind = "invalid"; return items; }
            string cn = Il2.Str(Il2.il2cpp_class_get_name(klass));
            kind = cn;

            if (cn == "SortedDictionary`2")
            {
                // SortedDictionary 内部是 _root 红黑树，没有 Dictionary 的 _entries/_count。
                // 以前误用 Dictionary 的字段布局去解析，结果恒为空列表，看起来像「集合里没东西」。
                kind = "SortedDictionary`2（不支持展开）";
                return items;
            }

            if (cn == "List`1" || cn == "IList`1")
            {
                var fItems = Field(klass, "_items");
                var fSize = Field(klass, "_size");
                if (fSize != null)
                {
                    int n = Marshal.ReadInt32(obj + fSize.Offset);
                    if (n < 0 || n > 1_000_000) n = 0;      // 主线程并发扩容时可能读到脏长度
                    if (fItems != null)
                    {
                        IntPtr arr = Marshal.ReadIntPtr(obj + fItems.Offset);
                        items.AddRange(ReadArrayItems(arr, n));
                    }
                }
                return items;
            }
            if (cn == "Dictionary`2")
            {
                var fEntries = Field(klass, "_entries");
                var fCount = Field(klass, "_count");
                if (fEntries != null && fCount != null)
                {
                    int n = Marshal.ReadInt32(obj + fCount.Offset);
                    if (n < 0 || n > 1_000_000) n = 0;
                    IntPtr arr = Marshal.ReadIntPtr(obj + fEntries.Offset);
                    if (arr != IntPtr.Zero && IsReadable(arr.ToInt64(), 0x20))
                    {
                        int len = Il2.il2cpp_array_length(arr);
                        int esz = ArrayElementSize(arr);
                        IntPtr entryKlass = IntPtr.Zero;
                        try { entryKlass = Il2.il2cpp_class_get_element_class(Il2.il2cpp_object_get_class(arr)); } catch { }
                        var kField = entryKlass != IntPtr.Zero ? Field(entryKlass, "key") : null;
                        var vField = entryKlass != IntPtr.Zero ? Field(entryKlass, "value") : null;
                        // 字典扩容/删除后会留下 hashCode = -1 的空闲槽，直接按 _count 取会把它们当成有效项
                        var hField = entryKlass != IntPtr.Zero ? Field(entryKlass, "hashCode") : null;
                        for (int i = 0; i < n && i < len; i++)
                        {
                            IntPtr ep = new IntPtr(arr.ToInt64() + Il2.ArrayDataOffset + i * esz);
                            if (hField != null)
                            {
                                int h;
                                try { h = Marshal.ReadInt32(new IntPtr(ep.ToInt64() + hField.Offset)); } catch { continue; }
                                if (h < 0) continue;
                            }
                            object k = kField != null ? ReadValue(new IntPtr(ep.ToInt64() + kField.Offset), kField)
                                                      : ReadUnknown(ep + 8, null);
                            object v = vField != null ? ReadValue(new IntPtr(ep.ToInt64() + vField.Offset), vField) : null;
                            items.Add(new DictionaryEntry(k, v));
                        }
                    }
                }
                return items;
            }
            if (cn.EndsWith("[]"))
            {
                items.AddRange(ReadArrayItems(obj, Il2.il2cpp_array_length(obj)));
                return items;
            }
            return items;
        }

        internal static int ArrayElementSize(IntPtr arr)
        {
            try
            {
                if (arr == IntPtr.Zero || !IsReadable(arr.ToInt64(), 0x20)) return 8;
                IntPtr k = Il2.il2cpp_object_get_class(arr);
                if (!IsKnownClass(k)) return 8;
                return Il2.il2cpp_array_element_size(k);
            }
            catch { return 8; }
        }

        private static List<object> ReadArrayItems(IntPtr arr, int limit)
        {
            var list = new List<object>();
            if (arr == IntPtr.Zero) return list;
            if (!IsReadable(arr.ToInt64(), 0x20)) return list;
            int len = Il2.il2cpp_array_length(arr);
            if (len < 0) return list;
            // 长度字段可能读到脏值（数组正被替换/GC 搬迁），必须和真实可读范围对齐后再遍历。
            if (len > 200000) len = 200000;
            if (limit < 0) limit = 0;
            if (limit < len) len = limit;
            int eszChk = Math.Max(1, ArrayElementSize(arr));
            long need = (long)len * eszChk;
            const long cap = 32L * 1024 * 1024;
            if (need > cap)
            {
                // 关键：截断校验长度时必须同步缩小元素个数，否则只验了前 32MB、循环却按原 len 往后读，越界即 AV
                need = cap;
                len = (int)(cap / eszChk);
            }
            if (len <= 0) return list;
            if (!IsReadable(arr.ToInt64() + Il2.ArrayDataOffset, (int)need)) return list;
            int esz = eszChk;
            IntPtr elemKlass = IntPtr.Zero;
            try { elemKlass = Il2.il2cpp_class_get_element_class(Il2.il2cpp_object_get_class(arr)); } catch { }
            bool elemIsValue = elemKlass != IntPtr.Zero && Il2.il2cpp_class_is_valuetype(elemKlass) != 0;
            for (int i = 0; i < len; i++)
            {
                IntPtr p = new IntPtr(arr.ToInt64() + Il2.ArrayDataOffset + i * esz);
                if (elemIsValue)
                    list.Add(ReadUnknown(p, null, elemKlass));
                else
                    list.Add(ReadUnknown(p, null));
            }
            return list;
        }

        /// <summary>Read a slot whose static type is unknown: use the runtime class hint when available.</summary>
        internal static object ReadUnknown(IntPtr addr, FieldDesc fd, IntPtr klassHint = default)
        {
            if (fd != null) return ReadValue(addr, fd);
            // 这里的地址可能来自并发变更的集合（GC 刚回收、数组刚被替换），先验证再解引用，
            // 否则 Marshal.ReadInt32 撞到未提交页会直接 AV 杀掉游戏进程。
            if (addr == IntPtr.Zero || !IsReadable(addr.ToInt64(), 8)) return null;
            if (klassHint != IntPtr.Zero)
            {
                if (Il2.il2cpp_class_is_enum(klassHint) != 0) return Marshal.ReadInt32(addr);
                if (Il2.il2cpp_class_is_valuetype(klassHint) != 0)
                {
                    string cn = Il2.Str(Il2.il2cpp_class_get_name(klassHint));
                    uint align;
                    int size = Il2.il2cpp_class_value_size(klassHint, out align);
                    if (cn == "Vector3" || cn == "Vector2" || cn == "Color" || cn == "Quaternion")
                    {
                        int n = Math.Min(4, Math.Max(1, size / 4));
                        var vals = new double[n];
                        for (int i = 0; i < n; i++)
                            vals[i] = Math.Round(BitConverter.Int32BitsToSingle(Marshal.ReadInt32(addr + i * 4)), 3);
                        return vals;
                    }
                    return size <= 8 ? (object)Marshal.ReadInt64(addr) : new StructRef(addr, size);
                }
            }
            IntPtr p = Marshal.ReadIntPtr(addr);
            return p == IntPtr.Zero ? null : (object)p.ToInt64();
        }

        internal sealed class DictionaryEntry
        {
            public readonly object Key;
            public readonly object Value;
            public DictionaryEntry(object k, object v) { Key = k; Value = v; }
        }

        public static int ArrayLength(IntPtr arr) => Il2.il2cpp_array_length(arr);
    }
}