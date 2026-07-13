using System.Text.Json;
using System.Text.Encodings.Web;
using System.Text.Json.Serialization;

namespace BATL2.Core.Domain;

public static class StageMechanicRuleTypes
{
    public const string GlobalCostDirectChange = "global_cost_direct_change";
    public const string AllyCostRecoveryBuff = "ally_cost_recovery_buff";
    public const string AllyBuff = "ally_buff";
    public const string ChokmahBallistaControlDevice = "chokmah_ballista_control_device";
}

public static class StageMechanicTimingModes
{
    public const string ManualPoint = "manual_point";
    public const string ManualInterval = "manual_interval";
    public const string FixedPoint = "fixed_point";
    public const string FixedInterval = "fixed_interval";
    public const string FloatingFixedDuration = "floating_fixed_duration";
    public const string TriggeredStateMachine = "triggered_state_machine";
    public const string LinkedChange = "linked_change";
}

public static class StageMechanicsCodec
{
    public const string None = "none";
    public const string SendOff = "send_off";
    public const string DirectCostChange = "direct_cost_change";
    public const string CostRecoveryBuff = "cost_recovery_buff";
    public const string AllyBuff = "ally_buff";
    public const string TheFuryOfSet = "the_fury_of_set";
    public const string ChokmahFireDragon = "chokmah_fire_dragon";
    public const string GregoriusLu = "gregorius_lu";
    public const string DefaultJson = "{\"schema_version\":1,\"rules\":[]}";

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() }
    };

    public static IReadOnlyList<StageSpecialMechanicOption> Options { get; } =
    [
        new(None, "无"),
        new(DirectCostChange, "全局费用直接变动"),
        new(CostRecoveryBuff, "我方回费力 Buff"),
        new(AllyBuff, "我方其他 Buff"),
        new(TheFuryOfSet, "赛特之怒"),
        new(ChokmahFireDragon, "获刻玛（火龙）"),
        new(GregoriusLu, "格里高利 LU")
    ];

    public static StageSpecialMechanicOption Find(string? id)
    {
        return Options.FirstOrDefault(item => string.Equals(item.Id, id, StringComparison.Ordinal)) ?? Options[0];
    }

    public static string DetectTemplateId(string? json)
    {
        if (!TryParse(json, out var profile, out _) || profile.Rules.Count == 0)
        {
            return None;
        }

        if (profile.Rules.Any(rule => rule.Type == StageMechanicRuleTypes.ChokmahBallistaControlDevice))
        {
            return ChokmahFireDragon;
        }
        if (profile.Rules.Any(rule => rule.MechanismId.StartsWith("gregorius_lu_", StringComparison.Ordinal)))
        {
            return GregoriusLu;
        }
        if (profile.Rules.Any(rule => rule.MechanismId.StartsWith("the_fury_of_set_", StringComparison.Ordinal)))
        {
            return TheFuryOfSet;
        }
        if (profile.Rules.Count == 1)
        {
            return profile.Rules[0].Type switch
            {
                StageMechanicRuleTypes.GlobalCostDirectChange => DirectCostChange,
                StageMechanicRuleTypes.AllyCostRecoveryBuff => CostRecoveryBuff,
                StageMechanicRuleTypes.AllyBuff => AllyBuff,
                _ => None
            };
        }

        return None;
    }

    public static string CreateTemplate(string? id)
    {
        var normalized = Find(id).Id;
        return normalized switch
        {
            DirectCostChange => ToJson(new StageMechanicsProfile
            {
                Rules =
                [
                    new StageMechanicRule
                    {
                        Type = StageMechanicRuleTypes.GlobalCostDirectChange,
                        MechanismId = "stage_direct_cost_1",
                        DisplayName = "费用变动",
                        Timing = new StageMechanicTiming { Mode = StageMechanicTimingModes.ManualPoint },
                        Parameters = new Dictionary<string, JsonElement>
                        {
                            ["amount"] = ToElement(1.0)
                        }
                    }
                ]
            }),
            CostRecoveryBuff => ToJson(new StageMechanicsProfile
            {
                Rules =
                [
                    new StageMechanicRule
                    {
                        Type = StageMechanicRuleTypes.AllyCostRecoveryBuff,
                        MechanismId = "stage_cost_recovery_buff_1",
                        DisplayName = "回费力 Buff",
                        Timing = new StageMechanicTiming { Mode = StageMechanicTimingModes.ManualInterval },
                        Parameters = new Dictionary<string, JsonElement>
                        {
                            ["target"] = ToElement("all_allies"),
                            ["flat"] = ToElement(0),
                            ["percent"] = ToElement(0.0)
                        }
                    }
                ]
            }),
            AllyBuff => ToJson(new StageMechanicsProfile
            {
                Rules =
                [
                    new StageMechanicRule
                    {
                        Type = StageMechanicRuleTypes.AllyBuff,
                        MechanismId = "stage_ally_buff_1",
                        DisplayName = "其他 Buff",
                        Timing = new StageMechanicTiming { Mode = StageMechanicTimingModes.ManualInterval },
                        Parameters = new Dictionary<string, JsonElement>
                        {
                            ["target"] = ToElement("all_allies"),
                            ["buff_name"] = ToElement("未命名 Buff"),
                            ["description"] = ToElement("")
                        }
                    }
                ]
            }),
            TheFuryOfSet => ToJson(new StageMechanicsProfile
            {
                Rules =
                [
                    new StageMechanicRule
                    {
                        Type = StageMechanicRuleTypes.AllyCostRecoveryBuff,
                        MechanismId = "the_fury_of_set_stun_recovery_buff",
                        DisplayName = "赛特眩晕：回费力提升",
                        Timing = new StageMechanicTiming
                        {
                            Mode = StageMechanicTimingModes.FixedInterval,
                            StartSeconds = 235.2,
                            EndSeconds = 259.0
                        },
                        Parameters = new Dictionary<string, JsonElement>
                        {
                            ["target"] = ToElement("all_allies"),
                            ["flat"] = ToElement(500),
                            ["percent"] = ToElement(0.0),
                            ["source"] = ToElement("stage_mechanic"),
                            ["source_event"] = ToElement("the_fury_of_set_stun")
                        }
                    },
                    new StageMechanicRule
                    {
                        Type = StageMechanicRuleTypes.AllyBuff,
                        MechanismId = "the_fury_of_set_stun_stability_max_buff",
                        DisplayName = "安定值 max",
                        Timing = new StageMechanicTiming
                        {
                            Mode = StageMechanicTimingModes.FixedInterval,
                            StartSeconds = 235.2,
                            EndSeconds = 259.0
                        },
                        Parameters = new Dictionary<string, JsonElement>
                        {
                            ["target"] = ToElement("all_allies"),
                            ["buff_name"] = ToElement("安定值max"),
                            ["source"] = ToElement("stage_mechanic"),
                            ["description"] = ToElement("我方所有学生获得安定值max"),
                            ["source_event"] = ToElement("the_fury_of_set_stun")
                        }
                    }
                ]
            }),
            ChokmahFireDragon => ToJson(new StageMechanicsProfile
            {
                Rules =
                [
                    new StageMechanicRule
                    {
                        Type = StageMechanicRuleTypes.ChokmahBallistaControlDevice,
                        MechanismId = "chokmah_ballista_control_device_activation",
                        DisplayName = "弩炮控制装置开启",
                        Timing = new StageMechanicTiming
                        {
                            Mode = StageMechanicTimingModes.TriggeredStateMachine
                        },
                        Parameters = new Dictionary<string, JsonElement>
                        {
                            ["associated_unit_name"] = ToElement("ballista control device"),
                            ["associated_unit_display_name"] = ToElement("弩炮控制装置"),
                            ["associated_unit_kind"] = ToElement("enemy"),
                            ["striker_target"] = ToElement("all_striker_allies"),
                            ["striker_recovery_flat"] = ToElement(1000),
                            ["striker_recovery_percent"] = ToElement(0.0),
                            ["striker_buff_name"] = ToElement("必定暴击"),
                            ["enemy_target"] = ToElement("main_enemy"),
                            ["enemy_buff_name"] = ToElement("弩炮易伤"),
                            ["source"] = ToElement("stage_mechanic")
                        }
                    }
                ]
            }),
            GregoriusLu => ToJson(new StageMechanicsProfile
            {
                Rules =
                [
                    new StageMechanicRule
                    {
                        Type = StageMechanicRuleTypes.AllyBuff,
                        MechanismId = "gregorius_lu_damage_taken_debuff",
                        DisplayName = "承伤率提升",
                        Timing = new StageMechanicTiming
                        {
                            Mode = StageMechanicTimingModes.FixedInterval,
                            Occurrences =
                            [
                                FixedOccurrence("black_debuff_1", 38.267, 60, "黑面db"),
                                FixedOccurrence("white_debuff", 107.7, 60, "白面db"),
                                FixedOccurrence("black_debuff_2", 191.467, 60, "黑面db")
                            ]
                        },
                        Parameters = new Dictionary<string, JsonElement>
                        {
                            ["target"] = ToElement("main_enemy"),
                            ["buff_name"] = ToElement("承伤率提升"),
                            ["source"] = ToElement("stage_mechanic")
                        }
                    },
                    new StageMechanicRule
                    {
                        Type = StageMechanicRuleTypes.AllyBuff,
                        MechanismId = "gregorius_lu_ex_damage_buff",
                        DisplayName = "EX伤害率提升",
                        Timing = new StageMechanicTiming
                        {
                            Mode = StageMechanicTimingModes.FixedInterval,
                            Occurrences =
                            [
                                FixedOccurrence("white_buff", 72.667, 120, "白面buff"),
                                FixedOccurrence("black_buff", 156.433, 120, "黑面buff")
                            ]
                        },
                        Parameters = new Dictionary<string, JsonElement>
                        {
                            ["target"] = ToElement("all_allies"),
                            ["buff_name"] = ToElement("EX伤害率提升"),
                            ["source"] = ToElement("stage_mechanic")
                        }
                    },
                    new StageMechanicRule
                    {
                        Type = StageMechanicRuleTypes.AllyCostRecoveryBuff,
                        MechanismId = "gregorius_lu_stacking_cost_recovery",
                        DisplayName = "层叠回费力提升",
                        Timing = new StageMechanicTiming
                        {
                            Mode = StageMechanicTimingModes.FixedInterval,
                            Occurrences =
                            [
                                FixedOccurrenceToEnd("stack_1", 180.167, 840, "1层回费+后排必暴"),
                                FixedOccurrenceToEnd("stack_2", 190.167, 840, "2层回费"),
                                FixedOccurrenceToEnd("stack_3", 200.167, 840, "3层回费"),
                                FixedOccurrenceToEnd("stack_4", 210.167, 840, "4层回费"),
                                FixedOccurrenceToEnd("stack_5", 220.167, 840, "5层回费")
                            ]
                        },
                        Parameters = new Dictionary<string, JsonElement>
                        {
                            ["target"] = ToElement("all_allies"),
                            ["flat"] = ToElement(300),
                            ["percent"] = ToElement(0.0),
                            ["source"] = ToElement("stage_mechanic")
                        }
                    },
                    new StageMechanicRule
                    {
                        Type = StageMechanicRuleTypes.AllyBuff,
                        MechanismId = "gregorius_lu_special_guaranteed_critical",
                        DisplayName = "支援学生必定暴击",
                        Timing = new StageMechanicTiming { Mode = StageMechanicTimingModes.LinkedChange },
                        Parameters = new Dictionary<string, JsonElement>
                        {
                            ["target"] = ToElement("all_special_allies"),
                            ["buff_name"] = ToElement("必定暴击"),
                            ["linked_mechanism_id"] = ToElement("gregorius_lu_stacking_cost_recovery"),
                            ["linked_occurrence_id"] = ToElement("stack_1"),
                            ["source"] = ToElement("stage_mechanic")
                        }
                    }
                ]
            }),
            _ => DefaultJson
        };
    }

    private static StageMechanicOccurrence FixedOccurrence(
        string id,
        double startSeconds,
        double durationSeconds,
        string displayName) => new()
    {
        Id = id,
        StartSeconds = startSeconds,
        DurationSeconds = durationSeconds,
        DisplayName = displayName
    };

    private static StageMechanicOccurrence FixedOccurrenceToEnd(
        string id,
        double startSeconds,
        double endSeconds,
        string displayName) => new()
    {
        Id = id,
        StartSeconds = startSeconds,
        EndSeconds = endSeconds,
        DisplayName = displayName
    };

    public static bool TryParse(string? json, out StageMechanicsProfile profile, out string error)
    {
        try
        {
            profile = JsonSerializer.Deserialize<StageMechanicsProfile>(
                string.IsNullOrWhiteSpace(json) ? DefaultJson : json,
                JsonOptions) ?? new StageMechanicsProfile();
            error = string.Empty;
            return true;
        }
        catch (JsonException ex)
        {
            profile = new StageMechanicsProfile();
            error = ex.Message;
            return false;
        }
    }

    private static string ToJson(StageMechanicsProfile profile) =>
        JsonSerializer.Serialize(profile, JsonOptions);

    private static JsonElement ToElement<T>(T value) =>
        JsonSerializer.SerializeToElement(value, JsonOptions);
}

public sealed record StageSpecialMechanicOption(string Id, string Label)
{
    public override string ToString() => Label;
}

public sealed class StageMechanicsProfile
{
    [JsonPropertyName("schema_version")]
    public int SchemaVersion { get; init; } = 1;

    [JsonPropertyName("rules")]
    public List<StageMechanicRule> Rules { get; init; } = [];
}

public sealed class StageMechanicRule
{
    [JsonPropertyName("type")]
    public string Type { get; init; } = string.Empty;

    [JsonPropertyName("mechanism_id")]
    public string MechanismId { get; init; } = string.Empty;

    [JsonPropertyName("display_name")]
    public string DisplayName { get; init; } = string.Empty;

    [JsonPropertyName("timing")]
    public StageMechanicTiming Timing { get; init; } = new();

    [JsonPropertyName("parameters")]
    public Dictionary<string, JsonElement> Parameters { get; init; } = [];

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; init; }
}

public sealed class StageMechanicTiming
{
    [JsonPropertyName("mode")]
    public string Mode { get; init; } = StageMechanicTimingModes.ManualPoint;

    [JsonPropertyName("time_seconds")]
    public double? TimeSeconds { get; init; }

    [JsonPropertyName("start_seconds")]
    public double? StartSeconds { get; init; }

    [JsonPropertyName("end_seconds")]
    public double? EndSeconds { get; init; }

    [JsonPropertyName("duration_seconds")]
    public double? DurationSeconds { get; init; }

    [JsonPropertyName("occurrences")]
    public List<StageMechanicOccurrence> Occurrences { get; init; } = [];
}

public sealed class StageMechanicOccurrence
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("start_seconds")]
    public double StartSeconds { get; init; }

    [JsonPropertyName("end_seconds")]
    public double? EndSeconds { get; init; }

    [JsonPropertyName("duration_seconds")]
    public double? DurationSeconds { get; init; }

    [JsonPropertyName("display_name")]
    public string DisplayName { get; init; } = string.Empty;
}

public sealed record StageMechanicChangePoint(
    string MechanismId,
    TimeTick StartTime,
    TimeTick? EndTime = null,
    bool LinkStartAndEnd = false,
    string Id = "",
    string Note = "",
    string SourceSkillId = "",
    bool IsTimeOverridden = false)
{
    [JsonPropertyName("target")]
    public UnitRef? Target { get; init; }
}
