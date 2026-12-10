using System;
using System.Runtime.InteropServices;
using System.Text;

namespace MdrgBridge
{
    /// <summary>Raw IL2CPP API surface exported by GameAssembly.dll (Unity 6 IL2CPP build).</summary>
    internal static class Il2
    {
        private const string LIB = "GameAssembly";

        [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr il2cpp_domain_get();
        [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr il2cpp_thread_attach(IntPtr domain);
        [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr il2cpp_thread_detach(IntPtr thread);
        [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr il2cpp_domain_get_assemblies(IntPtr domain, out UIntPtr size);
        [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr il2cpp_assembly_get_image(IntPtr asm);

        [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr il2cpp_image_get_name(IntPtr image);
        [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr il2cpp_image_get_filename(IntPtr image);
        [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr il2cpp_image_get_assembly(IntPtr image);
        [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)] internal static extern uint il2cpp_image_get_class_count(IntPtr image);
        [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr il2cpp_image_get_class(IntPtr image, uint index);
        [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr il2cpp_class_get_image(IntPtr klass);
        [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)] internal static extern void il2cpp_class_for_each(IntPtr callback, IntPtr userData);

        [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr il2cpp_class_get_name(IntPtr klass);
        [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr il2cpp_class_get_namespace(IntPtr klass);
        [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr il2cpp_class_get_parent(IntPtr klass);
        [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr il2cpp_class_from_name(IntPtr image, string ns, string name);
        [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr il2cpp_class_from_type(IntPtr type);
        [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr il2cpp_class_get_type(IntPtr klass);
        [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr il2cpp_class_get_field_from_name(IntPtr klass, string name);
        [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr il2cpp_class_get_fields(IntPtr klass, ref IntPtr iter);
        [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr il2cpp_class_get_method_from_name(IntPtr klass, string name, int argCount);
        [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)] internal static extern uint il2cpp_method_get_flags(IntPtr method, out uint iflags);
        [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr il2cpp_class_get_static_field_data(IntPtr klass);
        [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)] internal static extern int il2cpp_class_is_valuetype(IntPtr klass);
        [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)] internal static extern int il2cpp_class_is_enum(IntPtr klass);
        [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)] internal static extern int il2cpp_class_value_size(IntPtr klass, out uint align);
        [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)] internal static extern int il2cpp_class_instance_size(IntPtr klass);
        [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr il2cpp_class_enum_basetype(IntPtr klass);
        [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)] internal static extern int il2cpp_class_is_subclass_of(IntPtr klass, IntPtr parent, bool checkInterfaces);

        [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr il2cpp_field_get_name(IntPtr field);
        [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr il2cpp_field_get_type(IntPtr field);
        [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)] internal static extern int il2cpp_field_get_offset(IntPtr field);
        [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)] internal static extern int il2cpp_field_get_flags(IntPtr field);
        [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr il2cpp_field_get_parent(IntPtr field);

        [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr il2cpp_type_get_name(IntPtr type);
        [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)] internal static extern int il2cpp_type_get_type(IntPtr type);
        [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr il2cpp_type_get_object(IntPtr type);

        [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr il2cpp_object_get_class(IntPtr obj);
        [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr il2cpp_string_new(string str);
        [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr il2cpp_string_chars(IntPtr str);
        [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)] internal static extern int il2cpp_string_length(IntPtr str);
        [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr il2cpp_runtime_invoke(IntPtr method, IntPtr obj, IntPtr[] args, out IntPtr exc);
        [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)] internal static extern int il2cpp_array_length(IntPtr arr);
        [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)] internal static extern int il2cpp_array_element_size(IntPtr klass);
        [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr il2cpp_class_get_element_class(IntPtr klass);
        [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)] internal static extern void il2cpp_free(IntPtr ptr);
        [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr il2cpp_gchandle_new(IntPtr obj, bool pinned);
        [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)] internal static extern void il2cpp_gchandle_free(uint handle);
        [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)] internal static extern void il2cpp_gc_foreach_heap(IntPtr callback, IntPtr userData);

        // ---- layout constants (x64 IL2CPP) ----
        internal const int ObjectHeaderSize = 16;   // klass*, monitor*
        internal const int ArrayLengthOffset = 24;  // after klass, monitor, bounds
        internal const int ArrayDataOffset = 32;
        internal const int StringLengthOffset = 16;
        internal const int StringCharsOffset = 20;

        internal static string Str(IntPtr p)
        {
            if (p == IntPtr.Zero) return "";
            return Marshal.PtrToStringUTF8(p) ?? "";
        }

        internal static string TypeName(IntPtr type)
        {
            if (type == IntPtr.Zero) return "?";
            IntPtr s = il2cpp_type_get_name(type);
            if (s == IntPtr.Zero) return "?";
            string n = Marshal.PtrToStringUTF8(s) ?? "?";
            il2cpp_free(s);
            return n;
        }

        internal static string ReadString(IntPtr obj)
        {
            if (obj == IntPtr.Zero) return null;
            // 只校验了对象头可读不代表整段字符区可读：长度字段是垃圾值时会读到未映射页，直接 AV 崩进程
            if (!Engine.IsReadable(obj.ToInt64(), 0x18)) return "<bad-string>";
            int len = Marshal.ReadInt32(obj + StringLengthOffset);
            if (len <= 0) return "";
            if (len > 200000) len = 200000;
            if (!Engine.IsReadable(obj.ToInt64() + StringCharsOffset, len * 2)) return "<bad-string>";
            return Marshal.PtrToStringUni(obj + StringCharsOffset, len);
        }

        internal static string ClassName(IntPtr klass)
        {
            if (klass == IntPtr.Zero) return "?";
            string ns = Str(il2cpp_class_get_namespace(klass));
            string n = Str(il2cpp_class_get_name(klass));
            return string.IsNullOrEmpty(ns) ? n : ns + "." + n;
        }

        internal static string ImageName(IntPtr klass)
        {
            IntPtr img = il2cpp_class_get_image(klass);
            return Str(il2cpp_image_get_name(img));
        }
    }
}