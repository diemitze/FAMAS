"""Writes server/slots.json from tarkov.dev's live item data.

usage: python live_slots.py <items.json from https://json.tarkov.dev/regular/items> <SPT items.json>
"""
import hashlib
import json
import pathlib
import sys

live = json.load(open(sys.argv[1], encoding="utf-8"))["data"]["items"]
spt = json.load(open(sys.argv[2], encoding="utf-8"))
root = pathlib.Path(__file__).resolve().parents[1]

# mod key -> live normalizedName
MODS = {
    "FAMAS": ("20fpsguy.famas:", {
        "weapon": "giat-famas-g2-556x45-assault-rifle", "barrel": "famas-g2-556x45-488mm-barrel",
        "handguard": "famas-g2-early-type-upper-assembly", "pgmp": "famas-pgmp-upper-assembly",
        "rail": "famas-g2-pgm-rail", "bottommount": "famas-g2-ops-solutions-bottom-mount",
        "muzzlemount": "famas-rds-vortex-long-suppressor-mount", "cheek": "famas-g2-cheek-rest",
        "bipod": "famas-folding-bipod", "suppressor": "rds-vortex-cf-22c-556x45-sound-suppressor",
    }),
}

by_name = {v["normalizedName"]: k for k, v in live.items()}
for mod, (salt, keys) in MODS.items():
    ours = {by_name[name]: hashlib.md5((salt + key).encode()).hexdigest()[:24] for key, name in keys.items()}
    out = {}
    for theirs, tpl in ours.items():
        slots = {}
        for slot in live[theirs]["properties"].get("slots") or []:
            allowed = [ours.get(i, i) for i in slot["filters"]["allowedItems"] if i in ours or i in spt]
            slots[slot["nameId"]] = {"ids": allowed, "required": slot["required"]}
        if slots:
            out[tpl] = slots
    (root / "server" / "slots.json").write_text(json.dumps(out, indent=1) + "\n", encoding="utf-8")
    print(mod, len(out), "items with slots")
