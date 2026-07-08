using System.Text.Json;
using System.Text.Encodings.Web;

namespace BATL2.Core.Domain;

public static class StudentMechanicRuleTypes
{
    public const string GlobalCost = "global_cost";
    public const string ExCardOrder = "ex_card_order";
    public const string ExCost = "ex_cost";
}

public static class StudentMechanicRuleRouter
{
    public static StudentMechanicRuleSet Route(string? json)
    {
        if (!StudentMechanicsCodec.TryParse(json, out var profile, out var parseError))
        {
            return StudentMechanicRuleSet.Failed($"机制识别失败：{parseError}");
        }

        var globalCostRules = new List<StudentMechanicRule>();
        var exCardOrderCharacters = new List<string>();
        var exCostCharacters = new List<string>();
        var exCostRules = new List<StudentMechanicRule>();

        for (var index = 0; index < profile.Rules.Count; index++)
        {
            var rule = profile.Rules[index];
            // Compatibility: rules written before the type field was introduced were all global-cost rules.
            var type = string.IsNullOrWhiteSpace(rule.Type)
                ? StudentMechanicRuleTypes.GlobalCost
                : rule.Type.Trim().ToLowerInvariant();
            switch (type)
            {
                case StudentMechanicRuleTypes.GlobalCost:
                    globalCostRules.Add(rule);
                    break;
                case StudentMechanicRuleTypes.ExCardOrder:
                    if (!TryCharacter(rule.Parameters, out var cardCharacter))
                    {
                        return StudentMechanicRuleSet.Failed($"机制识别失败：rules[{index}] 的 ex_card_order 规则缺少 character");
                    }
                    exCardOrderCharacters.Add(cardCharacter);
                    break;
                case StudentMechanicRuleTypes.ExCost:
                    if (TryInteger(rule.Parameters, "ex_index", out _) &&
                        TryInteger(rule.Parameters, "max_extra_cost", out _))
                    {
                        exCostRules.Add(rule);
                        break;
                    }
                    if (!TryCharacter(rule.Parameters, out var costCharacter))
                    {
                        return StudentMechanicRuleSet.Failed($"机制识别失败：rules[{index}] 的 ex_cost 规则缺少 character");
                    }
                    exCostCharacters.Add(costCharacter);
                    exCostRules.Add(rule);
                    break;
                default:
                    return StudentMechanicRuleSet.Failed($"机制识别失败：rules[{index}] 使用未知类型“{type}”");
            }
        }

        return new(globalCostRules, exCardOrderCharacters, exCostCharacters, string.Empty, exCostRules);
    }

    public static string CreateCharacterRuleTemplate(string type, string character) =>
        JsonSerializer.Serialize(
            new
            {
                schema_version = 1,
                rules = new[]
                {
                    new
                    {
                        type,
                        parameters = new { character }
                    }
                }
            },
            new JsonSerializerOptions
            {
                WriteIndented = true,
                Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            });

    private static bool TryCharacter(IReadOnlyDictionary<string, JsonElement> parameters, out string character)
    {
        if (parameters.TryGetValue("character", out var element) && element.ValueKind == JsonValueKind.String)
        {
            character = element.GetString()?.Trim() ?? string.Empty;
            return character.Length > 0;
        }
        character = string.Empty;
        return false;
    }

    private static bool TryInteger(
        IReadOnlyDictionary<string, JsonElement> parameters,
        string key,
        out int value)
    {
        if (parameters.TryGetValue(key, out var element) && element.TryGetInt32(out value))
        {
            return true;
        }

        value = 0;
        return false;
    }
}

public sealed record StudentMechanicRuleSet(
    IReadOnlyList<StudentMechanicRule> GlobalCostRules,
    IReadOnlyList<string> ExCardOrderCharacters,
    IReadOnlyList<string> ExCostCharacters,
    string Error,
    IReadOnlyList<StudentMechanicRule> ExCostRules)
{
    public static StudentMechanicRuleSet Failed(string error) => new([], [], [], error, []);
}
