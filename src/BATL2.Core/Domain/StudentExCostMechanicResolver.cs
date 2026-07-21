using System.Text.Json;

namespace BATL2.Core.Domain;

public static class StudentExCostMechanicResolver
{
    private const double Epsilon = 0.000001;

    public sealed record CostResolution(
        int TemplateCost,
        int CostAfterExCostChange,
        int CostAfterCopiedCard,
        int ExtraCost,
        int FinalCost,
        bool IsManualOverride,
        int? ManualCost,
        bool CopiedCardDiscountApplied,
        ExCostChangeApplication? ExCostChange,
        int MaxExtraCost,
        double CostOverloadLimit)
    {
        public bool HasMechanicDetails =>
            IsManualOverride ||
            ExCostChange is not null ||
            CopiedCardDiscountApplied ||
            ExtraCost > 0 ||
            MaxExtraCost > 0;
    }

    public static int ResolveActualCost(
        MissionPlan plan,
        StudentSnapshot student,
        SkillCast cast,
        double currentGlobalCost,
        int tick,
        ExCostChangeRuntime? exCostChanges = null,
        bool copiedCardDiscountAllowed = true)
    {
        return ResolveCost(plan, student, cast, currentGlobalCost, tick, exCostChanges, copiedCardDiscountAllowed).FinalCost;
    }

    public static CostResolution ResolveCost(
        MissionPlan plan,
        StudentSnapshot student,
        SkillCast cast,
        double currentGlobalCost,
        int tick,
        ExCostChangeRuntime? exCostChanges = null,
        bool copiedCardDiscountAllowed = true)
    {
        if (cast.Kind != SkillKind.Ex)
        {
            return new CostResolution(0, 0, 0, 0, 0, false, null, false, null, 0, 0);
        }

        var templateCost = cast.ResolveTemplateCost(student);

        if (cast.IsCostManualOverride && cast.CostOverride is { } manualCost)
        {
            var finalManualCost = Math.Max(0, manualCost);
            return new CostResolution(
                templateCost,
                templateCost,
                templateCost,
                0,
                finalManualCost,
                true,
                finalManualCost,
                false,
                null,
                0,
                GetCostOverloadLimit(plan, student, tick));
        }

        var exCostChange = exCostChanges?.ApplyCostChangeDetailed(student.Id, templateCost);
        var costAfterChange = exCostChange?.ChangedCost ?? templateCost;
        var copiedDiscountApplied = cast.IsCopiedCard == true && copiedCardDiscountAllowed;
        var costAfterCopiedCard = costAfterChange;
        if (copiedDiscountApplied)
        {
            costAfterCopiedCard = Math.Max(0, costAfterCopiedCard - 1);
        }

        if (cast.Kind != SkillKind.Ex ||
            !TryGetVariableExtraCostLimit(student, cast, out var maxExtraCost))
        {
            return new CostResolution(
                templateCost,
                costAfterChange,
                costAfterCopiedCard,
                0,
                costAfterCopiedCard,
                false,
                null,
                copiedDiscountApplied,
                exCostChange,
                0,
                GetCostOverloadLimit(plan, student, tick));
        }

        var overload = GetCostOverloadLimit(plan, student, tick);
        var spendableIntegerCost = (int)Math.Floor(currentGlobalCost + overload + Epsilon);
        var extraCost = Math.Clamp(spendableIntegerCost - costAfterCopiedCard, 0, maxExtraCost);
        return new CostResolution(
            templateCost,
            costAfterChange,
            costAfterCopiedCard,
            extraCost,
            costAfterCopiedCard + extraCost,
            false,
            null,
            copiedDiscountApplied,
            exCostChange,
            maxExtraCost,
            overload);
    }

    public static double GetCostOverloadLimit(MissionPlan plan, StudentSnapshot student, int tick)
    {
        if (student.Position != StudentPositionKind.Striker)
        {
            return 0;
        }

        var maxLimit = 0d;
        foreach (var source in plan.Students)
        {
            if (!HasCharacterExCostMechanic(source, StudentSpecialMechanics.NagisaSwimsuit))
            {
                continue;
            }

            foreach (var cast in plan.SkillCasts.Where(cast => cast.StudentId == source.Id && cast.Kind == SkillKind.Ex))
            {
                foreach (var (effect, index) in StudentSkillEffectResolver.Resolve(source, cast)
                             .Select((effect, index) => (effect, index)))
                {
                    if (effect.EffectKind != SkillEffectKind.Buff)
                    {
                        continue;
                    }

                    var start = cast.CastTime.Value + effect.PreCast.Value;
                    var end = start + effect.Duration.Value;
                    var target = cast.EffectTargets is { Count: > 0 } targets && index < targets.Count
                        ? targets[index]
                        : cast.Target;
                    if (start <= tick && tick < end && DoesTargetStudent(target, cast.StudentId, student))
                    {
                        maxLimit = Math.Max(maxLimit, 5);
                    }
                }
            }
        }

        return maxLimit;
    }

    public static bool TryGetVariableExtraCostLimit(
        StudentSnapshot student,
        SkillCast cast,
        out int maxExtraCost)
    {
        maxExtraCost = 0;
        if (!StudentMechanicsCodec.TryParse(student.MechanicsJson, out var profile, out _))
        {
            return false;
        }

        var castExIndex = ResolveExIndex(student, cast);
        foreach (var rule in profile.Rules.Where(rule =>
                     string.Equals(rule.Type?.Trim(), StudentMechanicRuleTypes.ExCost, StringComparison.OrdinalIgnoreCase)))
        {
            if (!TryInt(rule.Parameters, "ex_index", out var exIndex) ||
                !TryInt(rule.Parameters, "max_extra_cost", out var configuredLimit) ||
                exIndex != castExIndex)
            {
                continue;
            }

            maxExtraCost = Math.Clamp(configuredLimit, 0, 10);
            return maxExtraCost > 0;
        }

        return false;
    }

    private static int ResolveExIndex(StudentSnapshot student, SkillCast cast)
    {
        var options = StudentSkillEffectResolver.GetExOptions(student);
        if (options.Count <= 1 || string.IsNullOrWhiteSpace(cast.ExOptionId))
        {
            return 1;
        }

        var index = options.ToList().FindIndex(option =>
            string.Equals(option.OptionId, cast.ExOptionId, StringComparison.Ordinal));
        return index < 0 ? 1 : index + 1;
    }

    private static bool HasCharacterExCostMechanic(StudentSnapshot student, string character)
    {
        var routed = StudentMechanicRuleRouter.Route(student.MechanicsJson);
        return string.IsNullOrWhiteSpace(routed.Error) &&
               routed.ExCostCharacters.Any(item =>
                   string.Equals(item, character, StringComparison.OrdinalIgnoreCase) ||
                   character == StudentSpecialMechanics.NagisaSwimsuit &&
                   item.Equals("water_nagisa", StringComparison.OrdinalIgnoreCase));
    }

    private static bool DoesTargetStudent(UnitRef target, string sourceStudentId, StudentSnapshot student) =>
        target.Kind switch
        {
            UnitKind.Student => target.Id == student.Id || target.Id == student.DisplayName,
            UnitKind.AllAllies => true,
            UnitKind.AllAlliesExceptSelf => sourceStudentId != student.Id,
            UnitKind.AllFrontAllies => student.Position == StudentPositionKind.Striker,
            UnitKind.AllBackAllies => student.Position == StudentPositionKind.Special,
            UnitKind.AllFrontAlliesExceptSelf => sourceStudentId != student.Id && student.Position == StudentPositionKind.Striker,
            _ => false
        };

    private static bool TryString(
        IReadOnlyDictionary<string, JsonElement> parameters,
        string key,
        out string value)
    {
        if (parameters.TryGetValue(key, out var element) && element.ValueKind == JsonValueKind.String)
        {
            value = element.GetString()?.Trim() ?? string.Empty;
            return value.Length > 0;
        }

        value = string.Empty;
        return false;
    }

    private static bool TryInt(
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
