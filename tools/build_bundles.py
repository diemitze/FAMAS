"""Copy the FAMAS bundles from a live EFT install into server/bundles.

usage: python build_bundles.py <live StreamingAssets/Windows> <out server folder> [UnityPy path]
"""
import json
import os
import shutil
import sys

if len(sys.argv) > 3:
    sys.path.insert(0, sys.argv[3])
import UnityPy

live, out = sys.argv[1], sys.argv[2]
manifest = json.load(open(os.path.join(live, "Windows.json"), encoding="utf-8-sig"))
own = sorted(k for k in manifest if "famas" in k or k.endswith("silencer_base_rds_vortex_cf22c_556x45.bundle"))

# third-person clips sit in shared bundles that the 5.0 client has older copies of
SHARED = {
    "assets/content/weapons/animations/simple_animations.bundle": "famas/anims_simple.bundle",
    "assets/content/weapons/animations/spirit_animations.bundle": "famas/anims_spirit.bundle",
}


def cab_of(env):
    return next(f for n, f in env.file.files.items() if not n.endswith((".resS", ".resource")))


def target(key):
    path = os.path.join(out, "bundles", *key.split("/"))
    os.makedirs(os.path.dirname(path), exist_ok=True)
    return path


def pointers(value):
    if isinstance(value, dict):
        if "m_PathID" in value and "m_FileID" in value:
            yield value["m_FileID"], value["m_PathID"]
        else:
            for child in value.values():
                yield from pointers(child)
    elif isinstance(value, (list, tuple)):
        for child in value:
            yield from pointers(child)


# pick clips by what the gun references, a couple don't carry its name
wanted = {}
for key in own:
    for obj in UnityPy.load(os.path.join(live, key)).objects:
        externals = obj.assets_file.externals
        for file_id, path_id in pointers(obj.read_typetree()):
            if file_id and path_id:
                wanted.setdefault(externals[file_id - 1].path.split("/")[-1].lower(), set()).add(path_id)

renamed = {}
for src, dst in SHARED.items():
    env = UnityPy.load(os.path.join(live, src))
    sf = cab_of(env)
    keep, bundle = set(), None
    for pid, obj in sf.objects.items():
        if obj.type.name == "AssetBundle":
            bundle = obj
        elif pid in wanted.get(sf.name.lower(), ()):
            keep.add(pid)

    tree = bundle.read_typetree()
    old_table = tree["m_PreloadTable"]
    table, container = [], []
    for name, info in tree["m_Container"]:
        if info["asset"]["m_PathID"] not in keep:
            continue
        deps = old_table[info["preloadIndex"]:info["preloadIndex"] + info["preloadSize"]]
        deps = [d for d in deps if d["m_FileID"] or d["m_PathID"] in keep]
        info["preloadIndex"], info["preloadSize"] = len(table), len(deps)
        table += deps
        container.append((name, info))
    tree["m_PreloadTable"], tree["m_Container"] = table, container
    tree["m_Name"] = tree["m_AssetBundleName"] = dst
    bundle.save_typetree(tree)

    for pid in list(sf.objects):
        if pid not in keep and sf.objects[pid] is not bundle:
            del sf.objects[pid]

    old_cab = sf.name
    new_cab = "CAB-famas" + old_cab[9:]
    env.file.files = {(new_cab if n == old_cab else n): f for n, f in env.file.files.items()}
    sf.name = new_cab
    renamed[old_cab.lower()] = new_cab
    with open(target(dst), "wb") as fh:
        fh.write(env.file.save(packer="lz4"))
    print(f"{dst}: {len(keep)} clips")

entries = [{"key": dst, "dependencyKeys": []} for dst in SHARED.values()]
for key in own:
    env = UnityPy.load(os.path.join(live, key))
    sf = cab_of(env)
    touched = False
    for ext in sf.externals:
        name = ext.path.split("/")[-1].lower()
        if name in renamed:
            ext.path = ext.path[: -len(name)] + renamed[name]
            touched = True

    deps = [SHARED.get(d, d) for d in manifest[key]["Dependencies"]]
    if touched:
        with open(target(key), "wb") as fh:
            fh.write(env.file.save(packer="lz4"))
    else:
        shutil.copyfile(os.path.join(live, key), target(key))
    entries.append({"key": key, "dependencyKeys": deps})
    print(f"{key}{' (repointed)' if touched else ''}")

with open(os.path.join(out, "bundles.json"), "w", encoding="utf-8") as fh:
    json.dump({"manifest": entries}, fh, indent=4)
