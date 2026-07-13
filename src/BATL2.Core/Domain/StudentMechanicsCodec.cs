using System.Text.Json;
using System.Text.Json.Serialization;

namespace BATL2.Core.Domain;

public static class StudentMechanicsCodec
{
    public const string DefaultJson = "{\"schema_version\":1,\"rules\":[]}";

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static bool TryParse(
        string? json,
        out StudentMechanicsProfile profile,
        out string error)
    {
        try
        {
            profile = JsonSerializer.Deserialize<StudentMechanicsProfile>(
                string.IsNullOrWhiteSpace(json) ? DefaultJson : json,
                Options) ?? new StudentMechanicsProfile();
            if (profile.SchemaVersion < 1)
            {
                error = "schema_version 必须大于等于 1";
                return false;
            }

            if (profile.ExOptions.Any(option => string.IsNullOrWhiteSpace(option.OptionId)) ||
                profile.ExOptions.Select(option => option.OptionId).Distinct(StringComparer.Ordinal).Count() != profile.ExOptions.Count)
            {
                error = "ex_options 必须包含非空且不重复的 option_id";
                return false;
            }

            if (profile.ExOptions.Any(option => option.Effects.Count > 5) || profile.NormalEffects.Count > 5)
            {
                error = "每种 EX/NS 的 effects 最多包含 5 个效果";
                return false;
            }

            error = string.Empty;
            return true;
        }
        catch (JsonException ex)
        {
            profile = new StudentMechanicsProfile();
            error = ex.Message;
            return false;
        }
    }
}

public sealed class StudentMechanicsProfile
{
    [JsonPropertyName("schema_version")]
    public int SchemaVersion { get; init; } = 1;

    [JsonPropertyName("rules")]
    public List<StudentMechanicRule> Rules { get; init; } = [];

    [JsonPropertyName("ex_options")]
    public List<StudentExOption> ExOptions { get; init; } = [];

    [JsonPropertyName("normal_effects")]
    public List<StudentSkillEffect> NormalEffects { get; init; } = [];

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; init; }
}

public sealed class StudentExOption
{
    [JsonPropertyName("option_id")]
    public string OptionId { get; init; } = string.Empty;

    [JsonPropertyName("label")]
    public string Label { get; init; } = string.Empty;

    [JsonPropertyName("cost")]
    public int Cost { get; init; }

    [JsonPropertyName("effect_kind")]
    public SkillEffectKind EffectKind { get; init; } = SkillEffectKind.Default;

    [JsonPropertyName("pre_cast_seconds")]
    public double PreCastSeconds { get; init; }

    [JsonPropertyName("duration_seconds")]
    public double DurationSeconds { get; init; }

    [JsonPropertyName("projectile_seconds")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double ProjectileSeconds { get; init; }

    [JsonPropertyName("recovery_seconds")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double RecoverySeconds { get; init; }

    [JsonPropertyName("default_target")]
    public SkillDefaultTargetKind DefaultTarget { get; init; } = SkillDefaultTargetKind.Self;

    [JsonPropertyName("effects")]
    public List<StudentSkillEffect> Effects { get; init; } = [];
}

public sealed class StudentSkillEffect
{
    [JsonPropertyName("effect_kind")]
    public SkillEffectKind EffectKind { get; init; } = SkillEffectKind.Default;

    [JsonPropertyName("pre_cast_seconds")]
    public double PreCastSeconds { get; init; }

    [JsonPropertyName("duration_seconds")]
    public double DurationSeconds { get; init; }

    [JsonPropertyName("default_target")]
    public SkillDefaultTargetKind? DefaultTarget { get; init; }
}

public sealed class StudentMechanicRule
{
    [JsonPropertyName("type")]
    public string Type { get; init; } = string.Empty;

    [JsonPropertyName("rule_id")]
    public string RuleId { get; init; } = string.Empty;

    [JsonPropertyName("parameters")]
    public Dictionary<string, JsonElement> Parameters { get; init; } = [];

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; init; }
}
