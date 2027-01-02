"""Writes server/slots.json and server/stats.json from tarkov.dev's live item data.

usage: python live_data.py <items.json> <items_en.json> <SPT items.json>
Both tarkov.dev files come from https://json.tarkov.dev/regular/
"""
import hashlib
import json
import pathlib
import sys

PEACEKEEPER, DOLLARS = "5935c25fb3acc3127c3d8cd9", "5696686a4bdc2da3298b456a"
NOT_SOLD_LIVE_RUB_PER_USD = 70

# mod key -> live normalizedName
KEYS = {
        "weapon": "giat-famas-g2-556x45-assault-rifle", "barrel": "famas-g2-556x45-488mm-barrel",
        "handguard": "famas-g2-early-type-upper-assembly", "pgmp": "famas-pgmp-upper-assembly",
        "rail": "famas-g2-pgm-rail", "bottommount": "famas-g2-ops-solutions-bottom-mount",
        "muzzlemount": "famas-rds-vortex-long-suppressor-mount", "cheek": "famas-g2-cheek-rest",
        "bipod": "famas-folding-bipod", "suppressor": "rds-vortex-cf-22c-556x45-sound-suppressor",
}
PRESETS = {
    "default": "giat-famas-g2-556x45-assault-rifle-default",
    "dp": "giat-famas-g2-556x45-assault-rifle-dp",
}


def load(path):
    with open(path, encoding="utf-8") as fh:
        return json.load(fh)


data = load(sys.argv[1])["data"]
live, en, spt = data["items"], load(sys.argv[2])["data"], load(sys.argv[3])
server = pathlib.Path(__file__).resolve().parents[1] / "server"

by_name = {v["normalizedName"]: k for k, v in live.items()}
ours = {by_name[name]: hashlib.md5(("20fpsguy.famas:" + key).encode()).hexdigest()[:24] for key, name in KEYS.items()}


def known(ids):
    return [ours.get(i, i) for i in ids if i in ours or i in spt]


def percent(value):
    return round((value or 0) * 100, 3)


def stats(item):
    p = item.get("properties") or {}
    grow = p.get("increaseSize") or {}
    out = {
        "Weight": item["weight"],
        "Width": item["width"],
        "Height": item["height"],
        **{f"ExtraSize{side.title()}": grow.get(side, 0) for side in ("up", "down", "left", "right")},
        "ExtraSizeForceAdd": p.get("increaseSizeForced", False),
        "ConflictingItems": known(item.get("conflictingItems") or []),
    }
    if "caliber" in p and "recoilVertical" in p:
        out.update(
            Ergonomics=p["ergonomics"], RecoilForceUp=p["recoilVertical"], RecoilForceBack=p["recoilHorizontal"],
            RecolDispersion=p["recoilDispersion"], RecoilAngle=p["recoilAngle"], CameraSnap=p["cameraSnap"],
            DeviationMax=p["deviationMax"], DeviationCurve=p["deviationCurve"], CenterOfImpact=p["centerOfImpact"],
            bFirerate=p["fireRate"], bEffDist=p["effectiveDistance"], IronSightRange=p["sightingRange"],
            SightingRange=p["sightingRange"], RepairCost=p["repairCost"], MaxDurability=p["maxDurability"],
            weapFireType=p["fireModes"], defAmmo=p["defaultAmmo"],
        )
        return out

    out.update(
        Ergonomics=p.get("ergonomics", 0), Recoil=percent(p.get("recoilModifier")),
        Accuracy=percent(p.get("accuracyModifier")), Loudness=item.get("loudness") or 0,
        Velocity=item.get("velocity") or 0, HeatFactor=p.get("heatFactor", 1), CoolFactor=p.get("coolingFactor", 1),
        DurabilityBurnModificator=p.get("durabilityBurnFactor", 1),
    )
    if "centerOfImpact" in p:
        out.update(CenterOfImpact=p["centerOfImpact"], DeviationCurve=p["deviationCurve"], DeviationMax=p["deviationMax"])
    if "capacity" in p:
        out.update(
            LoadUnloadModifier=percent(p.get("loadModifier")), CheckTimeModifier=percent(p.get("ammoCheckModifier")),
            MalfunctionChance=p["malfunctionChance"],
        )
    if p.get("sightingRange"):
        out.update(SightingRange=p["sightingRange"], CalibrationDistances=p["zeroingDistances"])
    return out


def offer(item):
    buy = item.get("buyFromTrader") or []
    if not buy:
        return {"trader": PEACEKEEPER, "currency": DOLLARS, "level": 2, "limit": 0,
                "price": max(1, round(item["basePrice"] / NOT_SOLD_LIVE_RUB_PER_USD))}
    b = buy[0]
    return {"trader": b["trader"], "currency": b["currencyItem"], "price": b["price"],
            "level": b["minTraderLevel"], "limit": b["buyLimit"] or 0}


slots, items = {}, {}
for theirs, tpl in ours.items():
    item = live[theirs]
    for slot in item["properties"].get("slots") or []:
        slots.setdefault(tpl, {})[slot["nameId"]] = {
            "ids": known(slot["filters"]["allowedItems"]), "required": slot["required"]}
    items[tpl] = {
        "name": en[f"{theirs} Name"], "short": en[f"{theirs} ShortName"], "description": en[f"{theirs} Description"],
        "price": item["basePrice"], "offer": offer(item), "props": stats(item),
    }

presets = {key: [ours.get(c["item"], c["item"]) for c in live[by_name[name]]["containsItems"]]
           for key, name in PRESETS.items()}
mastery = next(m for m in data["mastering"] if m["id"] == "FAMAS")

(server / "slots.json").write_text(json.dumps(slots, indent=1) + "\n", encoding="utf-8")
(server / "stats.json").write_text(json.dumps(
    {"items": items, "presets": presets, "mastery": {"level2": mastery["level2"], "level3": mastery["level3"]}},
    indent=1) + "\n", encoding="utf-8")
print(len(items), "items,", len(slots), "with slots")
