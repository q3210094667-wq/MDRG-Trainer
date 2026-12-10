import UnityPy, os, json, sys
g = os.environ.get("MDRG_GAME") or os.path.expanduser(r"~\Desktop\factorial-omega-win-64")
data = os.path.join(g, "My Dystopian Robot Girlfriend_Data")
res = os.path.join(data, "resources.assets")
env = UnityPy.load(res)
tex = []
for obj in env.objects:
    if obj.type.name in ("Texture2D", "Sprite"):
        tex.append(obj)
print("objects:", len(env.objects), "texlike:", len(tex))
infos = []
for obj in tex[:400]:
    try:
        d = obj.read()
        w = getattr(d, "m_Width", None) or getattr(d, "width", None)
        h = getattr(d, "m_Height", None) or getattr(d, "m_Height", None)
        n = getattr(d, "m_Name", None) or getattr(d, "name", "")
        infos.append((obj.type.name, n, w, h))
    except Exception as e:
        pass
print("parsed:", len(infos))
for i in infos[:25]:
    print(i)
big = [i for i in infos if i[2] and i[3] and i[2]*i[3] > 200000]
print("big(>0.2MP):", len(big))
print(json.dumps(big[:20], ensure_ascii=False))