import json, sys, os, struct
import dnfile

GAME = os.environ.get("MDRG_GAME") or os.path.expanduser(r"~\Desktop\factorial-omega-win-64")
INTEROP = os.path.join(GAME, "BepInEx", "interop")
OUT = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "dump")

PRIM = {0x02: "bool", 0x03: "char", 0x04: "sbyte", 0x05: "byte", 0x06: "short", 0x07: "ushort",
        0x08: "int", 0x09: "uint", 0x0a: "long", 0x0b: "ulong", 0x0c: "float",
        0x0d: "double", 0x0e: "string", 0x16: "object", 0x18: "IntPtr", 0x19: "UIntPtr"}

class Resolver:
    def __init__(self, pe):
        self.md = pe.net.mdtables
        self.typedefs = list(self.md.TypeDef.rows)
        self.typerefs = list(self.md.TypeRef.rows) if self.md.TypeRef else []

    def name_of_typedef(self, idx):
        r = self.typedefs[idx - 1]
        ns = str(r.TypeNamespace) if r.TypeNamespace else ""
        return (ns + "." + str(r.TypeName)).strip(".")

    def name_of_typeref(self, idx):
        r = self.typerefs[idx - 1]
        ns = str(r.TypeNamespace) if r.TypeNamespace else ""
        return (ns + "." + str(r.TypeName)).strip(".")

    def decode(self, data, i=0, depth=0):
        if depth > 6 or i >= len(data):
            return "?"
        b = data[i]; i += 1
        if b == 0x06:
            if i >= len(data):
                return "?"
            b = data[i]; i += 1
        if b in PRIM:
            return PRIM[b]
        if b in (0x11, 0x12):
            tok = struct.unpack_from("<I", data, i)[0]
            i += 4
            table = tok & 0x3
            rid = tok >> 2
            try:
                if table == 0:
                    return self.name_of_typedef(rid)
                if table == 1:
                    return self.name_of_typeref(rid)
            except Exception:
                return f"tok(0x{tok:x})"
            return f"tok(0x{tok:x})"
        if b == 0x1d:
            return self.decode(data, i, depth + 1) + "[]"
        if b == 0x14:
            # genericinst: class/valuetype + token + argcount + args
            if i + 4 > len(data):
                return "generic"
            tok = struct.unpack_from("<I", data, i)[0]
            i += 4
            cnt = struct.unpack_from("<I", data, i)[0] if i + 4 <= len(data) else 0
            i += 4
            base = "generic"
            try:
                table = tok & 0x3; rid = tok >> 2
                base = self.name_of_typedef(rid) if table == 0 else self.name_of_typeref(rid)
            except Exception:
                pass
            args = []
            for _ in range(cnt):
                a = self.decode(data, i, depth + 1)
                args.append(a)
                # can't advance precisely; approximate -> stop
                break
            return f"{base}<{','.join(args) or '...'}>"
        if b == 0x0f:
            return self.decode(data, i, depth + 1) + "*"
        if b == 0x15:
            return f"var"
        return f"raw(0x{b:02x})"

def dump(asm_name):
    path = os.path.join(INTEROP, asm_name)
    pe = dnfile.dnPE(path)
    md = pe.net.mdtables
    R = Resolver(pe)
    out = []
    for row in md.TypeDef.rows:
        ns = str(row.TypeNamespace) if row.TypeNamespace else ""
        nm = str(row.TypeName)
        base = ""
        try:
            if row.Extends is not None and getattr(row.Extends, "row", None) is not None:
                b = row.Extends.row
                base = (str(getattr(b, "TypeNamespace", "")) + "." + str(getattr(b, "TypeName", "?"))).strip(".")
        except Exception:
            base = "?"
        fields = []
        for f in (row.FieldList if isinstance(row.FieldList, list) else []):
            fr = f.row if hasattr(f, "row") else f
            sig = fr.Signature
            raw = getattr(sig, "value", sig)
            if not isinstance(raw, (bytes, bytearray)):
                raw = bytes(raw)
            try:
                tname = R.decode(bytes(raw))
            except Exception:
                tname = "?"
            fields.append({"n": str(fr.Name), "t": tname,
                           "s": bool(getattr(fr.Flags, "fdStatic", False))})
        methods = []
        for m in (row.MethodList if isinstance(row.MethodList, list) else []):
            mr = m.row if hasattr(m, "row") else m
            methods.append(str(mr.Name))
        props = []
        pl = getattr(row, "PropertyList", None)
        if isinstance(pl, list):
            for p in pl:
                pr = p.row if hasattr(p, "row") else p
                props.append(str(pr.Name))
        out.append({"ns": ns, "name": nm, "base": base, "fields": fields,
                    "methods": methods, "props": props})
    return out

if __name__ == "__main__":
    asm = sys.argv[1]
    t = dump(asm)
    p = os.path.join(OUT, os.path.splitext(asm)[0] + "_full.json")
    json.dump(t, open(p, "w", encoding="utf-8"), ensure_ascii=False, indent=1)
    print("types", len(t), "->", p)