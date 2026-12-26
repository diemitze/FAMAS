using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Mod;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Services.Modding.Custom;
using SPTarkov.Server.Core.Utils;
using Range = SemanticVersioning.Range;

namespace Famas;

public record ModMetadata : IModMetadata
{
    public string ModGuid { get; init; } = "com.20fpsguy.famas";
    public string Name { get; init; } = "FAMAS";
    public string Author { get; init; } = "20fpsguy";
    public List<string>? Contributors { get; init; }
    public SemanticVersioning.Version Version { get; init; } =
        new(typeof(ModMetadata).Assembly.GetName().Version!.ToString(3));
    public Range SptVersion { get; init; } = new("~5.0.0");
    public List<string>? Incompatibilities { get; init; }
    public Dictionary<string, Range>? ModDependencies { get; init; }
    public string? Url { get; init; }
    public string License { get; init; } = "MIT";
    public bool HasPrepatcher { get; init; }
}

// Items have to exist before profiles load, or 5.0 stashes them away as missing.
[Injectable(TypePriority = OnLoadOrder.Preload)]
public class FamasLoader(
    CustomItemService customItemService,
    TemplateTable templateTable,
    TradersTable tradersTable,
    GlobalTable globalTable,
    BotTable botTable,
    LootInjector lootInjector,
    JsonUtil jsonUtil,
    ISptLogger<FamasLoader> logger) : IOnLoad
{
    private const string Peacekeeper = "5935c25fb3acc3127c3d8cd9";
    private const string Usd = "5696686a4bdc2da3298b456a";
    private const string SlotProto = "55d30c4c4bdc2db4468b457e";
    private const string Aug = "62e7c4fba689e8c9c50dfc38";
    private const string M4 = "5447a9cd4bdc2dbd208b4567";

    private static readonly string Gun = Id("weapon");
    private static readonly string Barrel = Id("barrel");
    private static readonly string Handguard = Id("handguard");
    private static readonly string PgmpKit = Id("pgmp");
    private static readonly string Rail = Id("rail");
    private static readonly string BottomMount = Id("bottommount");
    private static readonly string MuzzleMount = Id("muzzlemount");
    private static readonly string Cheek = Id("cheek");
    private static readonly string Bipod = Id("bipod");
    private static readonly string Suppressor = Id("suppressor");

    private record Part(
        string Id, string Donor, string Bundle, string Name, string Short, string Description,
        double Price, int Usd, double Weight, double Ergo, double Recoil);

    private const string Mods = "assets/content/items/mods/";

    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        try
        {
            Load();
        }
        catch (Exception ex)
        {
            logger.Error($"[FAMAS] load failed: {ex}");
        }

        return Task.CompletedTask;
    }

    private void Load()
    {
        var parts = new[]
        {
            new Part(Barrel, "62e7c7f3c34ea971710c32fc", Mods + "barrels/barrel_famas_giat_g2_mil_488mm_556x45.bundle",
                "FAMAS G2 488mm 5.56x45 barrel", "G2 488mm", "Standard military length barrel for the FAMAS G2.",
                9000, 70, 0.75, -20, 0),
            new Part(Handguard, "67110d8d388bded67304ceb4", Mods + "recievers/reciever_famas_giat_g2_early_type.bundle",
                "FAMAS G2 early type handguard", "G2 early", "Factory handguard of the early FAMAS G2.",
                6000, 50, 0.3, 4, -2),
            new Part(PgmpKit, "67110d8d388bded67304ceb4", Mods + "recievers/reciever_famas_giat_pgmp_mount_kit.bundle",
                "FAMAS PGMP mount kit", "PGMP kit", "Rail kit for mounting optics and accessories on the FAMAS.",
                14000, 110, 0.35, 2, -1),
            new Part(Rail, "62ebba1fb658e07ef9082b5a", Mods + "mounts/mount_famas_noname_pgm_g2_picatinny_rail.bundle",
                "FAMAS PGM Picatinny rail", "PGM rail", "Picatinny rail that sits on the FAMAS carry handle.",
                5000, 40, 0.1, -1, 0),
            new Part(BottomMount, "59eb7ebe86f7740b373438ce", Mods + "mounts/mount_famas_ops_solutions_g2_bottom_mount.bundle",
                "FAMAS G2 Ops Solutions bottom mount", "G2 bottom", "Lower accessory mount for the FAMAS G2 handguard.",
                6500, 55, 0.12, 0, 0),
            new Part(MuzzleMount, "618407a850224f204c1da549", Mods + "muzzle/muzzle_famas_rds_vortex_long_suppressor_mount.bundle",
                "FAMAS RDS Vortex long suppressor mount", "Vortex FAMAS", "Muzzle device that lets the FAMAS take a suppressor.",
                7000, 60, 0.12, -1, -5),
            new Part(Suppressor, "57da93632459771cb65bf83f", Mods + "silencers/silencer_base_rds_vortex_cf22c_556x45.bundle",
                "RDS Vortex CF22C 5.56x45 suppressor", "Vortex CF22C", "Suppressor for the FAMAS Vortex muzzle mount.",
                38000, 320, 0.55, -12, -9),
            new Part(Cheek, "618167441cb55961fa0fdc71", Mods + "stocks/stock_famas_giat_g2_cheek.bundle",
                "FAMAS G2 cheek rest", "G2 cheek", "Cheek rest for the FAMAS G2.",
                2500, 20, 0.08, 1, -1),
            new Part(Bipod, "622b397c9a3d4327e41843b6", "assets/content/weapons/animated_mods/bipods/bipod_famas_giat_famas_g2_std.bundle",
                "FAMAS G2 bipod", "G2 bipod", "Folding bipod issued with the FAMAS.",
                6000, 45, 0.2, -3, 0),
        };

        foreach (var part in parts)
        {
            Create(part.Id, part.Donor, part.Bundle, part.Name, part.Short, part.Description, part.Price, new JsonObject
            {
                ["Weight"] = part.Weight,
                ["Ergonomics"] = part.Ergo,
                ["Recoil"] = part.Recoil,
            });
        }

        Create(Gun, Aug, "assets/content/weapons/famas/weapon_giat_famas_g2_556x45_container.bundle",
            "GIAT FAMAS G2 5.56x45 assault rifle", "FAMAS G2",
            "French bullpup service rifle with a very high rate of fire. The G2 takes STANAG magazines.",
            55000, new JsonObject
            {
                ["Weight"] = 2.4,
                ["Ergonomics"] = 88,
                ["bFirerate"] = 1050,
                ["SingleFireRate"] = 650,
                ["weapFireType"] = new JsonArray("single", "burst", "fullauto"),
                ["BurstShotsCount"] = 3,
                ["RecoilForceUp"] = 98,
                ["RecoilForceBack"] = 280,
                ["defMagType"] = "5c6d42cb2e2216000e69d7d1",
                ["defAmmo"] = "54527a984bdc2d4e668b4567",
            });

        SetSlots(Gun,
            ("mod_magazine", FilterOf(M4, "mod_magazine"), false),
            ("mod_reciever", Ids(Handguard, PgmpKit), true),
            ("mod_barrel", Ids(Barrel), true),
            ("mod_mount", Ids(BottomMount), false),
            ("mod_stock", Ids(Cheek), false));
        SetSlots(Barrel, ("mod_muzzle", Ids(MuzzleMount), false));
        SetSlots(MuzzleMount, ("mod_muzzle_000", Ids(Suppressor), false));
        SetSlots(Suppressor);
        SetSlots(Handguard,
            ("mod_bipod", Ids(Bipod), false),
            ("mod_mount", Ids(Rail), false));
        SetSlots(PgmpKit,
            ("mod_bipod", Ids(Bipod), false),
            ("mod_scope", FilterOf("62ebba1fb658e07ef9082b5a", "mod_scope"), false),
            ("mod_tactical", FilterOf("67110d8d388bded67304ceb4", "mod_tactical"), false));
        SetSlots(Rail, ("mod_scope", FilterOf("62ebba1fb658e07ef9082b5a", "mod_scope"), false));
        SetSlots(BottomMount,
            ("mod_foregrip", FilterOf("59eb7ebe86f7740b373438ce", "mod_foregrip"), false),
            ("mod_tactical_000", FilterOf("67110d8d388bded67304ceb4", "mod_tactical"), false),
            ("mod_tactical_001", FilterOf("67110d8d388bded67304ceb4", "mod_tactical"), false));
        SetSlots(Cheek);
        SetSlots(Bipod);

        ApplyLiveSlots();

        var gun = templateTable.Items[Gun].Properties!;
        var chamber = gun.Chambers!.First();
        chamber.Id = Id("chamber");
        chamber.Parent = Gun;
        chamber.Properties!.Filters!.First().Filter = [.. templateTable.Items[M4].Properties!.Chambers!.First().Properties!.Filters!.First().Filter!];

        // Stands, pockets and the like list guns by id.
        MongoId donor = Aug, added = Gun;
        foreach (var other in templateTable.Items.Values)
        {
            foreach (var filter in (other.Properties?.Slots ?? []).SelectMany(s => s.Properties?.Filters ?? []))
            {
                if (filter.Filter?.Contains(donor) == true)
                {
                    filter.Filter.Add(added);
                }
            }
        }

        AddPreset();
        foreach (var part in parts)
        {
            Sell(Id(part.Id + "offer"), part.Usd, [new Item { Id = Id(part.Id + "offer"), Template = part.Id }]);
        }

        AddMastery();
        AddToPmcs(Gun, [Gun, .. parts.Select(p => p.Id)]);

        var assembled = Assembly("sale");
        Sell(assembled[0].Id, 850, assembled);
        lootInjector.Queue(Gun, new LootSpawn { Mirror = Aug, Factor = 0.5 });
        foreach (var part in parts)
        {
            lootInjector.Queue(part.Id, new LootSpawn { Mirror = part.Donor, Factor = 0.3 });
        }
        logger.Info($"[FAMAS] rifle and {parts.Length} parts added");
    }

    // Live's own compatibility lists, see tools/live_slots.py. Slots not listed there keep what was set above
    private void ApplyLiveSlots()
    {
        var path = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location)!, "slots.json");
        foreach (var (tpl, slots) in JsonNode.Parse(File.ReadAllText(path))!.AsObject())
        {
            foreach (var slot in templateTable.Items[tpl].Properties!.Slots ?? [])
            {
                if (slots![slot.Name!] is not { } theirs)
                {
                    logger.Warning($"[FAMAS] live has no slot {slot.Name} on {tpl}");
                    continue;
                }

                slot.Required = theirs["required"]!.GetValue<bool>();
                slot.Properties!.Filters!.First().Filter = [.. theirs["ids"]!.AsArray().Select(i => new MongoId(i!.GetValue<string>()))];
            }

            foreach (var missing in slots!.AsObject().Where(l => templateTable.Items[tpl].Properties!.Slots!.All(s => s.Name != l.Key)))
            {
                logger.Warning($"[FAMAS] slot {missing.Key} is missing on {tpl}");
            }
        }
    }

    private void AddMastery()
    {
        var config = globalTable.Configuration;
        config.Mastering = [.. config.Mastering, new Mastering { Name = "FAMAS", Templates = [new MongoId(Gun)], Level2 = 350, Level3 = 500 }];
    }

    private void AddToPmcs(string gun, List<string> ours)
    {
        const string ammo = "Caliber556x45NATO";
        // bear has no STANAG rifle of its own, so magazines and ammo come from usec
        var usec = botTable.Types["pmcusec"].BotInventory;
        var magazines = usec.Mods[M4]["mod_magazine"];

        foreach (var side in new[] { "pmcusec", "pmcbear" })
        {
            var inventory = botTable.Types[side].BotInventory;
            var rifles = inventory.Equipment[EquipmentSlots.FirstPrimaryWeapon];
            rifles[gun] = Math.Max(1, Math.Round(rifles.Values.Sum() * 0.03));

            foreach (var tpl in ours)
            {
                var slots = (templateTable.Items[tpl].Properties!.Slots ?? [])
                    .Where(s => s.Name != "mod_scope" && s.Name != "mod_tactical" && s.Name != "mod_foregrip"
                        && !s.Name!.StartsWith("mod_tactical_") && s.Name != "mod_muzzle_000")
                    .ToDictionary(s => s.Name!, s => s.Properties!.Filters!.First().Filter!.ToHashSet());
                if (slots.Count > 0)
                {
                    inventory.Mods[tpl] = slots;
                }
            }

            inventory.Mods[gun]["mod_magazine"] = [.. magazines];
            inventory.Mods[gun]["patron_in_weapon"] = [.. usec.Ammo[ammo].Keys];
            foreach (var magazine in magazines)
            {
                if (usec.Mods.TryGetValue(magazine, out var rounds))
                {
                    inventory.Mods.TryAdd(magazine, rounds);
                }
            }

            inventory.Ammo.TryAdd(ammo, new Dictionary<MongoId, double>(usec.Ammo[ammo]));
        }
    }

    private void Create(string id, string donor, string bundle, string name, string shortName, string description,
        double price, JsonObject props)
    {
        var source = templateTable.Items[donor];
        var result = customItemService.CreateItemFromClone(new NewItemFromCloneDetails
        {
            ItemTplToClone = donor,
            ParentId = source.Parent,
            NewId = id,
            NewItemName = name,
            HandbookParentId = templateTable.Handbook!.Items!.First(h => h.Id == donor).ParentId,
            HandbookPriceRoubles = price,
            FleaPriceRoubles = price,
            Locales = new Dictionary<string, LocaleDetails>
            {
                ["en"] = new() { Name = name, ShortName = shortName, Description = description },
            },
        }, System.Reflection.Assembly.GetExecutingAssembly());

        if (result.Success != true)
        {
            throw new InvalidOperationException($"{name}: {string.Join("; ", result.Errors ?? [])}");
        }

        var item = templateTable.Items[id];
        var merged = JsonNode.Parse(jsonUtil.Serialize(item.Properties)!)!.AsObject();
        foreach (var (key, value) in props)
        {
            merged[key] = value?.DeepClone();
        }

        item.Properties = jsonUtil.Deserialize<TemplateItemProperties>(merged.ToJsonString());
        item.Properties!.Prefab = new Prefab { Path = bundle, Rcid = "" };
    }

    private void SetSlots(string tpl, params (string Name, List<MongoId> Filter, bool Required)[] slots)
    {
        templateTable.Items[tpl].Properties!.Slots = slots.Select(s => new Slot
        {
            Name = s.Name,
            Id = Id(tpl + s.Name),
            Parent = tpl,
            Properties = new SlotProperties { Filters = [new SlotFilter { Filter = [.. s.Filter] }] },
            Required = s.Required,
            MergeSlotWithChildren = false,
            Prototype = SlotProto,
        }).ToList();
    }

    private List<MongoId> FilterOf(string tpl, string slot) =>
        [.. templateTable.Items[tpl].Properties!.Slots!.First(s => s.Name == slot).Properties!.Filters!.First().Filter!];

    private static List<MongoId> Ids(params string[] ids) => ids.Select(i => new MongoId(i)).ToList();

    private static List<Item> Assembly(string seed)
    {
        var root = Id(seed + "gun");
        var items = new List<Item> { new() { Id = root, Template = Gun } };
        string Add(string tpl, string parent, string slot)
        {
            var id = Id(seed + slot + tpl);
            items.Add(new Item { Id = id, Template = tpl, ParentId = parent, SlotId = slot });
            return id;
        }

        var barrel = Add(Barrel, root, "mod_barrel");
        var handguard = Add(Handguard, root, "mod_reciever");
        Add(Bipod, handguard, "mod_bipod");
        Add(Cheek, root, "mod_stock");
        Add("5c6d42cb2e2216000e69d7d1", root, "mod_magazine");
        return items;
    }

    private void AddPreset()
    {
        var items = Assembly("preset");
        var id = Id("defaultpreset");
        globalTable.ItemPresets[id] = new Preset
        {
            Id = id,
            Type = "Preset",
            Name = "FAMAS G2",
            Parent = items[0].Id,
            Items = items,
            Encyclopedia = Gun,
            ChangeWeaponName = false,
        };
    }

    private void Sell(MongoId offer, int price, List<Item> items)
    {
        var assort = tradersTable[Peacekeeper].Assort!;
        items[0].ParentId = "hideout";
        items[0].SlotId = "hideout";
        items[0].Upd = new Upd { UnlimitedCount = true, StackObjectsCount = 9999999 };
        assort.Items.AddRange(items);
        assort.BarterScheme[offer] = [[new BarterScheme { Count = price, Template = Usd }]];
        assort.LoyalLevelItems[offer] = 2;
    }

    // Stable ids so saved profiles keep their items across restarts.
    private static string Id(string salt) =>
        Convert.ToHexStringLower(MD5.HashData(Encoding.UTF8.GetBytes("20fpsguy.famas:" + salt)))[..24];
}
