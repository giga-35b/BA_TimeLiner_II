using System.Text.Json;
using System.Text.Encodings.Web;

namespace BATL2.Core.Domain;

public static class StudentSpecialMechanics
{
    public const string NoneCategory = "无";
    public const string RecoveryBuffCategory = "回费buff";
    public const string CostBuffCategory = "减费buff";
    public const string CardOrderCategory = "牌序调整&多EX切换";
    public const string OtherCategory = "其他";

    public const string None = "none";
    public const string HoshinoSwimsuit = "hoshino_swimsuit";
    public const string BacklineRecoveryHalo = "backline_recovery_halo";
    public const string Himari = "himari";
    public const string HimariArmed = "himari_armed";
    public const string Kisaki = "kisaki";
    public const string KisakiSwimsuit = "kisaki_swimsuit";
    public const string ShirokoSwimsuit = "shiroko_swimsuit";
    public const string MariDress = "mari_dress";
    public const string HarukaNewYear = "haruka_new_year";
    public const string Nia = "nia";
    public const string Cherino = "cherino";
    public const string Shun = "shun";
    public const string Geng = "geng";
    public const string Kurumi = "kurumi";
    public const string NagisaSwimsuit = "nagisa_swimsuit";
    public const string VariableExtraExCost = "variable_extra_ex_cost";
    public const string FuukaNewYearExCost = "fuuka_new_year_ex_cost";
    public const string UiExCost = "ui_ex_cost";
    public const string SeiaExCost = "seia_ex_cost";
    public const string YuzuArmedExCost = "yuzu_armed_ex_cost";
    public const string MariIdolExCost = "mari_idol_ex_cost";
    public const string KokonaExCost = "kokona_ex_cost";
    public const string KikyouExCost = "kikyou_ex_cost";
    public const string AliceArmedCardOrder = "alice_armed_card_order";
    public const string NeroUniformCardOrder = "nero_uniform_card_order";
    public const string HinaDressCardOrder = "hina_dress_card_order";
    public const string HanakoSwimsuitCardOrder = "hanako_swimsuit_card_order";
    public const string RioCardOrder = "rio_card_order";

    public static IReadOnlyList<string> Categories { get; } =
    [
        NoneCategory,
        RecoveryBuffCategory,
        CostBuffCategory,
        CardOrderCategory,
        OtherCategory
    ];

    public static IReadOnlyList<StudentSpecialMechanicOption> Options { get; } =
    [
        new(HoshinoSwimsuit, "星野（泳装）", RecoveryBuffCategory),
        new(BacklineRecoveryHalo, "后排回费光环", RecoveryBuffCategory),
        new(ShirokoSwimsuit, "白子（泳装）", RecoveryBuffCategory),
        new(MariDress, "满（礼服）", RecoveryBuffCategory),
        new(KisakiSwimsuit, "妃咲（泳装）", RecoveryBuffCategory),
        new(Cherino, "切里诺", RecoveryBuffCategory),
        new(Shun, "瞬", RecoveryBuffCategory),
        new(Geng, "庚", RecoveryBuffCategory),
        new(Kurumi, "胡桃", RecoveryBuffCategory),

        new(FuukaNewYearExCost, "枫香（新春）", CostBuffCategory),
        new(UiExCost, "忧", CostBuffCategory),
        new(SeiaExCost, "圣娅", CostBuffCategory),
        new(YuzuArmedExCost, "柚子（武装）", CostBuffCategory),
        new(ShirokoSwimsuit, "白子（泳装）", CostBuffCategory),
        new(MariDress, "满（礼服）", CostBuffCategory),
        new(KisakiSwimsuit, "妃咲（泳装）", CostBuffCategory),
        new(MariIdolExCost, "玛丽（偶像）", CostBuffCategory),
        new(KokonaExCost, "心奈", CostBuffCategory),
        new(KikyouExCost, "桔梗", CostBuffCategory),

        new(AliceArmedCardOrder, "爱丽丝（武装）", CardOrderCategory),
        new(NeroUniformCardOrder, "尼禄（制服）", CardOrderCategory),
        new(HinaDressCardOrder, "日奈（礼服）", CardOrderCategory),
        new(HanakoSwimsuitCardOrder, "花子（泳装）", CardOrderCategory),
        new(KisakiSwimsuit, "妃咲（泳装）", CardOrderCategory),
        new(RioCardOrder, "莉音", CardOrderCategory),

        new(None, "无", NoneCategory),
        new(NagisaSwimsuit, "渚（泳装）", OtherCategory),
        new(VariableExtraExCost, "EX额外费用", OtherCategory)
    ];

    public static string Normalize(string? id) =>
        string.IsNullOrWhiteSpace(id) ? None : id.Trim();

    public static StudentSpecialMechanicOption Find(string? id) =>
        Options.FirstOrDefault(option => option.Id == Normalize(id)) ??
        new StudentSpecialMechanicOption(Normalize(id), $"未知模板（{Normalize(id)}）");

    public static string CreateTemplate(string? mechanicId)
    {
        var id = Normalize(mechanicId);
        if (id == None)
        {
            return StudentMechanicsCodec.DefaultJson;
        }

        var rules = id switch
        {
            HoshinoSwimsuit => new[] { RecoveryRule("ex_buff", "self", "flat", 684) },
            ShirokoSwimsuit or MariDress =>
            [
                RecoveryRule("always", "all_students", "ratio", .202, "max", "global_recovery_halo"),
                BattleStartMinusOneExceptSelfRule()
            ],
            KisakiSwimsuit =>
            [
                RecoveryRule("ex_buff", "self", "flat", 1625, exOptionId: "ex1"),
                RecoveryRule("ex_buff", "self", "flat", 2500, exOptionId: "ex2"),
                NearestFrontlineMinusOneRule("kisaki_swimsuit_ex1_minus_one_nearest_frontline", "ex1", 3),
                CharacterRule(StudentMechanicRuleTypes.ExCardOrder, "kisaki_swimsuit")
            ],
            BacklineRecoveryHalo or Himari or HimariArmed or Kisaki or HarukaNewYear or Nia =>
                new[] { RecoveryRule("always", "all_students", "ratio", .202, "max", "global_recovery_halo") },
            Cherino => new[] { RecoveryRule("always", "self", "flat", 511) },
            Shun => new[] { DirectCostRule(3.8) },
            Geng => new[] { RecoveryRule("always", "self", "flat", 342) },
            Kurumi =>
            [
                RecoveryRule("always", "self", "flat", 183),
                RecoveryRule("ex_buff", "self", "flat", 854)
            ],
            NagisaSwimsuit => new[] { CharacterRule(StudentMechanicRuleTypes.ExCost, NagisaSwimsuit) },
            VariableExtraExCost => new[] { VariableExtraCostRule(1, 3) },
            FuukaNewYearExCost => new[] { SingleTargetHalfCostRule(1) },
            UiExCost => new[] { SingleTargetHalfCostRule(2) },
            SeiaExCost => new[] { SingleTargetHalfCostRule(2) },
            YuzuArmedExCost => new[] { SingleTargetHalfCostRule(3) },
            MariIdolExCost => new[] { CounterMinusOneExceptSelfRule("mari_idol_counter_minus_one", 3, ["ex"]) },
            KokonaExCost => new[] { CounterMinusOneExceptSelfRule("kokona_counter_minus_one", 5, ["ex", "ns"]) },
            KikyouExCost => new[] { CounterMinusOneExceptSelfRule("kikyou_counter_minus_one", 3, ["ns"], "counter_release_on_next_ex") },
            AliceArmedCardOrder => new[] { CharacterRule(StudentMechanicRuleTypes.ExCardOrder, "alice_armed") },
            NeroUniformCardOrder => new[] { CharacterRule(StudentMechanicRuleTypes.ExCardOrder, "nero_uniform") },
            HinaDressCardOrder => new[] { CharacterRule(StudentMechanicRuleTypes.ExCardOrder, "hina_dress") },
            HanakoSwimsuitCardOrder => new[] { CharacterRule(StudentMechanicRuleTypes.ExCardOrder, "hanako_swimsuit") },
            RioCardOrder => new[] { CharacterRule(StudentMechanicRuleTypes.ExCardOrder, "rio") },
            _ => []
        };

        return JsonSerializer.Serialize(
            new { schema_version = 1, rules },
            new JsonSerializerOptions
            {
                WriteIndented = true,
                Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            });
    }

    private static object RecoveryRule(
        string activation,
        string target,
        string operation,
        double value,
        string stacking = "sum",
        string stackGroup = "",
        string exOptionId = "")
    {
        if (string.IsNullOrWhiteSpace(exOptionId))
        {
            return new
            {
                type = StudentMechanicRuleTypes.GlobalCost,
                parameters = new
                {
                    effect = "recovery_rate",
                    activation,
                    target,
                    operation,
                    value,
                    stacking,
                    stack_group = stackGroup
                }
            };
        }

        return new
        {
            type = StudentMechanicRuleTypes.GlobalCost,
            parameters = new
            {
                effect = "recovery_rate",
                activation,
                target,
                operation,
                value,
                stacking,
                stack_group = stackGroup,
                ex_option_id = exOptionId
            }
        };
    }

    private static object DirectCostRule(double value) =>
        new
        {
            type = StudentMechanicRuleTypes.GlobalCost,
            parameters = new
            {
                effect = "direct_cost",
                activation = "battle_start",
                target = "self",
                operation = "flat",
                value,
                stacking = "sum",
                stack_group = ""
            }
        };

    private static object CharacterRule(string type, string character) =>
        new
        {
            type,
            parameters = new { character }
        };

    private static object VariableExtraCostRule(int exIndex, int maxExtraCost) =>
        new
        {
            type = StudentMechanicRuleTypes.ExCost,
            parameters = new
            {
                ex_index = exIndex,
                max_extra_cost = maxExtraCost
            }
        };

    private static object SingleTargetHalfCostRule(int uses) =>
        new
        {
            type = StudentMechanicRuleTypes.ExCost,
            rule_id = $"single_target_half_cost_{uses}",
            parameters = new
            {
                buff_category = ExCostChangeRuntime.BuffCategoryName,
                trigger = new
                {
                    type = "ex_effect_applied"
                },
                target_selector = new
                {
                    type = "single_ex_target"
                },
                effect = new
                {
                    type = "half_cost_next_n_ex",
                    uses
                }
            }
        };

    private static object BattleStartMinusOneExceptSelfRule() =>
        new
        {
            type = StudentMechanicRuleTypes.ExCost,
            rule_id = "battle_start_minus_one_except_self",
            parameters = new
            {
                buff_category = ExCostChangeRuntime.BuffCategoryName,
                trigger = new
                {
                    type = "battle_start"
                },
                target_selector = new
                {
                    type = "all_allies_except_self"
                },
                effect = new
                {
                    type = "minus_one_next_ex",
                    uses = 1
                }
            }
        };

    private static object NearestFrontlineMinusOneRule(string ruleId, string exOptionId, int maxTargets) =>
        new
        {
            type = StudentMechanicRuleTypes.ExCost,
            rule_id = ruleId,
            parameters = new
            {
                buff_category = ExCostChangeRuntime.BuffCategoryName,
                trigger = new
                {
                    type = "ex_effect_applied"
                },
                ex_option_id = exOptionId,
                target_selector = new
                {
                    type = "nearest_frontline_allies_except_self",
                    max_targets = maxTargets
                },
                effect = new
                {
                    type = "minus_one_next_ex",
                    uses = 1
                }
            }
        };

    private static object CounterMinusOneExceptSelfRule(
        string ruleId,
        int threshold,
        string[] sources,
        string triggerType = "counter",
        int exDelayTicks = 0,
        int nsDelayTicks = 0) =>
        new
        {
            type = StudentMechanicRuleTypes.ExCost,
            rule_id = ruleId,
            parameters = new
            {
                buff_category = ExCostChangeRuntime.BuffCategoryName,
                allow_manual_trigger = true,
                mechanism_name = triggerType == "counter_release_on_next_ex"
                    ? $"计数满{threshold}后下次EX减费"
                    : $"计数满{threshold}次减费",
                trigger = new
                {
                    type = triggerType,
                    threshold,
                    sources,
                    ex_delay_ticks = exDelayTicks,
                    ns_delay_ticks = nsDelayTicks
                },
                target_selector = new
                {
                    type = "all_allies_except_self"
                },
                effect = new
                {
                    type = "minus_one_next_ex",
                    uses = 1
                }
            }
        };
}

public sealed record StudentSpecialMechanicOption(string Id, string DisplayName, string Category = StudentSpecialMechanics.OtherCategory);
