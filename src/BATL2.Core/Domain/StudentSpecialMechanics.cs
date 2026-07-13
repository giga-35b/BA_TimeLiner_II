using System.Text.Json;
using System.Text.Encodings.Web;

namespace BATL2.Core.Domain;

public static class StudentSpecialMechanics
{
    public const string None = "none";
    public const string HoshinoSwimsuit = "hoshino_swimsuit";
    public const string BacklineRecoveryHalo = "backline_recovery_halo";
    public const string Himari = "himari";
    public const string HimariArmed = "himari_armed";
    public const string Kisaki = "kisaki";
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
    public const string AliceArmedCardOrder = "alice_armed_card_order";
    public const string NeroUniformCardOrder = "nero_uniform_card_order";
    public const string HinaDressCardOrder = "hina_dress_card_order";
    public const string HanakoSwimsuitCardOrder = "hanako_swimsuit_card_order";
    public const string RioCardOrder = "rio_card_order";

    public static IReadOnlyList<StudentSpecialMechanicOption> Options { get; } =
    [
        new(VariableExtraExCost, "EX\u989D\u5916\u8D39\u7528"),
        new(AliceArmedCardOrder, "爱丽丝（武装）牌序"),
        new(NeroUniformCardOrder, "尼禄（制服）牌序"),
        new(HinaDressCardOrder, "日奈（礼服）牌序"),
        new(HanakoSwimsuitCardOrder, "花子（泳装）牌序"),
        new(RioCardOrder, "莉音复制牌"),
        new(None, "无"),
        new(HoshinoSwimsuit, "星野（泳装）"),
        new(BacklineRecoveryHalo, "后排回费光环"),
        new(Cherino, "切里诺"),
        new(Shun, "瞬"),
        new(Geng, "庚"),
        new(Kurumi, "胡桃"),
        new(NagisaSwimsuit, "水渚")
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
            BacklineRecoveryHalo or Himari or HimariArmed or Kisaki or ShirokoSwimsuit or MariDress or HarukaNewYear or Nia =>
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
        string stackGroup = "") =>
        new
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
}

public sealed record StudentSpecialMechanicOption(string Id, string DisplayName);
