using System.Text.Json;
using System.Text.Encodings.Web;
using System.Text.Json.Serialization;

namespace BATL2.Core.Domain;

public enum StageOtherUnitKind
{
    Enemy,
    NeutralDevice,
    Ally
}

public sealed class EnemyProfile
{
    [JsonPropertyName("app_version")]
    public string AppVersion { get; init; } = string.Empty;

    [JsonPropertyName("schema_version")]
    public int SchemaVersion { get; init; } = 1;

    [JsonPropertyName("file_name")]
    public string FileName { get; init; } = string.Empty;

    [JsonPropertyName("main_enemy_name")]
    public string MainEnemyName { get; init; } = string.Empty;

    [JsonPropertyName("main_enemy_image_path")]
    public string MainEnemyImagePath { get; init; } = string.Empty;

    [JsonPropertyName("common_name")]
    public string CommonName { get; init; } = string.Empty;

    [JsonPropertyName("armor_type")]
    public string ArmorType { get; init; } = "Light";

    [JsonPropertyName("battle_time_seconds")]
    public double BattleTimeSeconds { get; init; } = 240;

    [JsonPropertyName("initial_cost_delay_seconds")]
    public double InitialCostDelaySeconds { get; init; } = 2;

    [JsonPropertyName("is_unrestricted_battle")]
    public bool IsUnrestrictedBattle { get; init; }

    [JsonPropertyName("other_units")]
    public List<StageOtherUnitProfile> OtherUnits { get; init; } = [];

    [JsonPropertyName("note")]
    public string Note { get; init; } = string.Empty;

    [JsonPropertyName("mechanics_json")]
    public string MechanicsJson { get; init; } = EnemyMechanicsCodec.DefaultJson;

    [JsonPropertyName("special_mechanic")]
    public string SpecialMechanicId { get; init; } = StageMechanicsCodec.None;
}

public sealed class StageOtherUnitProfile
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; init; } = string.Empty;

    [JsonPropertyName("kind")]
    public StageOtherUnitKind Kind { get; init; } = StageOtherUnitKind.Enemy;

    [JsonPropertyName("is_template_generated")]
    public bool IsTemplateGenerated { get; init; }
}

public static class EnemyMechanicsCodec
{
    public const string DefaultJson = "{\"schema_version\":1,\"rules\":[]}";

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() }
    };
}
