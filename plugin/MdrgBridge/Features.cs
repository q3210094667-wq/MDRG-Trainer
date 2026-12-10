using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace MdrgBridge
{
    // 成就 / 存档容器功能。全部走“主线程队列”，避免在 TCP 线程上碰 Unity 对象导致崩溃。
    internal static class Features
    {
        private static readonly Queue<Action> _q = new Queue<Action>();
        private static readonly object _lk = new object();
        private static int _pumping;

        public static void Enqueue(Action a) { lock (_lk) _q.Enqueue(a); }

        // 由 Harmony 后置补丁在 Unity 主线程上调用；每帧只做一个动作，避免重入与瞬时堆积
        public static void Pump()
        {
            if (_q.Count == 0) return;
            if (System.Threading.Interlocked.CompareExchange(ref _pumping, 1, 0) != 0) return;
            try
            {
                Action act;
                lock (_lk)
                {
                    if (_q.Count == 0) return;
                    act = _q.Dequeue();
                }
                try { act(); }
                catch (Exception ex) { BridgeHost.LogLine("mainthread action failed: " + ex.Message); }
            }
            finally { System.Threading.Volatile.Write(ref _pumping, 0); }
        }

        // ---------- 底层读取 ----------
        // 这些地址全部来自“按固定偏移解析 HashSet 内部结构”，一旦拿到的不是预期对象就是垃圾指针，
        // 不做可读性校验会读到未映射页 -> AccessViolation -> 整个游戏进程直接消失。
        private static long R8(long addr)
        {
            if (!Engine.IsReadable(addr, 8)) return 0;
            return Marshal.ReadInt64(new IntPtr(addr));
        }

        private static int R4(long addr)
        {
            if (!Engine.IsReadable(addr, 4)) return 0;
            return Marshal.ReadInt32(new IntPtr(addr));
        }

        private static string ReadStr(long p)
        {
            if (p < 0x10000) return null;
            int len = R4(p + 16);
            if (len < 0 || len > 512) return null;
            if (len == 0) return string.Empty;
            if (!Engine.IsReadable(p + 20, len * 2)) return null;
            return Marshal.PtrToStringUni(new IntPtr(p + 20), len);
        }

        private static long StaticPtr(string cls, string field)
        {
            var cd = Engine.Find(cls);
            if (cd == null) return 0;
            foreach (var fd in Engine.Fields(cd.Ptr))
            {
                if (!fd.Static || fd.Name != field) continue;
                try
                {
                    if (Engine.StaticBase(fd.DeclKlass) == 0) return 0;
                    IntPtr addr = Engine.Addr(IntPtr.Zero, fd);
                    object v = Engine.ReadValue(addr, fd);
                    if (v == null) return 0;
                    return Convert.ToInt64(v);
                }
                catch { return 0; }
            }
            return 0;
        }

        private static long FieldPtr(long obj, string cls, string field)
        {
            if (obj == 0) return 0;
            var cd = Engine.Find(cls);
            if (cd == null) return 0;
            foreach (var fd in Engine.Fields(cd.Ptr))
            {
                if (fd.Static || fd.Name != field) continue;
                try
                {
                    IntPtr addr = Engine.Addr(new IntPtr(obj), fd);
                    object v = Engine.ReadValue(addr, fd);
                    if (v == null) return 0;
                    return Convert.ToInt64(v);
                }
                catch { return 0; }
            }
            return 0;
        }

        private static long SaveContainerPtr()
        {
            long inst = StaticPtr("SaveSingleton", "_instance");
            if (inst < 0x10000) return 0;
            return FieldPtr(inst, "SaveSingleton", "saveContainer");
        }

        // 读取 HashSet<string> 内部的 _slots，拿全部已解锁 id（不调用任何游戏方法）
        private static List<string> UnlockedIds(long sc)
        {
            var list = new List<string>();
            long hs = FieldPtr(sc, "SaveContainer", "achievements");
            if (hs == 0) return list;
            long slots = R8(hs + 24);
            int lastIndex = R4(hs + 36);
            if (slots == 0 || lastIndex < 0 || lastIndex > 200000) return list;
                        for (int i = 0; i <= lastIndex; i++)
            {
                long b = slots + 32 + i * 16;
                int hash = R4(b);
                if (hash < 0) continue;
                long vp = R8(b + 8);
                if (vp < 0x10000) continue;
                var s = ReadStr(vp);
                if (!string.IsNullOrEmpty(s)) list.Add(s);
            }
            return list;
        }

        // ---------- 主线程调用游戏方法 ----------
        private static long Call(long obj, string cls, string method, params string[] sargs)
        {
            var cd = Engine.Find(cls);
            if (cd == null) throw new Exception("class not found: " + cls);
            IntPtr m = Il2.il2cpp_class_get_method_from_name(cd.Ptr, method, sargs.Length);
            if (m == IntPtr.Zero) throw new Exception("method not found: " + cls + "." + method + "/" + sargs.Length);
            var keep = new List<IntPtr>();
            var arr = new IntPtr[sargs.Length];
            for (int i = 0; i < sargs.Length; i++)
            {
                IntPtr sp = Il2.il2cpp_string_new(sargs[i]);
                IntPtr box = Marshal.AllocHGlobal(8);
                Marshal.WriteIntPtr(box, sp);
                keep.Add(box);
                arr[i] = box;
            }
            IntPtr exc;
            BridgeHost.LogLine("call " + cls + "." + method + "/" + sargs.Length + " obj=0x" + obj.ToString("X"));
            IntPtr ret = Il2.il2cpp_runtime_invoke(m, new IntPtr(obj), arr, out exc);
            if (exc != IntPtr.Zero) throw new Exception("exception thrown in " + method);
            BridgeHost.LogLine("call ok " + method + " ret=0x" + ret.ToInt64().ToString("X"));
            return ret.ToInt64();
        }

        private static void SaveAll()
        {
            long inst = StaticPtr("SaveSingleton", "_instance");
            if (inst < 0x10000) return;
            try { Call(inst, "SaveSingleton", "SaveAllChanges"); }
            catch (Exception ex) { BridgeHost.LogLine("SaveAllChanges failed: " + ex.Message); }
        }

        // ---------- 命令入口 ----------
        public static object TryHandle(string cmd, JsonElement a)
        {
            switch (cmd)
            {
                case "achstate":
                    {
                        var res = new Dictionary<string, object>();
                        long sc = SaveContainerPtr();
                        if (sc < 0x10000) { res["ready"] = false; return res; }
                        var ids = UnlockedIds(sc);
                        res["ready"] = true;
                        res["count"] = ids.Count;
                        res["ids"] = ids;
                        res["queued"] = QueuedCount();
                        return res;
                    }

                case "achset":
                    {
                        // 运行时注入 SaveContainer.UnlockAchievement 会 100% 触发 AccessViolation 导致游戏闪退（已多次实证），
                        // 因此该入口永久禁用；成就改由修改器直接写 save.mdrg 的 achievements.values（游戏原生格式）。
                        return new Dictionary<string, object>
                        {
                            ["disabled"] = true,
                            ["error"] = "运行时解锁接口会崩溃，已禁用；请在修改器成就页用存档级解锁"
                        };
                    }

                case "achwarn":
                    return new Dictionary<string, object>
                    {
                        ["note"] = "UnlockAchievement / AddAchievement 在任意线程调用均会 AccessViolation"
                    };

                case "saveall":
                    // 通过反调让游戏自己存盘尚未在真机验证，且失败即闪退；修改器改存档由前端直接写 save.mdrg。
                    return new Dictionary<string, object>
                    {
                        ["disabled"] = true,
                        ["error"] = "主动触发游戏存盘未验证且有闪退风险，已禁用；请在游戏内正常存档"
                    };

                // 诊断用：早期版本会在 TCP 线程直接反调游戏方法（HasAchievement 等），实测必闪退（AccessViolation），
                // 因此改为纯内存读取，绝不调用任何游戏方法。
                case "achdiag":
                    {
                        var res = new Dictionary<string, object>();
                        long sc = SaveContainerPtr();
                        res["step"] = "memory";
                        if (sc < 0x10000) { res["ready"] = false; res["error"] = "saveContainer null"; return res; }
                        res["sc"] = sc;
                        res["count"] = UnlockedIds(sc).Count;
                        res["note"] = "运行时反调在 TCP 线程必然闪退，已全部改为纯内存读取";
                        return res;
                    }
            }
            return null;
        }

        private static int QueuedCount() { lock (_lk) return _q.Count; }

        private static string Str(JsonElement a, string name, string def = null)
        {
            if (a.ValueKind == JsonValueKind.Object && a.TryGetProperty(name, out var v))
                return v.ValueKind == JsonValueKind.String ? v.GetString() : v.ToString();
            return def;
        }

        private static bool Bool(JsonElement a, string name, bool def)
        {
            if (a.ValueKind == JsonValueKind.Object && a.TryGetProperty(name, out var v))
            {
                if (v.ValueKind == JsonValueKind.True) return true;
                if (v.ValueKind == JsonValueKind.False) return false;
            }
            return def;
        }
    }
}