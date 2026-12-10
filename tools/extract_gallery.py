import UnityPy, os, json, sys
from PIL import Image
import io as _io

g = os.environ.get("MDRG_GAME") or os.path.expanduser(r"~\Desktop\factorial-omega-win-64")
data = os.path.join(g, "My Dystopian Robot Girlfriend_Data")
out = sys.argv[1] if len(sys.argv) > 1 else os.path.join(
    os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "payload", "gallery")
os.makedirs(out, exist_ok=True)

files = [os.path.join(data, "resources.assets")]
extra = os.path.join(data, "sharedassets0.assets")
if os.path.exists(extra):
    files.append(extra)

manifest = []
seen = set()
idx = 0
for f in files:
    env = UnityPy.load(f)
    for obj in env.objects:
        if obj.type.name != "Texture2D":
            continue
        try:
            d = obj.read()
            w, h = int(d.m_Width), int(d.m_Height)
            name = str(d.m_Name or "")
        except Exception:
            continue
        if w < 900 or h < 500:
            continue
        if "sactx" in name or "Atlas" in name or "Font" in name:
            continue
        if name in seen:
            continue
        seen.add(name)
        try:
            img = d.image
        except Exception as e:
            continue
        if img is None:
            continue
        img = img.convert("RGB")
        scale = 420.0 / max(img.width, 1)
        img = img.resize((max(1, int(img.width * scale)), max(1, int(img.height * scale))), Image.LANCZOS)
        idx += 1
        fn = "cg_%03d.jpg" % idx
        img.save(os.path.join(out, fn), "JPEG", quality=82)
        manifest.append({"file": fn, "name": name, "w": w, "h": h})

with open(os.path.join(out, "manifest.json"), "w", encoding="utf-8") as fh:
    json.dump(manifest, fh, ensure_ascii=False, indent=1)
print("extracted", len(manifest))
print(os.path.getsize(os.path.join(out, "manifest.json")))