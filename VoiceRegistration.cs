using System.Text.Json;
using System.Text.Json.Serialization;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Spt.Tables;

namespace FemalePMCVoice;

// WTT CommonLib has no 5.0 build, so the few database edits it made are done here.
[Injectable]
public class VoiceRegistration(TemplateTable templateTable, LocaleTable localeTable)
{
    private const string VoiceParent = "5fc100cf95572123ae738483";

    public void Register(string jsonPath)
    {
        var voices = JsonSerializer.Deserialize<Dictionary<string, VoiceDef>>(File.ReadAllText(jsonPath))!;
        foreach (var (id, def) in voices)
        {
            templateTable.Customization[id] = new CustomizationItem
            {
                Id = id,
                Name = def.Name,
                Parent = VoiceParent,
                Type = "Item",
                Properties = new CustomizationProperties
                {
                    Name = def.Name,
                    ShortName = def.Name,
                    Description = def.Name,
                    Side = def.Sides,
                    Prefab = new PrefabOrName(def.Name),
                    AvailableAsDefault = def.AddVoiceToPlayer,
                },
            };

            if (def.AddVoiceToPlayer)
            {
                templateTable.Character.Add(id);
                templateTable.CustomisationStorage.Add(new CustomisationStorage
                {
                    Id = new MongoId(id),
                    Source = CustomisationSource.DEFAULT,
                    Type = CustomisationType.VOICE,
                });
            }

            foreach (var (code, locale) in localeTable.Global)
            {
                var name = def.Locales.GetValueOrDefault(code) ?? def.Locales["en"];
                locale.AddTransformer(data =>
                {
                    if (data is not null) data[$"{id} Name"] = name;
                    return data;
                });
            }
        }
    }

    private record VoiceDef
    {
        [JsonPropertyName("name")] public string Name { get; init; } = "";
        [JsonPropertyName("locales")] public Dictionary<string, string> Locales { get; init; } = [];
        [JsonPropertyName("addVoiceToPlayer")] public bool AddVoiceToPlayer { get; init; }
        [JsonPropertyName("sideSpecificVoice")] public List<string> Sides { get; init; } = ["Usec", "Bear"];
    }
}
