using System.Text.Json;
using BATL2.Core.Domain;

namespace BATL2.Core.Timeline;

public static class StageMechanicRuntime
{
    private const double ChokmahFirstReadySeconds = 91.333;
    private const double ChokmahNextReadySeconds = 90.3;
    private const int ChokmahActivationLimit = 2;
    private const double ChokmahStrikerEffectDelaySeconds = 0.767;
    private const double ChokmahStrikerEffectDurationSeconds = 22.033;
    private const double ChokmahEnemyEffectDelaySeconds = 2.433;
    private const double ChokmahEnemyEffectDurationSeconds = 20.067;

    public static bool Synchronize(MissionPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (!StageMechanicsCodec.TryParse(plan.StageMechanicsJson, out var profile, out _))
        {
            return false;
        }

        var changed = false;
        foreach (var rule in profile.Rules.Where(rule => !string.IsNullOrWhiteSpace(rule.MechanismId)))
        {
            if (rule.Timing.Mode is StageMechanicTimingModes.FixedPoint or StageMechanicTimingModes.FixedInterval)
            {
                if (rule.Timing.Occurrences.Count > 0)
                {
                    for (var index = 0; index < rule.Timing.Occurrences.Count; index++)
                    {
                        changed |= SynchronizeFixedOccurrence(plan, rule, rule.Timing.Occurrences[index], index);
                    }
                }
                else
                {
                    changed |= SynchronizeFixedChange(plan, rule);
                }
            }

            if (IsChokmahBallistaRule(rule))
            {
                changed |= SynchronizeChokmahBallista(plan, rule);
            }
        }

        return changed;
    }

    public static IReadOnlyList<StageRecoveryEffect> GetRecoveryEffects(MissionPlan plan)
    {
        Synchronize(plan);
        if (!StageMechanicsCodec.TryParse(plan.StageMechanicsJson, out var profile, out _))
        {
            return [];
        }

        var effects = new List<StageRecoveryEffect>();
        foreach (var rule in profile.Rules)
        {
            if (rule.Type == StageMechanicRuleTypes.AllyCostRecoveryBuff)
            {
                var target = StringParameter(rule.Parameters, "target", "all_allies");
                var flat = NumberParameter(rule.Parameters, "flat", 0);
                var ratio = NumberParameter(rule.Parameters, "percent", 0) / 100d;
                foreach (var change in ChangesFor(plan, rule))
                {
                    var end = change.EndTime ?? plan.Duration;
                    if (end.Value > change.StartTime.Value)
                    {
                        effects.Add(new StageRecoveryEffect(
                            change.StartTime,
                            end,
                            target,
                            flat,
                            ratio,
                            rule.MechanismId,
                            change.Id,
                            GetChangeDisplayName(rule, change)));
                    }
                }
            }
            else if (IsChokmahBallistaRule(rule))
            {
                var flat = NumberParameter(
                    rule.Parameters,
                    "striker_recovery_flat",
                    NumberParameter(rule.Parameters, "frontline_recovery_flat", 1000));
                var ratio = NumberParameter(
                    rule.Parameters,
                    "striker_recovery_percent",
                    NumberParameter(rule.Parameters, "frontline_recovery_percent", 0)) / 100d;
                foreach (var change in ChangesFor(plan, rule))
                {
                    var start = AddClamped(change.StartTime, ChokmahStrikerEffectDelaySeconds, plan.Duration);
                    var end = AddClamped(start, ChokmahStrikerEffectDurationSeconds, plan.Duration);
                    if (end.Value > start.Value)
                    {
                        effects.Add(new StageRecoveryEffect(
                            start,
                            end,
                            "all_striker_allies",
                            flat,
                            ratio,
                            rule.MechanismId,
                            change.Id,
                            GetChangeDisplayName(rule, change)));
                    }
                }
            }
        }

        return effects;
    }

    public static IReadOnlyList<StageDirectCostEffect> GetDirectCostEffects(MissionPlan plan)
    {
        Synchronize(plan);
        if (!StageMechanicsCodec.TryParse(plan.StageMechanicsJson, out var profile, out _))
        {
            return [];
        }

        var effects = new List<StageDirectCostEffect>();
        foreach (var rule in profile.Rules.Where(rule => rule.Type == StageMechanicRuleTypes.GlobalCostDirectChange))
        {
            var amount = NumberParameter(rule.Parameters, "amount", 0);
            foreach (var change in ChangesFor(plan, rule))
            {
                effects.Add(new StageDirectCostEffect(
                    change.StartTime,
                    amount,
                    rule.MechanismId,
                    change.Id,
                    rule.DisplayName));
            }
        }

        return effects;
    }

    public static IReadOnlyList<StageStudentDefeatEffect> GetStudentDefeatEffects(MissionPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        return plan.StageMechanicChanges
            .Where(change =>
                string.Equals(change.MechanismId, StageMechanicsCodec.SendOff, StringComparison.Ordinal) &&
                change.Target is { Kind: UnitKind.Student } &&
                !string.IsNullOrWhiteSpace(change.Target.Id))
            .Select(change => new StageStudentDefeatEffect(
                change.StartTime,
                change.Target!.Id,
                change.Id,
                GetChangeDisplayName(null, change)))
            .ToArray();
    }

    public static IReadOnlyList<StageCardOrderRemovalEffect> GetCardOrderRemovalEffects(MissionPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        return GetStudentDefeatEffects(plan)
            .Select(effect => new StageCardOrderRemovalEffect(
                effect.Time,
                effect.StudentId,
                effect.ChangeId,
                effect.DisplayName))
            .ToArray();
    }

    public static void AppendDerivedIntervals(MissionPlan plan, ICollection<DerivedTimelineInterval> intervals)
    {
        Synchronize(plan);
        if (!StageMechanicsCodec.TryParse(plan.StageMechanicsJson, out var profile, out _))
        {
            return;
        }

        foreach (var rule in profile.Rules)
        {
            if (rule.Type == StageMechanicRuleTypes.AllyBuff)
            {
                var label = StringParameter(rule.Parameters, "buff_name", rule.DisplayName);
                var target = StringParameter(rule.Parameters, "target", "all_allies");
                foreach (var change in ChangesFor(plan, rule))
                {
                    var end = change.EndTime ?? plan.Duration;
                    AppendBuffIntervals(plan, intervals, rule, change.StartTime, end, target, label);
                }
            }
            else if (IsChokmahBallistaRule(rule))
            {
                var strikerLabel = StringParameter(
                    rule.Parameters,
                    "striker_buff_name",
                    StringParameter(rule.Parameters, "frontline_buff_name", "必定暴击"));
                var enemyLabel = StringParameter(rule.Parameters, "enemy_buff_name", "弩炮易伤");
                foreach (var change in ChangesFor(plan, rule))
                {
                    var strikerStart = AddClamped(change.StartTime, ChokmahStrikerEffectDelaySeconds, plan.Duration);
                    var strikerEnd = AddClamped(strikerStart, ChokmahStrikerEffectDurationSeconds, plan.Duration);
                    AppendBuffIntervals(
                        plan,
                        intervals,
                        rule,
                        strikerStart,
                        strikerEnd,
                        "all_striker_allies",
                        strikerLabel);

                    var enemyStart = AddClamped(change.StartTime, ChokmahEnemyEffectDelaySeconds, plan.Duration);
                    var enemyEnd = AddClamped(enemyStart, ChokmahEnemyEffectDurationSeconds, plan.Duration);
                    AppendBuffIntervals(plan, intervals, rule, enemyStart, enemyEnd, "main_enemy", enemyLabel);
                }
            }
        }
    }

    public static bool IsAutomaticChangeId(string id) =>
        id.StartsWith("auto-stage:", StringComparison.Ordinal) ||
        id.StartsWith("fixed-stage:", StringComparison.Ordinal);

    private static bool SynchronizeFixedChange(MissionPlan plan, StageMechanicRule rule)
    {
        var id = $"fixed-stage:{rule.MechanismId}";
        if (plan.SuppressedAutomaticStageMechanicIds.Contains(id))
        {
            return false;
        }

        var startSeconds = rule.Timing.Mode == StageMechanicTimingModes.FixedPoint
            ? rule.Timing.TimeSeconds
            : rule.Timing.StartSeconds;
        if (startSeconds is null)
        {
            return false;
        }

        var start = TimeTick.FromSeconds(Math.Clamp(startSeconds.Value, 0, plan.Duration.TotalSeconds));
        var end = rule.Timing.Mode == StageMechanicTimingModes.FixedInterval && rule.Timing.EndSeconds is { } endSeconds
            ? TimeTick.FromSeconds(Math.Clamp(endSeconds, start.TotalSeconds, plan.Duration.TotalSeconds))
            : (TimeTick?)null;
        var index = plan.StageMechanicChanges.FindIndex(change => change.Id == id);
        if (index < 0)
        {
            plan.StageMechanicChanges.Add(new StageMechanicChangePoint(
                rule.MechanismId,
                start,
                end,
                false,
                id,
                "自动：固定关卡机制"));
            return true;
        }

        var existing = plan.StageMechanicChanges[index];
        if (existing.IsTimeOverridden || existing.StartTime == start && existing.EndTime == end)
        {
            return false;
        }

        plan.StageMechanicChanges[index] = existing with { StartTime = start, EndTime = end };
        return true;
    }

    private static bool SynchronizeFixedOccurrence(
        MissionPlan plan,
        StageMechanicRule rule,
        StageMechanicOccurrence occurrence,
        int occurrenceIndex)
    {
        var occurrenceId = string.IsNullOrWhiteSpace(occurrence.Id)
            ? $"occurrence-{occurrenceIndex + 1}"
            : occurrence.Id;
        var id = $"fixed-stage:{rule.MechanismId}:{occurrenceId}";
        if (plan.SuppressedAutomaticStageMechanicIds.Contains(id))
        {
            return false;
        }

        var start = TimeTick.FromSeconds(Math.Clamp(occurrence.StartSeconds, 0, plan.Duration.TotalSeconds));
        var rawEnd = occurrence.EndSeconds ??
                     (occurrence.DurationSeconds is { } duration ? occurrence.StartSeconds + duration : (double?)null);
        var end = rawEnd is { } endSeconds
            ? TimeTick.FromSeconds(Math.Max(endSeconds, start.TotalSeconds))
            : (TimeTick?)null;
        var note = occurrence.DisplayName.Trim();
        var index = plan.StageMechanicChanges.FindIndex(change => change.Id == id);
        if (index < 0)
        {
            plan.StageMechanicChanges.Add(new StageMechanicChangePoint(
                rule.MechanismId,
                start,
                end,
                false,
                id,
                note));
            return true;
        }

        var existing = plan.StageMechanicChanges[index];
        var nextStart = existing.IsTimeOverridden ? existing.StartTime : start;
        var nextEnd = existing.IsTimeOverridden ? existing.EndTime : end;
        if (existing.StartTime == nextStart && existing.EndTime == nextEnd && existing.Note == note)
        {
            return false;
        }

        plan.StageMechanicChanges[index] = existing with
        {
            StartTime = nextStart,
            EndTime = nextEnd,
            Note = note
        };
        return true;
    }

    private static bool SynchronizeChokmahBallista(MissionPlan plan, StageMechanicRule rule)
    {
        var unitName = StringParameter(rule.Parameters, "associated_unit_name", "ballista control device");
        var unitDisplayName = StringParameter(rule.Parameters, "associated_unit_display_name", "弩炮控制装置");
        var matchingUnitIds = plan.OtherUnits
            .Where(unit => string.Equals(unit.DisplayName, unitName, StringComparison.Ordinal) ||
                           string.Equals(unit.Id, unitName, StringComparison.Ordinal) ||
                           string.Equals(unit.DisplayName, unitDisplayName, StringComparison.Ordinal) ||
                           string.Equals(unit.Id, unitDisplayName, StringComparison.Ordinal))
            .SelectMany(unit => new[] { unit.Id, unit.DisplayName })
            .Append(unitName)
            .Append(unitDisplayName)
            .ToHashSet(StringComparer.Ordinal);
        var candidates = plan.SkillCasts
            .Where(cast => cast.Kind == SkillKind.Ex)
            .Select(cast => CreateActivationCandidate(plan, cast, matchingUnitIds))
            .Where(candidate => candidate is not null)
            .Select(candidate => candidate!)
            .OrderBy(candidate => candidate.EffectTime.Value)
            .ToArray();

        var candidateSkillIds = candidates.Select(item => item.SkillId).ToHashSet(StringComparer.Ordinal);
        var changed = false;
        for (var index = plan.StageMechanicChanges.Count - 1; index >= 0; index--)
        {
            var change = plan.StageMechanicChanges[index];
            if (change.MechanismId == rule.MechanismId &&
                !string.IsNullOrWhiteSpace(change.SourceSkillId) &&
                !candidateSkillIds.Contains(change.SourceSkillId) &&
                !change.IsTimeOverridden)
            {
                plan.StageMechanicChanges.RemoveAt(index);
                changed = true;
            }
        }

        var manualChanges = plan.StageMechanicChanges
            .Where(change => change.MechanismId == rule.MechanismId && string.IsNullOrWhiteSpace(change.SourceSkillId))
            .Select(change => new ActivationEvent(change.StartTime, true, change))
            .ToArray();
        var events = manualChanges
            .Concat(candidates.Select(candidate => new ActivationEvent(candidate.EffectTime, false, null, candidate)))
            .OrderBy(item => item.Time.Value)
            .ThenByDescending(item => item.IsManual)
            .ToArray();

        var activationCount = 0;
        var readyAt = TimeTick.FromSeconds(ChokmahFirstReadySeconds);
        foreach (var activationEvent in events)
        {
            if (activationCount >= ChokmahActivationLimit)
            {
                break;
            }

            if (activationEvent.IsManual)
            {
                activationCount++;
                readyAt = AddClamped(activationEvent.Time, ChokmahNextReadySeconds, plan.Duration);
                continue;
            }

            if (activationEvent.Time.Value < readyAt.Value || activationEvent.Candidate is not { } candidate)
            {
                continue;
            }

            var id = $"auto-stage:{rule.MechanismId}:{candidate.SkillId}";
            if (plan.SuppressedAutomaticStageMechanicIds.Contains(id))
            {
                continue;
            }

            var index = plan.StageMechanicChanges.FindIndex(change => change.Id == id);
            var activationTime = candidate.EffectTime;
            if (index < 0)
            {
                plan.StageMechanicChanges.Add(new StageMechanicChangePoint(
                    rule.MechanismId,
                    activationTime,
                    null,
                    false,
                    id,
                    "自动：弩炮控制装置开启",
                    candidate.SkillId));
                changed = true;
            }
            else
            {
                var existing = plan.StageMechanicChanges[index];
                if (existing.IsTimeOverridden)
                {
                    activationTime = existing.StartTime;
                }
                else if (existing.StartTime != activationTime)
                {
                    plan.StageMechanicChanges[index] = existing with { StartTime = activationTime };
                    changed = true;
                }
            }

            activationCount++;
            readyAt = AddClamped(activationTime, ChokmahNextReadySeconds, plan.Duration);
        }

        return changed;
    }

    private static ActivationCandidate? CreateActivationCandidate(
        MissionPlan plan,
        SkillCast cast,
        IReadOnlySet<string> matchingUnitIds)
    {
        var student = plan.Students.FirstOrDefault(item => item.Id == cast.StudentId);
        if (student is null)
        {
            return null;
        }

        var firstRelevantEffect = StudentSkillEffectResolver.Resolve(student, cast)
            .Select((effect, index) => new
            {
                Effect = effect,
                Target = cast.EffectTargets is { Count: > 0 } targets && index < targets.Count
                    ? targets[index]
                    : cast.Target
            })
            .Where(item =>
                item.Effect.EffectKind is SkillEffectKind.Damage or SkillEffectKind.Buff &&
                item.Target.Kind == UnitKind.OtherUnit &&
                matchingUnitIds.Contains(item.Target.Id))
            .OrderBy(item => item.Effect.PreCast.Value)
            .FirstOrDefault();
        if (firstRelevantEffect is null)
        {
            return null;
        }

        return new ActivationCandidate(
            cast.Id,
            AddClamped(cast.CastTime, firstRelevantEffect.Effect.PreCast.TotalSeconds, plan.Duration));
    }

    private static IEnumerable<StageMechanicChangePoint> ChangesFor(MissionPlan plan, StageMechanicRule rule)
    {
        if (rule.Timing.Mode == StageMechanicTimingModes.LinkedChange)
        {
            var linkedMechanismId = StringParameter(rule.Parameters, "linked_mechanism_id", string.Empty);
            var linkedOccurrenceId = StringParameter(rule.Parameters, "linked_occurrence_id", string.Empty);
            return plan.StageMechanicChanges.Where(change =>
                change.MechanismId == linkedMechanismId &&
                (string.IsNullOrWhiteSpace(linkedOccurrenceId) ||
                 change.Id.EndsWith($":{linkedOccurrenceId}", StringComparison.Ordinal)));
        }

        return plan.StageMechanicChanges.Where(change => change.MechanismId == rule.MechanismId);
    }

    public static string GetChangeDisplayName(StageMechanicRule? rule, StageMechanicChangePoint change)
    {
        if (string.Equals(change.MechanismId, StageMechanicsCodec.SendOff, StringComparison.Ordinal))
        {
            return string.IsNullOrWhiteSpace(change.Note) ? "送人" : change.Note;
        }

        if (change.Id.StartsWith("fixed-stage:", StringComparison.Ordinal) &&
            !string.IsNullOrWhiteSpace(change.Note) &&
            !change.Note.StartsWith("自动：", StringComparison.Ordinal))
        {
            return change.Note;
        }

        return string.IsNullOrWhiteSpace(rule?.DisplayName) ? change.MechanismId : rule.DisplayName;
    }

    private static bool IsChokmahBallistaRule(StageMechanicRule rule) =>
        rule.Type == StageMechanicRuleTypes.ChokmahBallistaControlDevice;

    private static void AppendBuffIntervals(
        MissionPlan plan,
        ICollection<DerivedTimelineInterval> intervals,
        StageMechanicRule rule,
        TimeTick start,
        TimeTick end,
        string target,
        string label)
    {
        if (end.Value <= start.Value)
        {
            return;
        }

        IEnumerable<UnitRef> targets = target switch
        {
            "all_allies" or "all_students" => plan.Students.Select(student => UnitRef.Student(student.Id)),
            "all_striker_allies" or "all_frontline_allies" => plan.Students
                .Where(student => student.Position == StudentPositionKind.Striker)
                .Select(student => UnitRef.Student(student.Id)),
            "all_special_allies" or "all_backline_allies" => plan.Students
                .Where(student => student.Position == StudentPositionKind.Special)
                .Select(student => UnitRef.Student(student.Id)),
            "main_enemy" => [UnitRef.MainEnemy(plan.MainEnemy?.Id ?? "main-enemy")],
            _ => []
        };
        foreach (var unit in targets)
        {
            intervals.Add(new DerivedTimelineInterval(
                start,
                end,
                DerivedIntervalKind.Buff,
                unit,
                $"stage-mechanic:{rule.MechanismId}",
                "关卡机制",
                label,
                Note: $"来源：关卡机制 / {rule.DisplayName}"));
        }
    }

    private static TimeTick AddClamped(TimeTick time, double seconds, TimeTick duration) =>
        new(Math.Clamp(time.Value + TimeTick.FromSeconds(Math.Max(0, seconds)).Value, 0, duration.Value));

    private static string StringParameter(
        IReadOnlyDictionary<string, JsonElement> parameters,
        string name,
        string fallback) =>
        parameters.TryGetValue(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? fallback
            : fallback;

    private static double NumberParameter(
        IReadOnlyDictionary<string, JsonElement> parameters,
        string name,
        double fallback) =>
        parameters.TryGetValue(name, out var value) && value.TryGetDouble(out var number) && double.IsFinite(number)
            ? number
            : fallback;

    private sealed record ActivationCandidate(string SkillId, TimeTick EffectTime);

    private sealed record ActivationEvent(
        TimeTick Time,
        bool IsManual,
        StageMechanicChangePoint? Change = null,
        ActivationCandidate? Candidate = null);
}

public sealed record StageRecoveryEffect(
    TimeTick StartTime,
    TimeTick EndTime,
    string Target,
    double Flat,
    double Ratio,
    string MechanismId,
    string ChangeId,
    string DisplayName);

public sealed record StageDirectCostEffect(
    TimeTick Time,
    double Amount,
    string MechanismId,
    string ChangeId,
    string DisplayName);

public sealed record StageStudentDefeatEffect(
    TimeTick Time,
    string StudentId,
    string ChangeId,
    string DisplayName);

public sealed record StageCardOrderRemovalEffect(
    TimeTick Time,
    string StudentId,
    string ChangeId,
    string DisplayName);
