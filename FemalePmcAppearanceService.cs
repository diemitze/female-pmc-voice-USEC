using HarmonyLib;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Generators.Bot;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Spt.Bots;
using SPTarkov.Server.Core.Models.Spt.Mod;
using SPTarkov.Server.Core.Models.Spt.Tables;
using BotCustomization = SPTarkov.Server.Core.Models.Eft.Common.Tables.Customization;

namespace FemalePMCVoice;

// Turns a USEC PMC with any female part (usually the voice) fully female, so bots never get
// a female voice on a male head. Heads come from W.A.A.C. and/or DLC - COD Head Pack 1;
// outfits from W.A.A.C., DLC.FemaleClothes or Fem Reshape Everything (all optional).
[Injectable(TypePriority = OnLoadOrder.GameCallbacks + 3)]
public class FemalePmcAppearanceService(
    TemplateTable templateTable,
    IReadOnlyList<SptMod> loadedMods,
    ISptLogger<FemalePmcAppearanceService> logger
) : IOnLoad
{
    private const string FemReshapeGuid = "com.trappuss.femreshapeeverything";
    private const string PbtHarmonyId = "com.local.pbt.server";
    internal const string PbtGuid = "com.local.pbt";

    private const string FemaleUsecVoiceId = "67a1c4f2e8b3d5a09f12c7b4";

    private static readonly List<string> WacVoiceIds =
    [
        "6749e134736238b84464bb7f", // Nadya
        "6749e135883e9b409e5504ad", // Penny
        "6749e1375921eb569cc77a28", // Lara
        "6749e1385477cbdf06903338", // Zoey
    ];

    private static readonly List<string> WacHeadIds =
    [
        "6749e240101f7a863857863e",
        "6749e2421d2b9dac29c8df16",
        "6749e243618fa7b43976dbbd",
        "6749e244270c65fe94b07956",
        "6749e247662574ff0fa3bf4b",
        "6749e24911cd1bb602995a75",
        "6749e24bf0c915b2c3875d0b",
        "6749e24eea7b9c198a4f781f",
        "6749e24ffb3128d15415fc64",
        "6749e251f1dfaf8b8980da5e",
        "6749e255a905c48df0c5011c",
    ];

    // DLC - COD Head Pack 1, all female. WTT only adds them for players, never to bot pools.
    private static readonly List<string> CodHeadIds =
    [
        "6af6a80ff5e87524d4719e47", // Eve Macarro [BO6]
        "6af6a80f480759ecf3719e48", // Eve Macarro Ruska Rogue [BO6]
        "6af6b8914f5238c608d01d79", // Grey Frayed [BO6]
        "6af6a80fa8eabfce86719e4c", // Grey Samantha's PJs [BO6]
        "6af6a80f04ab723a3e719e51", // Maya Crimson Chaos [BO6]
        "6af6a80ff9463d8701719e52", // Maya Player 115 [BO6]
        "6af6a80fe759fd5144719e53", // Maya Vengeance [BO6]
        "6af6a80fa60903179c719e54", // Park Survivor's Grit [BO6]
        "6af6a80ffd93a4c44f719e4a", // Fifty Fifty Steel Heart [BO7]
        "6af6a80fbc476156ae719e4d", // Kagan Ruling Venture [BO7]
        "6af850004a03c671310a5d55", // Park Double Agent [Cold War]
        "6af850004b60cac90d0a5d56", // Park Heist [Cold War]
        "6af85000d8773c20130a5d57", // Portnova Bittersweet [Cold War]
        "6af850003c8d5df9c50a5d5b", // Wraith Disruptor [Cold War]
        "6af84f5165c09645c9e0df17", // Calisto Deluge [MWII]
        "6af84f511f77d9fbcde0df18", // Calisto Violent In Violet [MWII]
        "6af84f519b4c6e1ba0e0df1b", // Nova Default [MWII]
        "6af84f517cfbee5750e0df1c", // Roze Sheathed Blade [MWII]
        "6af84f513434b80f45e0df1e", // Valeria Blackcell [MWII]
        "6af84f51f18332589be0df1f", // Valeria El Sin Nombre [MWII]
        "6af84fb40268424eb102e28c", // Mara Chem Division [MW2019]
        "6af84fb45b0a78663802e290", // Roze Torn Veil [MW2019]
        "6af227f0930137e1390b4793", // Firecracker Default [MWIII]
        "6af227f0f771795d1c0b4794", // Izzy Default [MWIII]
        "6af682dd41c6b975758d86b2", // Kleo Default (No Beret) [MWIII]
        "6af227f0f51c6a640e0b4796", // Lara Croft Default [MWIII]
        "6af227f0eeec4da6a30b4797", // Michonne Default [MWIII]
        "6af227f091fbe98a8a0b4798", // Nicki Minaj Default [MWIII]
        "6af227f0f57030aa8b0b4799", // Nova Default [MWIII]
        "6af227f0c1f6f0eadf0b479a", // Rhea Ripley Mami [MWIII]
        "6af227f03d132a7e5c0b479b", // Starlight Default [MWIII]
        "6af227f0bc0d2e62cf0b479c", // Valeria Default [MWIII]
        "6af8f49a6a57e41879bd92ef", // Minhee Hourglass [MW4]
        "6af84f9339373855d73b301b", // Simone Default [MW4]
        "6af84f931143bb0d623b301c", // Valen Default [MW4]
        "6af84f939b03fabd793b301d", // Valeria 4_1 [MW4]
        "6af84f93b5005c162c3b301e", // Valeria Default (No Mask) [MW4]
    ];

    private static readonly List<ClothingSet> PredefinedSets =
    [
        new("67480383b253d50226f3becd", "674803a3e68064334083a248", "67480396eda19f232a648533"), // Lara
        new("674803aaa746bc558c564a95", "674803b9267a8f14fd94aa45", "674803ac54617384f15d0fb5"), // Elena
        new("674803c084fc853c33cf7d6b", "674803ce19f3cb8d8a61b744", "674803c288da91d7a1ead784"), // Arabic Soldier
        new("674803dbfa8cadd56c5dea49", "674803e6e6a2a8cceff3cd11", "674803dcd8f6a3f4a153997e"), // Roze Virago
        new("674803ef6fb7d2f0b38fcc2d", "674803f59ab5902a9719a91e", "674803f0fa53fe247667efc7"), // Kleo Blackcell
        new("674803fc14cfddda2a2d86ab", "6748040491be032fda2b9c80", "674803fe3142a2853804a0f5"), // Roze Standard
        new("67480408f6e6654a7865fee7", "6748040f79b424b50780beb7", "67480409eb5288be39433343"), // Kleo Fission
        new("67480413496c17c5f5f3c7ab", "6748041a73f4d46a803ba8ee", "67480414aab2c73fc524b6a5"), // Valeria Standard
        new("6748041f4c9e10f6c3df65d5", "6748042731d67705b50e06a9", "6748042241b1c5d48e155832"), // Valeria Blackcell
        new("6748042d8cca47dd189736c2", "67480433b9078bef9c64344f", "6748042eadfa4ceed5e748f9"), // Zoey Zombie
    ];

    private static readonly List<string> UsecTopIds =
    [
        "679ebe6eee23f42164000049", // USEC Adaptive Combat
        "679ebe6eee23f4216400004d", // USEC Mission
        "679ebe6eee23f42164000051", // USEC Urban Responder
        "679ebe6eee23f42164000055", // USEC Softshell Flexion
        "679ebe6eee23f42164000079", // USEC Woodland Infiltrator
        "679ebe6eee23f4216400007d", // USEC Boss Delta
        "679ebe6eee23f421640000ce", // USEC Agressor TAC
        "679ebe6eee23f421640000d2", // USEC Cereum
        "679ebe6eee23f421640000d6", // USEC Night Patrol
        "679ebe6eee23f421640000da", // USEC TIER2
        "679ebe6eee23f421640000fa", // USEC AC Ranger Green
        "679ebe6eee23f421640000fe", // USEC Commando
        "679ebe6eee23f42164000102", // USEC BOSS Delta MC
        "679ebe6eee23f42164000154", // USEC Sandstone
        "679ebe6eee23f42164000158", // USEC Chameleon
        "679ebe6eee23f4216400015c", // USEC PCU Ironsight
        "679ebe6eee23f42164000160", // USEC VEKTOR
        "679ebe6eee23f42164000174", // USEC Standard
    ];

    private static readonly List<string> UsecBottomIds =
    [
        "679ebe6eee23f42164000018", // USEC AC Ranger Green
        "679ebe6eee23f4216400001b", // USEC Taclife Terrain
        "679ebe6eee23f4216400001e", // USEC DesOps
        "679ebe6eee23f42164000021", // USEC Woodland Infiltrator
        "679ebe6eee23f42164000024", // USEC TIER2
        "679ebe6eee23f42164000027", // USEC Urban Responder
        "679ebe6eee23f4216400009c", // USEC Standard
        "679ebe6eee23f4216400009f", // USEC Rangemaster
        "679ebe6eee23f421640000a2", // USEC Commando
        "679ebe6eee23f421640000a5", // USEC Gen.2 Khyber
        "679ebe6eee23f421640000a8", // USEC TIER3
        "679ebe6eee23f421640000ab", // USEC Defender
        "679ebe6eee23f4216400011f", // USEC Deep Recon
        "679ebe6eee23f42164000122", // USEC Sage Warrior
        "679ebe6eee23f42164000125", // USEC K4
        "679ebe6eee23f4216400012b", // USEC Ranger Jeans
        "679ebe6eee23f4216400012e", // USEC TACRES
        "679ebe6eee23f42164000131", // USEC Defender WG
    ];

    private static readonly List<string> UsecHandsIds =
    [
        "679ebe6eee23f4216400004a",
        "679ebe6eee23f4216400004e",
        "679ebe6eee23f42164000052",
        "679ebe6eee23f42164000056",
        "679ebe6eee23f4216400007a",
        "679ebe6eee23f4216400007e",
        "679ebe6eee23f421640000cf",
        "679ebe6eee23f421640000d3",
        "679ebe6eee23f421640000d7",
        "679ebe6eee23f421640000db",
        "679ebe6eee23f421640000fb",
        "679ebe6eee23f421640000ff",
        "679ebe6eee23f42164000103",
        "679ebe6eee23f42164000155",
        "679ebe6eee23f42164000159",
        "679ebe6eee23f4216400015d",
        "679ebe6eee23f42164000161",
        "679ebe6eee23f42164000175",
    ];

    private static readonly List<string> AllFemaleVoiceIds = [FemaleUsecVoiceId, .. WacVoiceIds];
    private static readonly HashSet<string> FemaleVoiceSet = new(AllFemaleVoiceIds);
    private static readonly HashSet<string> FemaleHeadSet = new(WacHeadIds.Concat(CodHeadIds));
    private static readonly HashSet<string> FemaleTopSet = new(PredefinedSets.Select(s => s.TopId).Concat(UsecTopIds));
    private static readonly HashSet<string> FemaleBottomSet = new(PredefinedSets.Select(s => s.BottomId).Concat(UsecBottomIds));
    private static readonly HashSet<string> FemaleHandsSet = new(PredefinedSets.Select(s => s.HandsId).Concat(UsecHandsIds));

    private static ISptLogger<FemalePmcAppearanceService> _logger = null!;
    private static TemplateTable _templates = null!;
    private static readonly object DetectLock = new();
    // Bots can be generated in parallel; volatile so a set flag means the results are visible.
    private static volatile bool _detected;
    private static bool _wacAvailable;
    private static bool _dlcAvailable;
    private static bool _femReshapeLoaded;
    private static bool _pbtLoaded;
    private static List<string> _headPool = [];
    private static List<Outfit> _outfits = [];

    private enum Outfit { WacSet, UsecMix, OwnOutfit }

    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        _logger = logger;
        _templates = templateTable;
        _femReshapeLoaded = loadedMods.Any(m => m.ModMetadata.ModGuid == FemReshapeGuid);
        _pbtLoaded = loadedMods.Any(m => m.ModMetadata.ModGuid == PbtGuid);

        var target = AccessTools.Method(typeof(BotGenerator), "PrepareAndGenerateBot");
        if (target is null)
        {
            logger.Warning(
                "[FemalePmcAppearance] BotGenerator.PrepareAndGenerateBot not found - " +
                "appearance completion disabled.");
            return Task.CompletedTask;
        }

        // PBT's postfix swaps in a persistent career head and voice, which undid ours and left
        // male heads on female outfits, so look at the bot after it.
        var postfix = new HarmonyMethod(
            AccessTools.Method(typeof(FemalePmcAppearanceService), nameof(PrepareAndGenerateBotPostfix)))
        {
            priority = Priority.Last,
            after = [PbtHarmonyId],
        };
        new Harmony("com.20fpsguy.femalepmcvoice.appearance").Patch(target, postfix: postfix);

        logger.Success("[FemalePmcAppearance] USEC female appearance completion patch applied.");
        return Task.CompletedTask;
    }

    // None of these mods add their parts to the bot pools, only to the customization table, and
    // they may register after us, so look once when the first bot is generated.
    private static void DetectMods()
    {
        lock (DetectLock)
        {
            if (_detected) return;

            var ids = _templates.Customization.Keys.Select(k => k.ToString()).ToHashSet();
            var wacHeads = WacHeadIds.Where(ids.Contains).ToList();
            var codHeads = CodHeadIds.Where(ids.Contains).ToList();
            _wacAvailable = wacHeads.Count > 0;
            _dlcAvailable = UsecTopIds.Any(ids.Contains);
            _headPool = [.. wacHeads, .. codHeads];

            // Fem Reshape reshapes any outfit on the client, so the bot's own USEC outfit is
            // as good a pick as a female one. Without any outfit mod it is the only pick.
            _outfits = [];
            if (_wacAvailable) _outfits.Add(Outfit.WacSet);
            if (_dlcAvailable) _outfits.Add(Outfit.UsecMix);
            if (_femReshapeLoaded || _outfits.Count == 0) _outfits.Add(Outfit.OwnOutfit);

            if (_headPool.Count > 0)
                _logger.Info(
                    $"[FemalePmcAppearance] female heads: {wacHeads.Count} W.A.A.C., {codHeads.Count} COD Head Pack. " +
                    $"Outfits: {string.Join(", ", _outfits)}.");
            else
                _logger.Warning(
                    "[FemalePmcAppearance] no female heads found (install W.A.A.C. or DLC - COD Head Pack 1). " +
                    "Appearance completion disabled.");

            _detected = true;
        }
    }

    private static void PrepareAndGenerateBotPostfix(ref BotBase __result, BotGenerationDetails botGenerationDetails)
    {
        try
        {
            if (!_detected) DetectMods();
            if (_headPool.Count == 0) return;
            if (__result is null) return;
            if (!botGenerationDetails.IsPmc || botGenerationDetails.Side != "Usec") return;

            var cust = __result.Customization;
            if (cust is null) return;

            var headFemale = IsIn(FemaleHeadSet, cust.Head);
            var voiceFemale = IsIn(FemaleVoiceSet, cust.Voice);
            var bodyFemale = IsIn(FemaleTopSet, cust.Body);
            var feetFemale = IsIn(FemaleBottomSet, cust.Feet);
            var handsFemale = IsIn(FemaleHandsSet, cust.Hands);

            // PBT gives every named PMC its saved career voice, so the voice pool weight never
            // reaches them. Roll the chance per name instead, the same answer every raid.
            var pbtFemale = _pbtLoaded && PbtRollsFemale(__result.Info?.Nickname);

            var anyFemale = pbtFemale || headFemale || voiceFemale || bodyFemale || feetFemale || handsFemale;
            var allFemale = headFemale && voiceFemale && bodyFemale && feetFemale && handsFemale;

            if (!anyFemale || allFemale) return;

            // Seeded by name so a named PMC that comes back (PBT careers) keeps the same look.
            var rng = SeededRandom(__result.Info?.Nickname);

            if (!headFemale)
                cust.Head = Pick(rng, _headPool);

            // W.A.A.C. voices only exist with W.A.A.C. installed.
            if (!voiceFemale)
                cust.Voice = _wacAvailable ? Pick(rng, AllFemaleVoiceIds) : FemaleUsecVoiceId;

            // A fully female outfit stays; a half female one must not be kept as it is.
            var outfitFemale = bodyFemale && feetFemale && handsFemale;
            var outfits = outfitFemale || !(bodyFemale || feetFemale || handsFemale)
                ? _outfits
                : _outfits.Where(o => o != Outfit.OwnOutfit).DefaultIfEmpty(Outfit.OwnOutfit).ToList();

            switch (outfitFemale ? Outfit.OwnOutfit : Pick(rng, outfits))
            {
                case Outfit.WacSet: ApplyPredefinedSet(cust, rng); break;
                case Outfit.UsecMix: ApplyRandomUsecMix(cust, rng); break;
            }

            _logger.Debug("[FemalePmcAppearance] Completed partial female appearance on a USEC PMC.");
        }
        catch (Exception e)
        {
            _logger.Error($"[FemalePmcAppearance] Postfix error: {e}");
        }
    }

    private static bool IsIn(HashSet<string> set, MongoId? id) => id is { } v && set.Contains(v);

    private static Random SeededRandom(string? name) =>
        string.IsNullOrEmpty(name) ? new Random() : new Random((int)StableHash(name));

    // FNV-1a: string.GetHashCode changes every server start.
    private static uint StableHash(string text)
    {
        var hash = 2166136261u;
        foreach (var ch in text) hash = (hash ^ ch) * 16777619u;
        return hash;
    }

    private static bool PbtRollsFemale(string? name)
    {
        if (string.IsNullOrEmpty(name)) return false;
        var chance = Math.Clamp(FemalePMCVoiceMod.Config.BotVoiceChancePercent, 0d, 95d) / 100d;
        // Salted so the roll doesn't line up with the head and outfit picks from the same name.
        return StableHash("female:" + name) / (double)uint.MaxValue < chance;
    }

    private static T Pick<T>(Random rng, IReadOnlyList<T> list) => list[rng.Next(list.Count)];

    private static void ApplyPredefinedSet(BotCustomization cust, Random rng)
    {
        var set = Pick(rng, PredefinedSets);
        cust.Body = set.TopId;
        cust.Feet = set.BottomId;
        cust.Hands = set.HandsId;
    }

    private static void ApplyRandomUsecMix(BotCustomization cust, Random rng)
    {
        cust.Body = Pick(rng, UsecTopIds);
        cust.Feet = Pick(rng, UsecBottomIds);
        cust.Hands = Pick(rng, UsecHandsIds);
    }

    public record ClothingSet(string TopId, string BottomId, string HandsId);
}
