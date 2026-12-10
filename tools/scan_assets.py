import os, sys, json, collections
import UnityPy

GAME = os.environ.get("MDRG_GAME") or os.path.expanduser(r"~\Desktop\factorial-omega-win-64")
DATA = os.path.join(GAME, "My Dystopian Robot Girlfriend_Data")

files = []
for n in ["globalgamemanagers", "globalgamemanagers.assets", "level0", "resources.assets", "sharedassets0.assets"]:
    p = os.path.join(DATA, n)
    if os.path.exists(p):
        files.append(p)

hist = collections.Counter()
text_assets = []
names_by_type = collections.defaultdict(list)

for f in files:
    try:
        env = UnityPy.load(f)
    except Exception as e:
        print("ERR", f, e)
        continue
    for obj in env.objects:
        t = obj.type.name
        hist[t] += 1
        if t == "TextAsset":
            try:
                d = obj.read()
                nm = getattr(d, "m_Name", None) or getattr(d, "name", "")
                script = getattr(d, "m_Script", b"")
                if isinstance(script, str):
                    script = script.encode("utf-8", "ignore")
                text_assets.append({"file": os.path.basename(f), "pathid": obj.path_id, "name": nm,
                                    "size": len(script), "head": script[:200].decode("utf-8", "replace")})
            except Exception as e:
                text_assets.append({"file": os.path.basename(f), "pathid": obj.path_id, "error": str(e)})
        elif t in ("MonoBehaviour", "ScriptableObject"):
            try:
                d = obj.read()
                nm = getattr(d, "m_Name", "")
                if nm:
                    names_by_type[t].append(nm)
            except Exception:
                pass
        elif t in ("Sprite", "Texture2D"):
            try:
                d = obj.read()
                nm = getattr(d, "m_Name", "")
                if nm:
                    names_by_type[t].append(nm)
            except Exception:
                pass

out = {"hist": dict(hist), "text_assets": text_assets,
       "counts": {k: len(v) for k, v in names_by_type.items()}}
OUT_DIR = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "dump")
os.makedirs(OUT_DIR, exist_ok=True)
with open(os.path.join(OUT_DIR, "scan_main.json"), "w", encoding="utf-8") as fh:
    json.dump(out, fh, ensure_ascii=False, indent=1)

print("TYPE HISTOGRAM")
for k, v in hist.most_common(40):
    print(f"{k:24s} {v}")
print("\nTEXTASSETS", len(text_assets))
for ta in text_assets[:80]:
    print(f"  {ta.get('file')} {ta.get('name')} sz={ta.get('size')} :: {ta.get('head','')[:90]!r}")
print("\nCOUNTS", {k: len(v) for k, v in names_by_type.items()})