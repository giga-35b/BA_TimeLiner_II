using System.Text.Json;

namespace BATL2.Core.Domain;

public enum ExCostChangeEffectKind
{
    MinusOneNextEx,
    HalfCostNextEx
}

public sealed record ExCostChangeBuff(
    string TargetStudentId,
    ExCostChangeEffectKind EffectKind,
    int RemainingUses,
    string SourceStudentId,
    string SourceRuleId);

public sealed record ExCostChangeApplication(
    int OriginalCost,
    int ChangedCost,
    ExCostChangeEffectKind EffectKind,
    int RemainingUses,
    string SourceStudentId,
    string SourceRuleId);

public sealed record ExCostManualTriggerDefinition(
    string StudentId,
    string StudentName,
    string RuleId,
    string DisplayName);

public sealed record ExCostTriggerMarker(
    string StudentId,
    string StudentName,
    string RuleId,
    string DisplayName,
    int Tick,
    bool IsManual,
    bool IsOverridden);

public sealed class ExCostChangeRuntime
{
    public const string BuffCategoryName = "EX技能cost变更";

    private readonly Dictionary<int, List<ExCostChangeBuff>> _eventsByTick;
    private readonly Dictionary<string, ExCostChangeBuff> _activeByTarget = new(StringComparer.Ordinal);

    private ExCostChangeRuntime(Dictionary<int, List<ExCostChangeBuff>> eventsByTick)
    {
        _eventsByTick = eventsByTick;
    }

    public static ExCostChangeRuntime Create(MissionPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);

        var eventsByTick = new Dictionary<int, List<ExCostChangeBuff>>();
        foreach (var (source, rule, spec) in EnumerateRuleSpecs(plan))
        {
            var ruleId = string.IsNullOrWhiteSpace(rule.RuleId) ? spec.RuleId : rule.RuleId;
            var manualTriggers = spec.AllowManualTrigger
                ? plan.StudentMechanicTriggers
                    .Where(trigger =>
                        string.Equals(trigger.StudentId, source.Id, StringComparison.Ordinal) &&
                        string.Equals(trigger.RuleId, ruleId, StringComparison.Ordinal))
                    .OrderBy(trigger => trigger.Time.Value)
                    .ToArray()
                : [];
            var triggerEvents = manualTriggers.Length > 0
                ? manualTriggers.Select(trigger => (trigger.Time.Value, ResolveTargets(plan, source, spec, null)))
                : ResolveTriggerEvents(plan, source, spec);

            foreach (var (tick, targets) in triggerEvents)
            {
                if (tick < 0 || tick > plan.Duration.Value)
                {
                    continue;
                }

                foreach (var target in targets)
                {
                    if (string.IsNullOrWhiteSpace(target) || target == source.Id && spec.TargetSelector == TargetSelectorKind.AlliesExceptSelf)
                    {
                        continue;
                    }

                    var buff = new ExCostChangeBuff(
                        target,
                        spec.EffectKind,
                        spec.Uses,
                        source.Id,
                        ruleId);
                    if (!eventsByTick.TryGetValue(tick, out var list))
                    {
                        list = [];
                        eventsByTick[tick] = list;
                    }
                    list.Add(buff);
                }
            }
        }

        return new ExCostChangeRuntime(eventsByTick);
    }

    public static IReadOnlyList<ExCostManualTriggerDefinition> GetManualTriggerDefinitions(MissionPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        return EnumerateRuleSpecs(plan)
            .Where(item => item.Spec.AllowManualTrigger)
            .Select(item =>
            {
                var ruleId = string.IsNullOrWhiteSpace(item.Rule.RuleId) ? item.Spec.RuleId : item.Rule.RuleId;
                return new ExCostManualTriggerDefinition(
                    item.Source.Id,
                    item.Source.DisplayName,
                    ruleId,
                    item.Spec.DisplayName);
            })
            .ToArray();
    }

    public static IReadOnlyList<ExCostTriggerMarker> GetTriggerMarkers(MissionPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var markers = new List<ExCostTriggerMarker>();
        foreach (var (source, rule, spec) in EnumerateRuleSpecs(plan).Where(item => item.Spec.AllowManualTrigger))
        {
            var ruleId = string.IsNullOrWhiteSpace(rule.RuleId) ? spec.RuleId : rule.RuleId;
            var manualTriggers = plan.StudentMechanicTriggers
                .Where(trigger =>
                    string.Equals(trigger.StudentId, source.Id, StringComparison.Ordinal) &&
                    string.Equals(trigger.RuleId, ruleId, StringComparison.Ordinal))
                .OrderBy(trigger => trigger.Time.Value)
                .ToArray();
            var hasManualOverride = manualTriggers.Length > 0;

            foreach (var (tick, _) in ResolveTriggerEvents(plan, source, spec))
            {
                if (tick < 0 || tick > plan.Duration.Value)
                {
                    continue;
                }

                markers.Add(new ExCostTriggerMarker(
                    source.Id,
                    source.DisplayName,
                    ruleId,
                    spec.DisplayName,
                    tick,
                    false,
                    hasManualOverride));
            }

            foreach (var trigger in manualTriggers)
            {
                if (trigger.Time.Value < 0 || trigger.Time.Value > plan.Duration.Value)
                {
                    continue;
                }

                markers.Add(new ExCostTriggerMarker(
                    source.Id,
                    source.DisplayName,
                    ruleId,
                    spec.DisplayName,
                    trigger.Time.Value,
                    true,
                    false));
            }
        }

        return markers
            .OrderBy(marker => marker.Tick)
            .ThenBy(marker => marker.StudentName, StringComparer.CurrentCulture)
            .ToArray();
    }

    public void ApplyEventsAt(int tick)
    {
        if (!_eventsByTick.TryGetValue(tick, out var events))
        {
            return;
        }

        foreach (var item in events)
        {
            if (item.RemainingUses > 0)
            {
                // EX技能cost变更不可共存；后挂上的同类 buff 覆盖先挂上的。
                _activeByTarget[item.TargetStudentId] = item;
            }
        }
    }

    public int ApplyCostChange(string targetStudentId, int baseCost)
    {
        return ApplyCostChangeDetailed(targetStudentId, baseCost)?.ChangedCost ?? Math.Max(0, baseCost);
    }

    public ExCostChangeApplication? ApplyCostChangeDetailed(string targetStudentId, int baseCost)
    {
        var cost = Math.Max(0, baseCost);
        if (!_activeByTarget.TryGetValue(targetStudentId, out var buff) || buff.RemainingUses <= 0)
        {
            return null;
        }

        var changed = buff.EffectKind switch
        {
            ExCostChangeEffectKind.MinusOneNextEx => Math.Max(0, cost - 1),
            ExCostChangeEffectKind.HalfCostNextEx => Math.Max(0, (cost + 1) / 2),
            _ => cost
        };
        return new ExCostChangeApplication(
            cost,
            changed,
            buff.EffectKind,
            buff.RemainingUses,
            buff.SourceStudentId,
            buff.SourceRuleId);
    }

    public void ConsumeForEx(string targetStudentId)
    {
        if (!_activeByTarget.TryGetValue(targetStudentId, out var buff))
        {
            return;
        }

        var remaining = buff.RemainingUses - 1;
        if (remaining <= 0)
        {
            _activeByTarget.Remove(targetStudentId);
        }
        else
        {
            _activeByTarget[targetStudentId] = buff with { RemainingUses = remaining };
        }
    }

    private static IEnumerable<(int Tick, IReadOnlyList<string> Targets)> ResolveTriggerEvents(
        MissionPlan plan,
        StudentSnapshot source,
        ExCostChangeRuleSpec spec)
    {
        if (spec.Trigger == TriggerKind.BattleStartOnce)
        {
            yield return (0, ResolveTargets(plan, source, spec, null));
            yield break;
        }

        if (spec.Trigger == TriggerKind.Counter)
        {
            var counter = 0;
            foreach (var (tick, cast) in ResolveCounterTicks(plan, source, spec))
            {
                if (!string.IsNullOrWhiteSpace(spec.ExOptionId) &&
                    cast.Kind == SkillKind.Ex &&
                    !string.Equals(cast.ExOptionId, spec.ExOptionId, StringComparison.Ordinal))
                {
                    continue;
                }

                counter++;
                if (counter < spec.CounterThreshold)
                {
                    continue;
                }

                counter = 0;
                yield return (tick, ResolveTargets(plan, source, spec, cast));
            }

            yield break;
        }

        if (spec.Trigger == TriggerKind.CounterReleaseOnNextEx)
        {
            var counter = 0;
            var isPending = false;
            foreach (var (tick, cast) in ResolveCounterAndExTicks(plan, source, spec))
            {
                if (cast.Kind == SkillKind.Ex)
                {
                    if (isPending)
                    {
                        isPending = false;
                        counter = 0;
                        yield return (tick, ResolveTargets(plan, source, spec, cast));
                    }

                    continue;
                }

                counter++;
                if (counter >= spec.CounterThreshold)
                {
                    isPending = true;
                }
            }

            yield break;
        }

        if (spec.Trigger != TriggerKind.ExEffectApplied)
        {
            yield break;
        }

        foreach (var cast in plan.SkillCasts
                     .Where(cast => cast.StudentId == source.Id && cast.Kind == SkillKind.Ex)
                     .OrderBy(cast => cast.CastTime.Value))
        {
            if (!string.IsNullOrWhiteSpace(spec.ExOptionId) &&
                !string.Equals(cast.ExOptionId, spec.ExOptionId, StringComparison.Ordinal))
            {
                continue;
            }

            var effect = StudentSkillEffectResolver.Resolve(source, cast).FirstOrDefault();
            var tick = cast.CastTime.Value + (effect?.PreCast.Value ?? 0);
            yield return (tick, ResolveTargets(plan, source, spec, cast));
        }
    }

    private static IEnumerable<(int Tick, SkillCast Cast)> ResolveCounterTicks(
        MissionPlan plan,
        StudentSnapshot source,
        ExCostChangeRuleSpec spec)
    {
        return plan.SkillCasts
            .Where(cast => cast.StudentId == source.Id && MatchesCounterSource(cast.Kind, spec.CounterSources))
            .Select(cast =>
            {
                var effect = StudentSkillEffectResolver.Resolve(source, cast).FirstOrDefault();
                var delay = cast.Kind == SkillKind.Normal ? spec.NormalDelayTicks : spec.ExDelayTicks;
                return (Tick: cast.CastTime.Value + (effect?.PreCast.Value ?? 0) + delay, Cast: cast);
            })
            .OrderBy(item => item.Tick)
            .ThenBy(item => item.Cast.CastTime.Value);
    }

    private static IEnumerable<(int Tick, SkillCast Cast)> ResolveCounterAndExTicks(
        MissionPlan plan,
        StudentSnapshot source,
        ExCostChangeRuleSpec spec)
    {
        return plan.SkillCasts
            .Where(cast => cast.StudentId == source.Id &&
                           (cast.Kind == SkillKind.Ex || MatchesCounterSource(cast.Kind, spec.CounterSources)))
            .Select(cast =>
            {
                var effect = StudentSkillEffectResolver.Resolve(source, cast).FirstOrDefault();
                var delay = cast.Kind == SkillKind.Normal ? spec.NormalDelayTicks : spec.ExDelayTicks;
                return (Tick: cast.CastTime.Value + (effect?.PreCast.Value ?? 0) + delay, Cast: cast);
            })
            .OrderBy(item => item.Tick)
            .ThenBy(item => item.Cast.CastTime.Value);
    }

    private static bool MatchesCounterSource(SkillKind kind, CounterSourceKind sources) =>
        kind switch
        {
            SkillKind.Ex => sources.HasFlag(CounterSourceKind.Ex),
            SkillKind.Normal => sources.HasFlag(CounterSourceKind.Normal),
            _ => false
        };

    private static IReadOnlyList<string> ResolveTargets(
        MissionPlan plan,
        StudentSnapshot source,
        ExCostChangeRuleSpec spec,
        SkillCast? sourceCast)
    {
        var orderedStudents = plan.Students.ToList();
        return spec.TargetSelector switch
        {
            TargetSelectorKind.AlliesExceptSelf => orderedStudents
                .Where(student => student.Id != source.Id)
                .Select(student => student.Id)
                .ToArray(),
            TargetSelectorKind.SingleExTarget => ResolveSingleTarget(plan, sourceCast?.Target),
            TargetSelectorKind.NearestFrontlineAlliesExceptSelf => ResolveNearestFrontlineTargets(plan, source, spec.MaxTargets),
            _ => []
        };
    }

    private static IReadOnlyList<string> ResolveSingleTarget(MissionPlan plan, UnitRef? target)
    {
        if (target?.Kind == UnitKind.Student &&
            plan.Students.Any(student => student.Id == target.Id))
        {
            return [target.Id];
        }

        return PickMainCThenTeamOrder(plan.Students, 1);
    }

    private static IReadOnlyList<string> ResolveNearestFrontlineTargets(
        MissionPlan plan,
        StudentSnapshot source,
        int maxTargets)
    {
        var limit = Math.Max(1, maxTargets);
        var frontStudents = plan.Students
            .Where(student => student.Position == StudentPositionKind.Striker && student.Id != source.Id)
            .ToList();
        if (frontStudents.Count <= limit)
        {
            return frontStudents.Select(student => student.Id).ToArray();
        }

        if (source.Position != StudentPositionKind.Striker)
        {
            return PickMainCThenTeamOrder(frontStudents, limit);
        }

        var sourcePoint = GetFrontlinePoint(plan, source);
        return frontStudents
            .Select((student, order) => new
            {
                Student = student,
                TeamOrder = plan.Students.FindIndex(item => item.Id == student.Id),
                Distance = Distance(sourcePoint, GetFrontlinePoint(plan, student)),
                IsMainC = student.Role == StudentRoleKind.MainC
            })
            .OrderBy(item => item.Distance)
            .ThenByDescending(item => item.IsMainC)
            .ThenBy(item => item.TeamOrder < 0 ? int.MaxValue : item.TeamOrder)
            .Take(limit)
            .Select(item => item.Student.Id)
            .ToArray();
    }

    private static IReadOnlyList<string> PickMainCThenTeamOrder(IEnumerable<StudentSnapshot> students, int limit) =>
        students
            .Select((student, order) => new { Student = student, Order = order, IsMainC = student.Role == StudentRoleKind.MainC })
            .OrderByDescending(item => item.IsMainC)
            .ThenBy(item => item.Order)
            .Take(Math.Max(1, limit))
            .Select(item => item.Student.Id)
            .ToArray();

    private static (int X, int Y) GetFrontlinePoint(MissionPlan plan, StudentSnapshot student)
    {
        var column = plan.Students
            .Where(item => item.Position == StudentPositionKind.Striker)
            .Select((item, index) => new { item.Id, index })
            .FirstOrDefault(item => item.Id == student.Id)
            ?.index ?? 0;
        var row = student.Role == StudentRoleKind.Tank ? 0 : 1;
        return (column, row);
    }

    private static double Distance((int X, int Y) left, (int X, int Y) right)
    {
        var dx = left.X - right.X;
        var dy = left.Y - right.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    private static bool TryParseRule(StudentMechanicRule rule, out ExCostChangeRuleSpec spec)
    {
        spec = new ExCostChangeRuleSpec(
            string.Empty,
            TriggerKind.Unknown,
            TargetSelectorKind.Unknown,
            ExCostChangeEffectKind.MinusOneNextEx,
            1,
            1,
            string.Empty,
            1,
            CounterSourceKind.None,
            0,
            0,
            false,
            string.Empty);
        var parameters = rule.Parameters;

        // Variable extra-cost rules and hard-coded character hooks are handled elsewhere.
        if (TryInt(parameters, "ex_index", out _) && TryInt(parameters, "max_extra_cost", out _) ||
            TryString(parameters, "character", out _))
        {
            return false;
        }

        var category = TryString(parameters, "buff_category", out var categoryValue) ? categoryValue :
            TryString(parameters, "category", out var fallbackCategory) ? fallbackCategory : string.Empty;
        var hasKnownCategory = string.Equals(category, BuffCategoryName, StringComparison.OrdinalIgnoreCase) ||
                               string.Equals(category, "ex_cost_change", StringComparison.OrdinalIgnoreCase);

        var trigger = ParseTrigger(parameters);
        var targetSelector = ParseTargetSelector(parameters, out var maxTargets);
        var effectKind = ParseEffect(parameters, out var uses);
        var counterThreshold = ParseCounterThreshold(parameters);
        var counterSources = ParseCounterSources(parameters);
        var exDelayTicks = ParseDelayTicks(parameters, "ex_delay_ticks");
        var normalDelayTicks = ParseDelayTicks(parameters, "ns_delay_ticks");
        var allowManualTrigger =
            TryBool(parameters, "allow_manual_trigger", out var allowManual) && allowManual ||
            TryBool(parameters, "manual_trigger", out allowManual) && allowManual;
        var displayName =
            TryString(parameters, "mechanism_name", out var mechanismName) ? mechanismName :
            TryString(parameters, "display_name", out var parameterDisplayName) ? parameterDisplayName :
            string.IsNullOrWhiteSpace(rule.RuleId) ? "EX费用变更" : rule.RuleId;

        if (!hasKnownCategory &&
            trigger == TriggerKind.Unknown &&
            targetSelector == TargetSelectorKind.Unknown &&
            effectKind is null)
        {
            return false;
        }

        if (trigger == TriggerKind.Unknown || targetSelector == TargetSelectorKind.Unknown || effectKind is null)
        {
            return false;
        }

        spec = new ExCostChangeRuleSpec(
            string.IsNullOrWhiteSpace(rule.RuleId) ? "ex_cost_change" : rule.RuleId,
            trigger,
            targetSelector,
            effectKind.Value,
            Math.Clamp(uses, 1, 10),
            Math.Clamp(maxTargets, 1, 10),
            TryString(parameters, "ex_option_id", out var exOptionId) ? exOptionId : string.Empty,
            Math.Clamp(counterThreshold, 1, 99),
            counterSources,
            Math.Max(0, exDelayTicks),
            Math.Max(0, normalDelayTicks),
            allowManualTrigger,
            displayName);
        return true;
    }

    private static IEnumerable<(StudentSnapshot Source, StudentMechanicRule Rule, ExCostChangeRuleSpec Spec)> EnumerateRuleSpecs(MissionPlan plan)
    {
        foreach (var source in plan.Students)
        {
            if (!StudentMechanicsCodec.TryParse(source.MechanicsJson, out var profile, out _))
            {
                continue;
            }

            foreach (var rule in profile.Rules.Where(rule =>
                         string.Equals(rule.Type?.Trim(), StudentMechanicRuleTypes.ExCost, StringComparison.OrdinalIgnoreCase)))
            {
                if (TryParseRule(rule, out var spec))
                {
                    yield return (source, rule, spec);
                }
            }
        }
    }

    private static TriggerKind ParseTrigger(IReadOnlyDictionary<string, JsonElement> parameters)
    {
        if (TryObject(parameters, "trigger", out var trigger))
        {
            if (TryString(trigger, "type", out var triggerType))
            {
                return ParseTriggerType(triggerType);
            }
        }

        if (TryString(parameters, "trigger", out var flatTrigger))
        {
            return ParseTriggerType(flatTrigger);
        }

        if (TryString(parameters, "trigger_type", out var flatTriggerType))
        {
            return ParseTriggerType(flatTriggerType);
        }

        return TriggerKind.Unknown;
    }

    private static TriggerKind ParseTriggerType(string triggerType) =>
        NormalizeToken(triggerType) switch
        {
            "battle_start_once" or "battle_start" or "start" => TriggerKind.BattleStartOnce,
            "ex_effect_applied" or "ex_effect" or "ex" or "ex_buff" => TriggerKind.ExEffectApplied,
            "counter" or "count" or "counter_threshold" => TriggerKind.Counter,
            "counter_release_on_next_ex" or "counter_then_next_ex" or "counter_pending_next_ex" =>
                TriggerKind.CounterReleaseOnNextEx,
            _ => TriggerKind.Unknown
        };

    private static int ParseCounterThreshold(IReadOnlyDictionary<string, JsonElement> parameters)
    {
        if (TryObject(parameters, "trigger", out var trigger) &&
            (TryInt(trigger, "threshold", out var thresholdFromObject) ||
             TryInt(trigger, "counter_threshold", out thresholdFromObject) ||
             TryInt(trigger, "count", out thresholdFromObject) ||
             TryInt(trigger, "n", out thresholdFromObject)))
        {
            return thresholdFromObject;
        }

        if (TryInt(parameters, "counter_threshold", out var flatThreshold) ||
            TryInt(parameters, "threshold", out flatThreshold) ||
            TryInt(parameters, "count", out flatThreshold))
        {
            return flatThreshold;
        }

        return 1;
    }

    private static CounterSourceKind ParseCounterSources(IReadOnlyDictionary<string, JsonElement> parameters)
    {
        if (TryObject(parameters, "trigger", out var trigger))
        {
            if (TryStringArray(trigger, "sources", out var sourcesFromObject) ||
                TryStringArray(trigger, "counter_sources", out sourcesFromObject))
            {
                return ParseCounterSources(sourcesFromObject);
            }

            if (TryString(trigger, "source", out var sourceFromObject) ||
                TryString(trigger, "counter_source", out sourceFromObject))
            {
                return ParseCounterSources([sourceFromObject]);
            }
        }

        if (TryStringArray(parameters, "counter_sources", out var flatSources) ||
            TryStringArray(parameters, "sources", out flatSources))
        {
            return ParseCounterSources(flatSources);
        }

        if (TryString(parameters, "counter_source", out var flatSource) ||
            TryString(parameters, "source", out flatSource))
        {
            return ParseCounterSources([flatSource]);
        }

        return CounterSourceKind.None;
    }

    private static CounterSourceKind ParseCounterSources(IEnumerable<string> sources)
    {
        var result = CounterSourceKind.None;
        foreach (var source in sources)
        {
            result |= NormalizeToken(source) switch
            {
                "ex" or "ex_skill" => CounterSourceKind.Ex,
                "ns" or "normal" or "normal_skill" => CounterSourceKind.Normal,
                _ => CounterSourceKind.None
            };
        }

        return result;
    }

    private static int ParseDelayTicks(IReadOnlyDictionary<string, JsonElement> parameters, string key)
    {
        if (TryObject(parameters, "trigger", out var trigger) && TryInt(trigger, key, out var fromObject))
        {
            return fromObject;
        }

        return TryInt(parameters, key, out var flat) ? flat : 0;
    }

    private static TargetSelectorKind ParseTargetSelector(
        IReadOnlyDictionary<string, JsonElement> parameters,
        out int maxTargets)
    {
        maxTargets = 1;
        if (TryObject(parameters, "target_selector", out var selector))
        {
            if (TryInt(selector, "max_targets", out var maxFromObject) ||
                TryInt(selector, "max", out maxFromObject) ||
                TryInt(selector, "n", out maxFromObject))
            {
                maxTargets = maxFromObject;
            }

            if (TryString(selector, "type", out var selectorType))
            {
                return ParseTargetSelectorType(selectorType);
            }
        }

        if (TryInt(parameters, "max_targets", out var flatMax) ||
            TryInt(parameters, "max", out flatMax) ||
            TryInt(parameters, "n", out flatMax))
        {
            maxTargets = flatMax;
        }

        if (TryString(parameters, "target_selector", out var flatSelector))
        {
            return ParseTargetSelectorType(flatSelector);
        }

        if (TryString(parameters, "target", out var target))
        {
            return ParseTargetSelectorType(target);
        }

        return TargetSelectorKind.Unknown;
    }

    private static TargetSelectorKind ParseTargetSelectorType(string selectorType) =>
        NormalizeToken(selectorType) switch
        {
            "all_allies_except_self" or "all_students_except_self" => TargetSelectorKind.AlliesExceptSelf,
            "single_ex_target" or "ex_target" or "target_student" => TargetSelectorKind.SingleExTarget,
            "nearest_frontline_allies_except_self" or "nearest_strikers_except_self" or "nearest_front_allies_except_self" =>
                TargetSelectorKind.NearestFrontlineAlliesExceptSelf,
            _ => TargetSelectorKind.Unknown
        };

    private static ExCostChangeEffectKind? ParseEffect(
        IReadOnlyDictionary<string, JsonElement> parameters,
        out int uses)
    {
        uses = 1;
        if (TryObject(parameters, "effect", out var effect))
        {
            if (TryInt(effect, "uses", out var objectUses) ||
                TryInt(effect, "times", out objectUses) ||
                TryInt(effect, "n", out objectUses))
            {
                uses = objectUses;
            }

            if (TryString(effect, "type", out var effectType))
            {
                return ParseEffectType(effectType);
            }
        }

        if (TryInt(parameters, "uses", out var flatUses) ||
            TryInt(parameters, "times", out flatUses))
        {
            uses = flatUses;
        }

        if (TryString(parameters, "effect_type", out var flatEffect))
        {
            return ParseEffectType(flatEffect);
        }

        if (TryString(parameters, "operation", out var operation))
        {
            return ParseEffectType(operation);
        }

        if (TryString(parameters, "effect", out var effectValue))
        {
            return ParseEffectType(effectValue);
        }

        return null;
    }

    private static ExCostChangeEffectKind? ParseEffectType(string effectType) =>
        NormalizeToken(effectType) switch
        {
            "minus_one_next_ex" or "next_ex_minus_one" or "cost_minus_one" or "minus_one" =>
                ExCostChangeEffectKind.MinusOneNextEx,
            "half_cost_next_ex" or "half_cost_next_n_ex" or "next_ex_half_cost" or "half_cost" =>
                ExCostChangeEffectKind.HalfCostNextEx,
            _ => null
        };

    private static bool TryObject(
        IReadOnlyDictionary<string, JsonElement> parameters,
        string key,
        out IReadOnlyDictionary<string, JsonElement> value)
    {
        if (parameters.TryGetValue(key, out var element) && element.ValueKind == JsonValueKind.Object)
        {
            value = element.EnumerateObject()
                .ToDictionary(property => property.Name, property => property.Value, StringComparer.OrdinalIgnoreCase);
            return true;
        }

        value = new Dictionary<string, JsonElement>();
        return false;
    }

    private static bool TryString(IReadOnlyDictionary<string, JsonElement> parameters, string key, out string value)
    {
        if (parameters.TryGetValue(key, out var element) && element.ValueKind == JsonValueKind.String)
        {
            value = element.GetString()?.Trim() ?? string.Empty;
            return value.Length > 0;
        }

        value = string.Empty;
        return false;
    }

    private static bool TryStringArray(
        IReadOnlyDictionary<string, JsonElement> parameters,
        string key,
        out IReadOnlyList<string> value)
    {
        if (parameters.TryGetValue(key, out var element))
        {
            if (element.ValueKind == JsonValueKind.Array)
            {
                value = element.EnumerateArray()
                    .Where(item => item.ValueKind == JsonValueKind.String)
                    .Select(item => item.GetString()?.Trim() ?? string.Empty)
                    .Where(item => item.Length > 0)
                    .ToArray();
                return value.Count > 0;
            }

            if (element.ValueKind == JsonValueKind.String)
            {
                var text = element.GetString()?.Trim() ?? string.Empty;
                if (text.Length > 0)
                {
                    value = text
                        .Split([',', ';', '/', '\\', '、', '，', '；'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                    return value.Count > 0;
                }
            }
        }

        value = [];
        return false;
    }

    private static bool TryInt(IReadOnlyDictionary<string, JsonElement> parameters, string key, out int value)
    {
        if (parameters.TryGetValue(key, out var element))
        {
            if (element.TryGetInt32(out value))
            {
                return true;
            }

            if (element.ValueKind == JsonValueKind.String &&
                int.TryParse(element.GetString(), out value))
            {
                return true;
            }
        }

        value = 0;
        return false;
    }

    private static bool TryBool(IReadOnlyDictionary<string, JsonElement> parameters, string key, out bool value)
    {
        if (parameters.TryGetValue(key, out var element))
        {
            if (element.ValueKind == JsonValueKind.True || element.ValueKind == JsonValueKind.False)
            {
                value = element.GetBoolean();
                return true;
            }

            if (element.ValueKind == JsonValueKind.String &&
                bool.TryParse(element.GetString(), out value))
            {
                return true;
            }
        }

        value = false;
        return false;
    }

    private static string NormalizeToken(string value) =>
        value.Trim().ToLowerInvariant().Replace('-', '_').Replace(' ', '_');

    private enum TriggerKind
    {
        Unknown,
        BattleStartOnce,
        ExEffectApplied,
        Counter,
        CounterReleaseOnNextEx
    }

    [Flags]
    private enum CounterSourceKind
    {
        None = 0,
        Ex = 1,
        Normal = 2
    }

    private enum TargetSelectorKind
    {
        Unknown,
        AlliesExceptSelf,
        NearestFrontlineAlliesExceptSelf,
        SingleExTarget
    }

    private sealed record ExCostChangeRuleSpec(
        string RuleId,
        TriggerKind Trigger,
        TargetSelectorKind TargetSelector,
        ExCostChangeEffectKind EffectKind,
        int Uses,
        int MaxTargets,
        string ExOptionId,
        int CounterThreshold,
        CounterSourceKind CounterSources,
        int ExDelayTicks,
        int NormalDelayTicks,
        bool AllowManualTrigger,
        string DisplayName);
}
