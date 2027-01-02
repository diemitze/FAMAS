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

    private record Part(string Id, string Donor, string Bundle);

    private const string Mods = "assets/content/items/mods/";

    private JsonObject live = null!;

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
        live = JsonNode.Parse(File.ReadAllText(ModFile("stats.json")))!.AsObject();

        var parts = new[]
        {
            new Part(Barrel, "62e7c7f3c34ea971710c32fc", Mods + "barrels/barrel_famas_giat_g2_mil_488mm_556x45.bundle"),
            new Part(Handguard, "67110d8d388bded67304ceb4", Mods + "recievers/reciever_famas_giat_g2_early_type.bundle"),
            new Part(PgmpKit, "67110d8d388bded67304ceb4", Mods + "recievers/reciever_famas_giat_pgmp_mount_kit.bundle"),
            new Part(Rail, "62ebba1fb658e07ef9082b5a", Mods + "mounts/mount_famas_noname_pgm_g2_picatinny_rail.bundle"),
            new Part(BottomMount, "59eb7ebe86f7740b373438ce", Mods + "mounts/mount_famas_ops_solutions_g2_bottom_mount.bundle"),
            new Part(MuzzleMount, "618407a850224f204c1da549", Mods + "muzzle/muzzle_famas_rds_vortex_long_suppressor_mount.bundle"),
            new Part(Suppressor, "57da93632459771cb65bf83f", Mods + "silencers/silencer_base_rds_vortex_cf22c_556x45.bundle"),
            new Part(Cheek, "618167441cb55961fa0fdc71", Mods + "stocks/stock_famas_giat_g2_cheek.bundle"),
            new Part(Bipod, "622b397c9a3d4327e41843b6", "assets/content/weapons/animated_mods/bipods/bipod_famas_giat_famas_g2_std.bundle"),
        };

        foreach (var part in parts)
        {
            Create(part.Id, part.Donor, part.Bundle);
        }

        Create(Gun, Aug, "assets/content/weapons/famas/weapon_giat_famas_g2_556x45_container.bundle");
        templateTable.Items[Gun].Properties!.DefMagType = live["presets"]!["default"]!.AsArray()
            .Select(i => i!.GetValue<string>())
            .First(i => templateTable.Items[i].Properties!.Cartridges?.Any() == true);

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

        var standard = Assembly("preset", "default");
        AddPreset("defaultpreset", "FAMAS G2", standard, Gun);
        AddPreset("dppreset", "FAMAS G2 DeltaPoint", Assembly("dppreset", "dp"), null);
        foreach (var part in parts)
        {
            var offer = live["items"]![part.Id]!["offer"]!;
            Sell(Id(part.Id + "offer"), offer["trader"]!.GetValue<string>(), offer["currency"]!.GetValue<string>(),
                offer["price"]!.GetValue<double>(), offer["level"]!.GetValue<int>(), offer["limit"]!.GetValue<int>(),
                [new Item { Id = Id(part.Id + "offer"), Template = part.Id }]);
        }

        AddMastery();
        AddToPmcs(Gun, [Gun, .. parts.Select(p => p.Id)]);

        // live has no trader offer for the whole rifle
        var assembled = Assembly("sale", "default");
        Sell(assembled[0].Id, Peacekeeper, Usd, 850, 2, 0, assembled);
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
        var path = ModFile("slots.json");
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
        config.Mastering = [.. config.Mastering, new Mastering { Name = "FAMAS", Templates = [new MongoId(Gun)], Level2 = live["mastery"]!["level2"]!.GetValue<int>(), Level3 = live["mastery"]!["level3"]!.GetValue<int>() }];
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
                        && !s.Name!.StartsWith("mod_tactical_"))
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

    private void Create(string id, string donor, string bundle)
    {
        var data = live["items"]![id]!;
        var name = data["name"]!.GetValue<string>();
        var price = data["price"]!.GetValue<double>();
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
                ["en"] = new() { Name = name, ShortName = data["short"]!.GetValue<string>(), Description = data["description"]!.GetValue<string>() },
            },
        }, System.Reflection.Assembly.GetExecutingAssembly());

        if (result.Success != true)
        {
            throw new InvalidOperationException($"{name}: {string.Join("; ", result.Errors ?? [])}");
        }

        var item = templateTable.Items[id];
        var merged = JsonNode.Parse(jsonUtil.Serialize(item.Properties)!)!.AsObject();
        foreach (var (key, value) in data["props"]!.AsObject())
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

    // Hangs each part of a live preset on the first open slot that takes it.
    private List<Item> Assembly(string seed, string preset)
    {
        var left = live["presets"]![preset]!.AsArray().Select(i => i!.GetValue<string>()).Where(i => i != Gun).ToList();
        var items = new List<Item> { new() { Id = Id(seed + "gun"), Template = Gun } };
        for (var at = 0; at < items.Count; at++)
        {
            var parent = items[at];
            foreach (var slot in templateTable.Items[parent.Template].Properties!.Slots ?? [])
            {
                var filter = slot.Properties!.Filters!.First().Filter!;
                var tpl = left.FirstOrDefault(i => filter.Contains(new MongoId(i)));
                if (tpl is null)
                {
                    continue;
                }

                left.Remove(tpl);
                items.Add(new Item { Id = Id(seed + slot.Name + tpl), Template = tpl, ParentId = parent.Id, SlotId = slot.Name });
            }
        }

        if (left.Count > 0)
        {
            logger.Warning($"[FAMAS] {preset} preset: no slot for {string.Join(", ", left)}");
        }

        return items;
    }

    private void AddPreset(string seed, string name, List<Item> items, string? encyclopedia)
    {
        var id = Id(seed);
        globalTable.ItemPresets[id] = new Preset
        {
            Id = id,
            Type = "Preset",
            Name = name,
            Parent = items[0].Id,
            Items = items,
            Encyclopedia = encyclopedia,
            ChangeWeaponName = false,
        };
    }

    private void Sell(MongoId offer, string trader, string currency, double price, int level, int limit, List<Item> items)
    {
        var assort = tradersTable[trader].Assort!;
        items[0].ParentId = "hideout";
        items[0].SlotId = "hideout";
        items[0].Upd = new Upd { UnlimitedCount = true, StackObjectsCount = 9999999 };
        if (limit > 0)
        {
            items[0].Upd!.BuyRestrictionMax = limit;
            items[0].Upd!.BuyRestrictionCurrent = 0;
        }

        assort.Items.AddRange(items);
        assort.BarterScheme[offer] = [[new BarterScheme { Count = price, Template = currency }]];
        assort.LoyalLevelItems[offer] = level;
    }

    private static string ModFile(string name) => System.IO.Path.Combine(
        System.IO.Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location)!, name);

    // Stable ids so saved profiles keep their items across restarts.
    private static string Id(string salt) =>
        Convert.ToHexStringLower(MD5.HashData(Encoding.UTF8.GetBytes("20fpsguy.famas:" + salt)))[..24];
}
