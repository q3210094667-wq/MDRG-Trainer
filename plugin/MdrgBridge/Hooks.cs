using System;
using HarmonyLib;
using Il2CppInterop.Runtime;

namespace MdrgBridge
{
    // 钩住 GameVariables 的少数关键实例方法，捕获运行时真实实例指针。
    // 只挑选“创建/载入/时间推进/状态查询”类方法，避免碰到序列化回调等高风险入口。
    internal static class Hooks
    {
        private static readonly string[] Targets =
        {
            ".ctor",
            "NewGameInitialization",
            "FillAllSubClasses",
            "AfterLoad",
            "BeforeUnload",
            "MinutePassed",
            "HourPassed",
            "DayPassed",
            "get_Day",
            "get_Hour",
            "get_Minute",
            "get_GameDateTime",
            "get_Stamina",
            "get_Health",
            "get_Satiation",
            "FullStatusText",
            "SatiationStatus",
            "HealthStatus",
        };

        public static void Install()
        {
            try
            {
                var h = new Harmony("mdrg.trainer.hooks");
                int ok = 0, fail = 0;
                var flags = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic |
                            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.DeclaredOnly;
                foreach (var m in typeof(GameVariables).GetMethods(flags))
                {
                    var name = m.Name;
                    if (Array.IndexOf(Targets, name) < 0) continue;
                    if (m.IsAbstract || m.ContainsGenericParameters) continue;
                    try
                    {
                        // 退档/新游戏前先把缓存的实例指针清掉，否则后续读写的都是已释放对象
                        if (name == "BeforeUnload" || name == ".ctor")
                        {
                            h.Patch(m, prefix: new HarmonyMethod(typeof(Hooks).GetMethod(nameof(PreReset),
                                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)));
                        }
                        else
                        {
                            h.Patch(m, postfix: new HarmonyMethod(typeof(Hooks).GetMethod(nameof(Post),
                                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)));
                        }
                        ok++;
                    }
                    catch { fail++; }
                }
                BridgeHost.LogLine("hooks installed ok=" + ok + " fail=" + fail + " gv=" + Engine.GvPtr);
            }
            catch (Exception ex)
            {
                BridgeHost.LogLine("hooks install failed: " + ex);
            }
        }

        private static void PreReset()
        {
            try
            {
                if (Engine.GvPtr != 0) BridgeHost.LogLine("gv reset (unload/newgame) 0x" + Engine.GvPtr.ToString("X"));
                Engine.GvPtr = 0;
            }
            catch { }
        }

        private static long _pending;      // 候选新实例（连续两次命中才切换，避免过渡期在两个实例间来回跳）
        private static int _pendingHits;

        private static void Post(GameVariables __instance)
        {
            try
            {
                Features.Pump();
                if (__instance == null) return;
                long p = __instance.Pointer.ToInt64();
                if (p < 0x10000) return;
                if (Engine.GvPtr == p) { _pending = 0; _pendingHits = 0; return; }
                // 校验对象头确实是 GameVariables 类指针，排除伪实例
                var cd = Engine.Find("GameVariables");
                if (cd == null) return;
                long klass = System.Runtime.InteropServices.Marshal.ReadInt64(new IntPtr(p));
                if (klass != cd.Ptr.ToInt64()) return;

                if (Engine.GvPtr != 0 && Engine.IsLiveObject(Engine.GvPtr))
                {
                    long oldKlass = System.Runtime.InteropServices.Marshal.ReadIntPtr(new IntPtr(Engine.GvPtr)).ToInt64();
                    // 旧实例仍然有效且是同类型：可能只是过渡期，先观察；连续两次都是同一个新实例才认它
                    if (oldKlass == cd.Ptr.ToInt64())
                    {
                        if (_pending != p) { _pending = p; _pendingHits = 1; return; }
                        if (++_pendingHits < 2) return;
                    }
                }
                Engine.GvPtr = p;
                _pending = 0; _pendingHits = 0;
                BridgeHost.LogLine("gv captured 0x" + p.ToString("X"));
            }
            catch { }
        }
    }
}