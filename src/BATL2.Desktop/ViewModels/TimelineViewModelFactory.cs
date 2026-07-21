using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using BATL2.Core.Domain;
using BATL2.Core.Timeline;
using BATL2.Desktop.Services;

namespace BATL2.Desktop.ViewModels;

public static class TimelineViewModelFactory
{
    private static readonly Dictionary<string, Bitmap> IconCache = new(StringComparer.OrdinalIgnoreCase);

    public static TimelineViewModel FromMission(MissionPlan plan, bool showOtherUnits = true)
    {
        using var operation = DiagnosticLog.Begin(
            "TimelineViewModelFactory.FromMission",
            $"students={plan.Students.Count}; skills={plan.SkillCasts.Count}; events={plan.Events.Count}; " +
            $"otherUnits={plan.OtherUnits.Count}; showOtherUnits={showOtherUnits}");
        var studentsById = plan.Students.ToDictionary(student => student.Id);
        var unitDisplayNames = BuildUnitDisplayNames(plan);
        DiagnosticLog.Write("TimelineViewModelFactory: DerivedTimelineCalculator.Calculate");
        var derived = new DerivedTimelineCalculator().Calculate(plan);
        DiagnosticLog.Write($"TimelineViewModelFactory: derived intervals={derived.Intervals.Count}");
        DiagnosticLog.Write("TimelineViewModelFactory: calculating cost timeline");
        var costResult = new CostTimelineCalculator().Calculate(plan);
        DiagnosticLog.Write($"TimelineViewModelFactory: cost timeline calculated | points={costResult.Points.Count}");
        var lanes = new List<TimelineLaneViewModel>();
        var durationSeconds = plan.Duration.TotalSeconds;

        var eventBars = derived.Intervals
            .Where(interval => interval.Kind == DerivedIntervalKind.Event)
            .Select(interval => CreateDerivedBar(
                interval,
                studentsById,
                unitDisplayNames,
                plan.CompactStudentIds,
                durationSeconds))
            .ToArray();
        lanes.Add(new TimelineLaneViewModel(
            "Events", eventBars, "events", "Events", string.Empty, null, false, false));

        AddStageMechanicLanes(lanes, plan, durationSeconds);
        DiagnosticLog.Write($"TimelineViewModelFactory: base/stage lanes built | lanes={lanes.Count}");

        if (plan.MainEnemy is { } mainEnemy)
        {
            AddEnemyLanes(
                lanes,
                mainEnemy,
                UnitKind.MainEnemy,
                derived,
                studentsById,
                unitDisplayNames,
                plan.CompactStudentIds,
                durationSeconds);
        }

        foreach (var otherUnit in (showOtherUnits ? plan.OtherUnits : [])
                     .Where(unit => !string.IsNullOrWhiteSpace(unit.Id) || !string.IsNullOrWhiteSpace(unit.DisplayName)))
        {
            AddEnemyLanes(
                lanes,
                otherUnit,
                UnitKind.OtherUnit,
                derived,
                studentsById,
                unitDisplayNames,
                plan.CompactStudentIds,
                durationSeconds);
        }

        foreach (var student in plan.Students)
        {
            DiagnosticLog.Write($"TimelineViewModelFactory: building student lane | id={student.Id}");
            var exSkills = plan.SkillCasts
                .Where(skill => skill.StudentId == student.Id && skill.Kind == SkillKind.Ex)
                .OrderBy(skill => skill.CastTime.Value)
                .ToArray();
            var exOptions = GetExOptions(student);
            var exBars = exSkills
                .Select(skill => CreateSkillBar(
                    skill,
                    studentsById,
                    durationSeconds,
                    CreateExLabel(skill, exOptions),
                    exOptions,
                    costResult.ResolvedSkillCosts,
                    costResult.ResolvedSkillCostDetails,
                    unitDisplayNames))
                .ToArray();
            var normalBars = plan.SkillCasts
                .Where(skill => skill.StudentId == student.Id && skill.Kind == SkillKind.Normal)
                .OrderBy(skill => skill.CastTime.Value)
                .Select(skill => CreateSkillBar(
                    skill,
                    studentsById,
                    durationSeconds,
                    resolvedSkillCosts: costResult.ResolvedSkillCosts,
                    resolvedSkillCostDetails: costResult.ResolvedSkillCostDetails,
                    unitDisplayNames: unitDisplayNames))
                .ToArray();
            var studentMechanicBars = CreateStudentMechanicBars(plan, student, durationSeconds);
            var buffIntervals = derived.Intervals
                .Where(interval =>
                    interval.Kind == DerivedIntervalKind.Buff &&
                    interval.Target.Kind == UnitKind.Student &&
                    (interval.Target.Id == student.Id || interval.Target.Id == student.DisplayName))
                .ToArray();
            var buffBars = CreateBuffBars(buffIntervals, studentsById, unitDisplayNames, plan.CompactStudentIds, durationSeconds);
            var isCompact = plan.CompactStudentIds.Contains(student.Id);
            var icon = LoadIcon(student.ImagePath);
            var studentColor = StudentColor(student);

            lanes.Add(new TimelineLaneViewModel(
                $"{student.DisplayName} EX", exBars, student.Id, student.DisplayName, "EX", icon, isCompact, true,
                CreateStudentTooltip(student), studentColor));
            if (!isCompact)
            {
                lanes.Add(new TimelineLaneViewModel(
                    $"{student.DisplayName} NS", normalBars, student.Id, student.DisplayName, "NS", icon, false, true,
                    CreateStudentTooltip(student), studentColor));
                if (studentMechanicBars.Length > 0)
                {
                    lanes.Add(new TimelineLaneViewModel(
                        $"{student.DisplayName} Mechanic", studentMechanicBars, student.Id, student.DisplayName, "机制", icon, false, true,
                        CreateStudentTooltip(student), studentColor));
                }
                lanes.Add(new TimelineLaneViewModel(
                    $"{student.DisplayName} Buff", buffBars, student.Id, student.DisplayName, "Buff", icon, false, true,
                    CreateStudentTooltip(student), studentColor));
            }
        }

        DiagnosticLog.Write($"TimelineViewModelFactory: all lanes built | lanes={lanes.Count}");
        var costPoints = costResult.Points
            .Select(point => new TimelineCostPointViewModel(point.Time.TotalSeconds, point.Cost))
            .ToArray();

        var costMarkers = plan.CostCheckpoints
            .Select(checkpoint => new TimelineCostMarkerViewModel(
                checkpoint.Time.TotalSeconds,
                TimelineCostMarkerKind.RecoveryRate,
                checkpoint.RecoveryPerSecond,
                $"回费速度节点：{DisplaySource(checkpoint.Source)}\n倒计时：{FormatCountdown(durationSeconds, checkpoint.Time.TotalSeconds)}\n回费速度：{costResult.AtOrBefore(checkpoint.Time.TotalSeconds).RecoveryPerSecond * 10000:0.###}",
                checkpoint.Id))
            .Concat(plan.DirectCostChanges.Select(change => new TimelineCostMarkerViewModel(
                change.Time.TotalSeconds,
                TimelineCostMarkerKind.DirectChange,
                change.Amount,
                $"费用直接增减：{DisplaySource(change.Source)}\n倒计时：{FormatCountdown(durationSeconds, change.Time.TotalSeconds)}\n变化：{change.Amount:+0.####;-0.####;0}" +
                (string.IsNullOrWhiteSpace(change.Note) ? string.Empty : $"\n备注：{change.Note}"),
                change.Id)))
            .Concat(StageMechanicRuntime.GetRecoveryEffects(plan).SelectMany(effect => new[]
            {
                new TimelineCostMarkerViewModel(
                    effect.StartTime.TotalSeconds,
                    TimelineCostMarkerKind.RecoveryRate,
                    effect.Flat,
                    $"回费速度节点：关卡机制 / {effect.DisplayName}（开始）\n倒计时：{FormatCountdown(durationSeconds, effect.StartTime.TotalSeconds)}\n回费速度：{costResult.AtOrBefore(effect.StartTime.TotalSeconds).RecoveryPerSecond * 10000:0.###}\nflat：{effect.Flat:0.###}｜ratio：{effect.Ratio:P3}",
                    $"stage-recovery-start:{effect.ChangeId}",
                    true),
                new TimelineCostMarkerViewModel(
                    effect.EndTime.TotalSeconds,
                    TimelineCostMarkerKind.RecoveryRate,
                    0,
                    $"回费速度节点：关卡机制 / {effect.DisplayName}（结束）\n倒计时：{FormatCountdown(durationSeconds, effect.EndTime.TotalSeconds)}\n回费速度：{costResult.AtOrBefore(effect.EndTime.TotalSeconds).RecoveryPerSecond * 10000:0.###}",
                    $"stage-recovery-end:{effect.ChangeId}",
                    true)
            }))
            .Concat(StageMechanicRuntime.GetDirectCostEffects(plan).Select(effect => new TimelineCostMarkerViewModel(
                effect.Time.TotalSeconds,
                TimelineCostMarkerKind.DirectChange,
                effect.Amount,
                $"费用直接增减：关卡机制 / {effect.DisplayName}\n倒计时：{FormatCountdown(durationSeconds, effect.Time.TotalSeconds)}\n变化：{effect.Amount:+0.####;-0.####;0}",
                $"stage-direct:{effect.ChangeId}",
                true)))
            .Concat(StageMechanicRuntime.GetStudentDefeatEffects(plan).Select(effect => new TimelineCostMarkerViewModel(
                effect.Time.TotalSeconds,
                TimelineCostMarkerKind.RecoveryRate,
                0,
                $"回费速度节点：关卡机制 / {effect.DisplayName}\n倒计时：{FormatCountdown(durationSeconds, effect.Time.TotalSeconds)}\n回费速度：{costResult.AtOrBefore(effect.Time.TotalSeconds).RecoveryPerSecond * 10000:0.###}\n效果：目标学生退场，回费贡献归零",
                $"stage-defeat:{effect.ChangeId}",
                true)))
            .OrderBy(marker => marker.Second)
            .ToArray();

        DiagnosticLog.Write($"TimelineViewModelFactory: creating final model | markers={costMarkers.Length}");
        return new TimelineViewModel(plan.Duration.TotalSeconds, plan.MaxCost, costPoints, lanes, costMarkers);
    }

    private static string DisplaySource(string? source) =>
        string.IsNullOrWhiteSpace(source) ? "未标注来源" : source;

    private static IReadOnlyDictionary<string, string> BuildUnitDisplayNames(MissionPlan plan)
    {
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var student in plan.Students)
        {
            AddUnitDisplayName(names, student.Id, student.DisplayName);
            AddUnitDisplayName(names, student.DisplayName, student.DisplayName);
        }

        if (plan.MainEnemy is { } mainEnemy)
        {
            AddUnitDisplayName(names, mainEnemy.Id, mainEnemy.DisplayName);
            AddUnitDisplayName(names, mainEnemy.DisplayName, mainEnemy.DisplayName);
        }

        foreach (var unit in plan.OtherUnits)
        {
            AddUnitDisplayName(names, unit.Id, unit.DisplayName);
            AddUnitDisplayName(names, unit.DisplayName, unit.DisplayName);
        }

        return names;
    }

    private static void AddUnitDisplayName(IDictionary<string, string> names, string? id, string? displayName)
    {
        if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(displayName))
        {
            return;
        }

        names[id.Trim()] = displayName.Trim();
    }

    private static void AddStageMechanicLanes(
        ICollection<TimelineLaneViewModel> lanes,
        MissionPlan plan,
        double durationSeconds)
    {
        if (!StageMechanicsCodec.TryParse(plan.StageMechanicsJson, out var profile, out _))
        {
            return;
        }

        var rulesById = profile.Rules
            .Where(rule => !string.IsNullOrWhiteSpace(rule.MechanismId))
            .GroupBy(rule => rule.MechanismId, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);

        foreach (var rule in profile.Rules.Where(rule => !string.IsNullOrWhiteSpace(rule.MechanismId)))
        {
            var changes = plan.StageMechanicChanges
                .Where(change => string.Equals(change.MechanismId, rule.MechanismId, StringComparison.Ordinal))
                .OrderBy(change => change.StartTime.Value)
                .Select(change => CreateStageMechanicBar(change, rule, durationSeconds))
                .ToArray();

            lanes.Add(new TimelineLaneViewModel(
                $"关卡机制 {DisplayMechanismName(rule)}",
                changes,
                "stage-mechanics",
                "关卡机制",
                DisplayMechanismName(rule),
                null,
                false,
                false));
        }

        var unknownChanges = plan.StageMechanicChanges
            .Where(change => !rulesById.ContainsKey(change.MechanismId))
            .GroupBy(change => change.MechanismId, StringComparer.Ordinal);
        foreach (var group in unknownChanges)
        {
            var bars = group
                .OrderBy(change => change.StartTime.Value)
                .Select(change => CreateStageMechanicBar(change, null, durationSeconds))
                .ToArray();
            lanes.Add(new TimelineLaneViewModel(
                $"关卡机制 {DisplayMechanismName(null, group.Key)}",
                bars,
                "stage-mechanics",
                "关卡机制",
                DisplayMechanismName(null, group.Key),
                null,
                false,
                false));
        }
    }

    private static TimelineBarViewModel CreateStageMechanicBar(
        StageMechanicChangePoint change,
        StageMechanicRule? rule,
        double durationSeconds)
    {
        var start = change.StartTime.TotalSeconds;
        var end = change.EndTime?.TotalSeconds ?? start;
        if (end < start)
        {
            (start, end) = (end, start);
        }

        var name = StageMechanicRuntime.GetChangeDisplayName(rule, change);
        var timing = rule?.Timing.Mode ?? "unknown";
        var details =
            $"{name}\n" +
            $"类型：{rule?.Type ?? "unknown"}\n" +
            $"倒计时：{FormatCountdown(durationSeconds, start)}" +
            (change.EndTime is null ? string.Empty : $" - {FormatCountdown(durationSeconds, end)}") +
            $"\n时间模式：{timing}" +
            (change.LinkStartAndEnd ? "\n起止联动：是" : string.Empty) +
            (string.IsNullOrWhiteSpace(change.Note) ? string.Empty : $"\n备注：{change.Note}");

        return new TimelineBarViewModel(
            start,
            end,
            name,
            TimelineBarKind.StageMechanic,
            details,
            SourceStageMechanicChangeId: change.Id,
            IsStageMechanic: true);
    }

    private static TimelineBarViewModel[] CreateStudentMechanicBars(
        MissionPlan plan,
        StudentSnapshot student,
        double durationSeconds)
    {
        var manualByKey = plan.StudentMechanicTriggers
            .Where(trigger => string.Equals(trigger.StudentId, student.Id, StringComparison.Ordinal))
            .ToDictionary(
                trigger => $"{trigger.StudentId}:{trigger.RuleId}:{trigger.Time.Value}",
                trigger => trigger,
                StringComparer.Ordinal);

        return ExCostChangeRuntime.GetTriggerMarkers(plan)
            .Where(marker => string.Equals(marker.StudentId, student.Id, StringComparison.Ordinal))
            .OrderBy(marker => marker.Tick)
            .Select(marker =>
            {
                var second = marker.Tick / (double)TimeTick.TicksPerSecond;
                var sourceText = marker.IsManual ? "手动配置" : "自动推导";
                var details =
                    $"{marker.StudentName}-{marker.DisplayName}\n" +
                    $"时间：{FormatCountdown(durationSeconds, second)}\n" +
                    $"来源：{sourceText}" +
                    (marker.IsOverridden ? "\n状态：已被手动配置覆盖" : string.Empty);
                var key = $"{marker.StudentId}:{marker.RuleId}:{marker.Tick}";
                manualByKey.TryGetValue(key, out var trigger);
                if (!string.IsNullOrWhiteSpace(trigger?.Note))
                {
                    details += $"\n备注：{trigger.Note}";
                }

                return new TimelineBarViewModel(
                    second,
                    second,
                    marker.DisplayName,
                    TimelineBarKind.StudentMechanic,
                    details,
                    SourceStudentMechanicTriggerId: trigger?.Id,
                    IsStudentMechanicManual: marker.IsManual,
                    IsStudentMechanicOverridden: marker.IsOverridden);
            })
            .ToArray();
    }

    private static string DisplayMechanismName(StageMechanicRule? rule, string fallback = "机制")
    {
        if (string.Equals(fallback, StageMechanicsCodec.SendOff, StringComparison.Ordinal))
        {
            return "送人";
        }

        return string.IsNullOrWhiteSpace(rule?.DisplayName)
            ? fallback
            : rule.DisplayName;
    }

    private static void AddEnemyLanes(
        ICollection<TimelineLaneViewModel> lanes,
        EnemySnapshot enemy,
        UnitKind unitKind,
        DerivedTimeline derived,
        IReadOnlyDictionary<string, StudentSnapshot> studentsById,
        IReadOnlyDictionary<string, string> unitDisplayNames,
        IReadOnlySet<string> compactStudentIds,
        double durationSeconds)
    {
        var intervals = derived.Intervals
            .Where(interval =>
                interval.Target.Kind == unitKind &&
                (interval.Target.Id == enemy.Id || interval.Target.Id == enemy.DisplayName))
            .ToArray();
        var buffBars = CreateBuffBars(
            intervals.Where(interval => interval.Kind == DerivedIntervalKind.Buff),
            studentsById,
            unitDisplayNames,
            compactStudentIds,
            durationSeconds);
        var damageBars = intervals
            .Where(interval => interval.Kind is DerivedIntervalKind.Damage or DerivedIntervalKind.Hit)
            .Select(interval => CreateDerivedBar(interval, studentsById, unitDisplayNames, compactStudentIds, durationSeconds))
            .ToArray();
        var groupKey = $"enemy:{unitKind}:{enemy.Id}";

        lanes.Add(new TimelineLaneViewModel(
            $"{enemy.DisplayName} Buff",
            buffBars,
            groupKey,
            enemy.DisplayName,
            "Buff",
            null,
            false,
            false));
        lanes.Add(new TimelineLaneViewModel(
            $"{enemy.DisplayName} Damage",
            damageBars,
            groupKey,
            enemy.DisplayName,
            "受击",
            null,
            false,
            false));
    }

    private static TimelineBarViewModel CreateSkillBar(
        SkillCast skill,
        IReadOnlyDictionary<string, StudentSnapshot> studentsById,
        double durationSeconds,
        string? labelOverride = null,
        IReadOnlyList<StudentExOption>? exOptions = null,
        IReadOnlyDictionary<string, int>? resolvedSkillCosts = null,
        IReadOnlyDictionary<string, StudentExCostMechanicResolver.CostResolution>? resolvedSkillCostDetails = null,
        IReadOnlyDictionary<string, string>? unitDisplayNames = null)
    {
        var student = studentsById[skill.StudentId];
        var exOption = skill.Kind == SkillKind.Ex
            ? exOptions?.FirstOrDefault(option => option.OptionId == skill.ExOptionId)
            : null;
        var releaseTime = skill.CastTime.TotalSeconds;
        var label = labelOverride ?? (skill.Kind == SkillKind.Ex ? "EX" : "NS");
        var kindName = skill.Kind == SkillKind.Ex ? "EX" : "NS";
        var baseCost = skill.Kind == SkillKind.Ex ? skill.ResolveTemplateCost(student) : 0;
        var actualCost = skill.Kind == SkillKind.Ex &&
                         !string.IsNullOrWhiteSpace(skill.Id) &&
                         resolvedSkillCosts?.TryGetValue(skill.Id, out var resolvedCost) == true
            ? resolvedCost
            : skill.ResolveCost(student);
        var resolution = skill.Kind == SkillKind.Ex &&
                         !string.IsNullOrWhiteSpace(skill.Id) &&
                         resolvedSkillCostDetails?.TryGetValue(skill.Id, out var resolvedDetails) == true
            ? resolvedDetails
            : null;
        var cost = FormatCostDetails(skill, student, actualCost, resolution);
        var effects = StudentSkillEffectResolver.Resolve(student, skill);
        var effectDetails = effects.Count == 1
            ? $"生效倒计时：{FormatCountdown(durationSeconds, releaseTime + effects[0].PreCast.TotalSeconds)} - " +
              $"{FormatCountdown(durationSeconds, releaseTime + effects[0].PreCast.TotalSeconds + effects[0].Duration.TotalSeconds)}"
            : string.Join(
                "\n",
                effects.Select((effect, index) =>
                {
                    var effectStart = releaseTime + effect.PreCast.TotalSeconds;
                    var effectEnd = effectStart + effect.Duration.TotalSeconds;
                    var effectTarget = skill.EffectTargets is { Count: > 0 } targets && index < targets.Count
                        ? targets[index]
                        : skill.Target;
                    return $"效果 {index + 1} · {effect.EffectKind}：{FormatCountdown(durationSeconds, effectStart)} - {FormatCountdown(durationSeconds, effectEnd)} · 目标 {effectTarget.Kind}/{effectTarget.Id}";
                }));
        var details =
            $"{student.DisplayName} · {kindName}\n" +
            $"释放倒计时：{FormatCountdown(durationSeconds, releaseTime)}\n" +
            $"{effectDetails}\n" +
            $"费用：{cost}" + (effects.Count == 1 ? $" · 类型：{effects[0].EffectKind}" : string.Empty) + "\n" +
            (effects.Count == 1 ? $"目标：{skill.Target.Kind} / {skill.Target.Id}" : "目标：见各效果") +
            (string.IsNullOrWhiteSpace(skill.Note) ? string.Empty : $"\n备注：{skill.Note}");

        return new TimelineBarViewModel(
            releaseTime,
            releaseTime,
            label,
            skill.Kind == SkillKind.Ex ? TimelineBarKind.Ex : TimelineBarKind.Normal,
            BuildSkillDetails(skill, student, kindName, durationSeconds, releaseTime, effects, cost, studentsById, unitDisplayNames),
            SourceSkillId: skill.Id,
            FillColor: StudentColor(student));
    }

    private static string BuildSkillDetails(
        SkillCast skill,
        StudentSnapshot student,
        string kindName,
        double durationSeconds,
        double releaseTime,
        IReadOnlyList<ResolvedStudentSkillEffect> effects,
        string cost,
        IReadOnlyDictionary<string, StudentSnapshot> studentsById,
        IReadOnlyDictionary<string, string>? unitDisplayNames)
    {
        var effectDetails = effects.Count == 1
            ? $"生效：{FormatCountdown(durationSeconds, releaseTime + effects[0].PreCast.TotalSeconds)} - " +
              $"{FormatCountdown(durationSeconds, releaseTime + effects[0].PreCast.TotalSeconds + effects[0].Duration.TotalSeconds)}"
            : string.Join(
                "\n",
                effects.Select((effect, index) =>
                {
                    var effectStart = releaseTime + effect.PreCast.TotalSeconds;
                    var effectEnd = effectStart + effect.Duration.TotalSeconds;
                    var effectTarget = skill.EffectTargets is { Count: > 0 } targets && index < targets.Count
                        ? targets[index]
                        : skill.Target;
                    return $"效果 {index + 1} · {effect.EffectKind}：{FormatCountdown(durationSeconds, effectStart)} - {FormatCountdown(durationSeconds, effectEnd)} · 目标：{FormatUnitRef(effectTarget, studentsById, unitDisplayNames)}";
                }));

        return
            $"{student.DisplayName} · {kindName}\n" +
            $"释放：{FormatCountdown(durationSeconds, releaseTime)}\n" +
            $"{effectDetails}\n" +
            $"费用：{cost}\n" +
            (effects.Count == 1 ? $"目标：{FormatUnitRef(skill.Target, studentsById, unitDisplayNames)}" : "目标：见各效果") +
            (string.IsNullOrWhiteSpace(skill.Note) ? string.Empty : $"\n备注：{skill.Note}");
    }

    private static IReadOnlyList<StudentExOption> GetExOptions(StudentSnapshot student)
    {
        var options = StudentSkillEffectResolver.GetExOptions(student);
        return options.Count > 1 ? options : [];
    }

    private static string FormatCostDetails(
        SkillCast skill,
        StudentSnapshot student,
        int actualCost,
        StudentExCostMechanicResolver.CostResolution? resolution)
    {
        if (skill.Kind != SkillKind.Ex)
        {
            return "0";
        }

        if (resolution is null || !resolution.HasMechanicDetails)
        {
            return actualCost.ToString();
        }

        if (resolution.IsManualOverride)
        {
            return $"{resolution.FinalCost}（用户费用超控）";
        }

        var parts = new List<string> { $"基础 {resolution.TemplateCost}" };
        if (resolution.ExCostChange is { } change)
        {
            var label = change.EffectKind switch
            {
                ExCostChangeEffectKind.MinusOneNextEx => "-1",
                ExCostChangeEffectKind.HalfCostNextEx => "减半",
                _ => "费用变更"
            };
            parts.Add($"{label} → {change.ChangedCost}");
        }

        if (resolution.CopiedCardDiscountApplied)
        {
            parts.Add($"复制牌 -1 → {resolution.CostAfterCopiedCard}");
        }

        if (resolution.MaxExtraCost > 0)
        {
            parts.Add(resolution.ExtraCost > 0
                ? $"额外消耗 +{resolution.ExtraCost} → {resolution.FinalCost}"
                : $"可额外消耗 0/{resolution.MaxExtraCost}");
        }

        return $"{resolution.FinalCost}（{string.Join("；", parts)}）";
    }

    private static string FormatUnitRef(
        UnitRef target,
        IReadOnlyDictionary<string, StudentSnapshot> studentsById,
        IReadOnlyDictionary<string, string>? unitDisplayNames = null)
    {
        return target.Kind switch
        {
            UnitKind.Student when studentsById.TryGetValue(target.Id, out var student) => student.DisplayName,
            UnitKind.Student when unitDisplayNames?.TryGetValue(target.Id, out var studentName) == true => studentName,
            UnitKind.Student => target.Id,
            UnitKind.MainEnemy when unitDisplayNames?.TryGetValue(target.Id, out var mainEnemyName) == true => mainEnemyName,
            UnitKind.MainEnemy => "主敌人",
            UnitKind.OtherUnit when unitDisplayNames?.TryGetValue(target.Id, out var otherUnitName) == true => otherUnitName,
            UnitKind.OtherUnit => string.IsNullOrWhiteSpace(target.Id) ? "其他单位" : target.Id,
            UnitKind.AllAllies => "全体我方",
            UnitKind.AllAlliesExceptSelf => "除自身外全体我方",
            UnitKind.AllFrontAllies => "全体我方前排",
            UnitKind.AllBackAllies => "全体我方后排",
            UnitKind.AllFrontAlliesExceptSelf => "除自身外全体前排",
            _ => target.ToString()
        };
    }

    private static string CreateExLabel(SkillCast skill, IReadOnlyList<StudentExOption> options)
    {
        var index = options.ToList().FindIndex(option => option.OptionId == skill.ExOptionId);
        if (index < 0 || options.Count <= 1)
        {
            return "EX";
        }

        string[] roman = ["I", "II", "III", "IV"];
        return index < roman.Length ? $"EX {roman[index]}" : $"EX {index + 1}";
    }

    private static TimelineBarViewModel CreateDerivedBar(
        DerivedTimelineInterval interval,
        IReadOnlyDictionary<string, StudentSnapshot> studentsById,
        IReadOnlyDictionary<string, string> unitDisplayNames,
        IReadOnlySet<string> compactStudentIds,
        double durationSeconds)
    {
        var isStageMechanic = interval.SourceId.StartsWith("stage-mechanic:", StringComparison.Ordinal);
        var kindName = interval.Kind switch
        {
            DerivedIntervalKind.Buff => "Buff",
            DerivedIntervalKind.Damage => "伤害区间",
            DerivedIntervalKind.Hit => "受击",
            DerivedIntervalKind.Event => "关卡事件",
            _ => interval.Kind.ToString()
        };
        var details =
            $"{kindName}：{interval.Label}\n" +
            $"起始倒计时：{FormatCountdown(durationSeconds, interval.StartTime.TotalSeconds)}\n" +
            $"结束倒计时：{FormatCountdown(durationSeconds, interval.EndTime.TotalSeconds)}\n" +
            $"来源：{interval.SourceDisplayName}\n" +
            $"目标：{FormatUnitRef(interval.Target, studentsById, unitDisplayNames)}" +
            (string.IsNullOrWhiteSpace(interval.Note) ? string.Empty : $"\n备注：{interval.Note}");

        return new TimelineBarViewModel(
            interval.StartTime.TotalSeconds,
            interval.EndTime.TotalSeconds,
            interval.Label,
            interval.Kind switch
            {
                DerivedIntervalKind.Buff => TimelineBarKind.Buff,
                DerivedIntervalKind.Damage => TimelineBarKind.Damage,
                DerivedIntervalKind.Hit => TimelineBarKind.Hit,
                _ => TimelineBarKind.Event
            },
            details,
            SourceSkillId: interval.SourceSkillId,
            FillColor: isStageMechanic
                ? Color.FromRgb(0, 192, 192)
                : studentsById.TryGetValue(interval.SourceId, out var sourceStudent)
                    ? StudentColor(sourceStudent)
                    : null,
            TooltipIdentityKey: interval.Kind == DerivedIntervalKind.Buff
                ? $"{interval.SourceId}\u001f{interval.Label}"
                : null,
            ShowInHoverTooltip: interval.Kind != DerivedIntervalKind.Buff ||
                                !compactStudentIds.Contains(interval.SourceId),
            SourceEventId: interval.SourceEventId,
            IsStageMechanic: isStageMechanic);
    }

    private static TimelineBarViewModel[] CreateBuffBars(
        IEnumerable<DerivedTimelineInterval> intervals,
        IReadOnlyDictionary<string, StudentSnapshot> studentsById,
        IReadOnlyDictionary<string, string> unitDisplayNames,
        IReadOnlySet<string> compactStudentIds,
        double durationSeconds)
    {
        var ordered = intervals
            .OrderBy(interval => interval.SourceId, StringComparer.Ordinal)
            .ThenBy(interval => interval.Label, StringComparer.Ordinal)
            .ThenBy(interval => interval.StartTime.Value)
            .ToArray();
        var trackByKey = new Dictionary<string, int>(StringComparer.Ordinal);

        return ordered.Select(interval =>
        {
            var key = $"{interval.SourceId}\u001f{interval.Label}";
            if (!trackByKey.TryGetValue(key, out var trackIndex))
            {
                trackIndex = trackByKey.Count;
                trackByKey[key] = trackIndex;
            }

            return CreateDerivedBar(interval, studentsById, unitDisplayNames, compactStudentIds, durationSeconds) with { SubTrackIndex = trackIndex };
        }).ToArray();
    }

    private static Color StudentColor(StudentSnapshot student) =>
        Color.FromRgb(student.ColorR, student.ColorG, student.ColorB);

    private static string FormatSeconds(double seconds) => TimeDisplayFormatter.Format(seconds);

    private static string FormatCountdown(double durationSeconds, double elapsedSeconds) =>
        elapsedSeconds > durationSeconds
            ? TimeDisplayFormatter.FormatSigned(durationSeconds - elapsedSeconds)
            : TimeDisplayFormatter.Format(Math.Clamp(durationSeconds - elapsedSeconds, 0, durationSeconds));

    private static string CreateStudentTooltip(StudentSnapshot student)
    {
        var baseText =
            $"{student.DisplayName}\n" +
            $"EX：费用 {student.ExCost} · {student.ExType}\n" +
            $"EX 前摇 {FormatSeconds(student.ExPreCast.TotalSeconds)} · 持续 {FormatSeconds(student.ExDuration.TotalSeconds)}\n" +
            $"NS：{student.NormalType} · CD {FormatSeconds(student.NormalCooldown.TotalSeconds)}\n" +
            $"NS 前摇 {FormatSeconds(student.NormalPreCast.TotalSeconds)} · 持续 {FormatSeconds(student.NormalDuration.TotalSeconds)}";
        if (student.HasS2BuffDurationBonus)
        {
            baseText += $"\ns2 buff持续力：{(student.ApplyS2BuffDurationBonus ? "已应用" : "未应用")}";
        }
        var mechanicText = StudentCostMechanicInterpreter.Describe(student.MechanicsJson);
        return string.IsNullOrWhiteSpace(mechanicText) ? baseText : $"{baseText}\n{mechanicText}";
    }

    private static Bitmap? LoadIcon(string? imagePath)
    {
        if (string.IsNullOrWhiteSpace(imagePath))
        {
            return null;
        }

        string[] candidates = Path.IsPathFullyQualified(imagePath)
            ? [imagePath]
            :
            [
                Path.Combine(WorkspacePaths.Root, imagePath),
                Path.Combine(WorkspacePaths.Root, "src", imagePath)
            ];

        foreach (var path in candidates)
        {
            DiagnosticLog.Write($"TimelineViewModelFactory.LoadIcon: checking {path}");
            if (!File.Exists(path))
            {
                continue;
            }

            if (!IconCache.TryGetValue(path, out var icon))
            {
                DiagnosticLog.Write($"TimelineViewModelFactory.LoadIcon: decoding {path}");
                icon = new Bitmap(path);
                IconCache[path] = icon;
                DiagnosticLog.Write($"TimelineViewModelFactory.LoadIcon: decoded {path}");
            }

            return icon;
        }

        return null;
    }
}
