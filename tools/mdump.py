import json, sys, os, struct
import dnfile

GAME = os.environ.get("MDRG_GAME") or os.path.expanduser(r"~\Desktop\factorial-omega-win-64")
INTEROP = os.path.join(GAME, "BepInEx", "interop")
OUT = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "dump")

PRIM = {0x02: "bool", 0x03: "char", 0x04: "int8", 0x05: "uint8", 0x06: "int16", 0x07: "uint16",
        0x08: "int32", 0x09: "uint32", 0x0a: "int64", 0x0b: "uint64", 0x0c: "float32",
        0x0d: "float64", 0x0e: "string", 0x16: "object"}

def parse_sig(data, start=0):
    """Very small ECMA-335 field signature decoder."""
    i = start
    if i >= len(data):
        return "?"
    b = data[i]
    i += 1
    if b == 0x06:  # FIELD
        if i >= len(data):
            return "?"
        b = data[i]; i += 1
    if b in PRIM:
        return PRIM[b]
    if b in (0x11, 0x12):  # valuetype / class -> TypeDefOrRef coded index
        if i + 4 <= len(data):
            tok = struct.unpack_from("<I", data, i)[0]
            return f"TYPE(0x{tok:08x})"
        return "?"
    if b == 0x1d:  # SZARRAY
        inner = parse_sig(data, i)
        return inner + "[]"
    if b == 0x1c:  # object type?
        return "object"
    if b in (0x0f,):  # ptr
        return parse_sig(data, i) + "*"
    if b == 0x14:  # generic inst
        return "generic"
    if b == 0x15:  # var
        return "var"
    return f"raw(0x{b:02x})"

def decode(sigobj):
    try:
        return parse_sig(bytes(sigobj))
    except Exception:
        return "?"

def dump(asm_name):
    path = os.path.join(INTEROP, asm_name)
    pe = dnfile.dnPE(path)
    md = pe.net.mdtables
    rows = list(md.TypeDef.rows)
    types = []
    for row in rows:
        ns = str(row.TypeNamespace) if row.TypeNamespace else ""
        nm = str(row.TypeName)
        base = ""
        if row.Extends is not None and row.Extends.row is not None:
            try:
                b = row.Extends.row
                base = (str(b.TypeNamespace) + "." + str(b.TypeName)).strip(".")
            except Exception:
                base = "?"
        fields = []
        fl = row.FieldList
        if isinstance(fl, list):
            frows = fl
        else:
            frows = []
        for f in frows:
            if hasattr(f, "row"):
                f = f.row
            is_static = bool(getattr(f.Flags, "fdStatic", False))
            fields.append({"n": str(f.Name), "t": decode(f.Signature),
                           "static": is_static})
        methods = []
        ml = row.MethodList if isinstance(row.MethodList, list) else []
        for m in ml:
            if hasattr(m, "row"):
                m = m.row
            methods.append(str(m.Name))
        props = []
        pl = getattr(row, "PropertyList", None)
        if isinstance(pl, list):
            for p in pl:
                if hasattr(p, "row"):
                    p = p.row
                props.append(str(p.Name))
        types.append({"ns": ns, "name": nm, "base": base, "fields": fields,
                      "methods": methods, "props": props})
    return types

if __name__ == "__main__":
    asm = sys.argv[1]
    t = dump(asm)
    print(asm, "types:", len(t))
    ns_count = {}
    for x in t:
        ns_count[x["ns"]] = ns_count.get(x["ns"], 0) + 1
    print("namespaces:")
    for k, v in sorted(ns_count.items(), key=lambda i: -i[1])[:30]:
        print(f"   {k!r:48s} {v}")
    out = os.path.join(OUT, os.path.splitext(asm)[0] + "_types.json")
    with open(out, "w", encoding="utf-8") as fh:
        json.dump(t, fh, ensure_ascii=False, indent=1)
    print("written", out)