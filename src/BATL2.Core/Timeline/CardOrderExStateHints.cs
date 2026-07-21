using BATL2.Core.Domain;

namespace BATL2.Core.Timeline;

public sealed record CardOrderExStateContext(
    MissionPlan Plan,
    SkillCast Skill,
    StudentSnapshot Student,
    int StepIndex,
    CardOrderCardKind CardKind = CardOrderCardKind.Regular,
    CopiedCard? CopiedCard = null,
    bool IsOriginalCardInHand = false,
    bool IsOriginalCardInDeck = false);

public enum CardOrderCardKind
{
    Regular,
    Copied
}

public sealed record CardOrderExStateHint(
    string Text = "",
    bool IsWarning = false,
    string ExpectedExOptionId = "",
    CardOrderCardFlowBehavior CardFlowBehavior = CardOrderCardFlowBehavior.NormalCycle,
    string CopiedTargetStudentId = "",
    string RequestedReturnStudentId = "")
{
    public bool HasText => !string.IsNullOrWhiteSpace(Text);
}

public enum CardOrderCardFlowBehavior
{
    NormalCycle,
    ReturnToSameHandSlot,
    TransformToCopiedCardAfterPreCast
}

public sealed record CardOrderExResolution(
    bool ReturnRequested = false,
    bool ReturnSucceeded = false);

public interface ICardOrderExStateHintProvider
{
    CardOrderExStateHint BeforeEx(CardOrderExStateContext context);

    void AfterEx(CardOrderExStateContext context, CardOrderExResolution resolution);
}

public sealed class DefaultCardOrderExStateHintProvider : ICardOrderExStateHintProvider
{
    private const string AliceArmed = "alicearmed";
    private const string NeroUniform = "nerouniform";
    private const string HinaDress = "hinadress";
    private const string HanakoSwimsuit = "hanakoswimsuit";
    private const string Rio = "rio";
    private const string KisakiSwimsuit = "kisakiswimsuit";

    private readonly Dictionary<string, int> _aliceCharges = new(StringComparer.Ordinal);
    private readonly Dictionary<string, NeroUniformState> _neroStates = new(StringComparer.Ordinal);
    private readonly Dictionary<string, HinaDressState> _hinaStates = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _hanakoEnergies = new(StringComparer.Ordinal);
    private readonly Dictionary<string, bool> _hanakoWillConsumeEnergy = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _kisakiSwimsuitEx2Remaining = new(StringComparer.Ordinal);
    private readonly Dictionary<string, double> _animationReadySeconds = new(StringComparer.Ordinal);

    public CardOrderExStateHint BeforeEx(CardOrderExStateContext context)
    {
        var options = StudentSkillEffectResolver.GetExOptions(context.Student);
        var ruleSet = StudentMechanicRuleRouter.Route(context.Student.MechanicsJson);
        var mechanics = ruleSet.ExCardOrderCharacters
            .Select(NormalizeMechanicName)
            .Where(item => item.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        var hasImplementedMechanic = mechanics.Any(IsImplementedMechanic);
        var parts = new List<string>();
        var isWarning = false;
        var expectedExOptionId = string.Empty;
        var cardFlowBehavior = CardOrderCardFlowBehavior.NormalCycle;
        var copiedTargetStudentId = string.Empty;
        var requestedReturnStudentId = string.Empty;
        if (_animationReadySeconds.TryGetValue(context.Student.Id, out var readySeconds) &&
            context.Skill.CastTime.TotalSeconds < readySeconds)
        {
            parts.Add($"技能动画未结束，约 {readySeconds - context.Skill.CastTime.TotalSeconds:0.###}s 后可再次使用。");
            isWarning = true;
        }

        if (options.Count > 1 && !hasImplementedMechanic)
        {
            var actual = StudentSkillEffectResolver.ResolveExOption(context.Student, context.Skill.ExOptionId);
            parts.Add(actual is null
                ? "本次 EX 类型未能识别。"
                : $"本次 {DisplayExOption(actual)}。");
        }

        if (mechanics.Length > 0)
        {
            foreach (var mechanic in mechanics)
            {
                var mechanicHint = mechanic switch
                {
                    AliceArmed => BeforeAliceArmed(context, options),
                    NeroUniform => BeforeNeroUniform(context, options),
                    HinaDress => BeforeHinaDress(context, options),
                    HanakoSwimsuit => BeforeHanakoSwimsuit(context),
                    Rio => BeforeRio(context),
                    KisakiSwimsuit => BeforeKisakiSwimsuit(context, options),
                    _ => new CardOrderExStateHint("牌序特殊机制接口已接入；具体状态规则尚未实现。")
                };

                if (mechanicHint.HasText)
                {
                    parts.Add(mechanicHint.Text);
                }
                isWarning |= mechanicHint.IsWarning;
                if (!string.IsNullOrWhiteSpace(mechanicHint.ExpectedExOptionId))
                {
                    expectedExOptionId = mechanicHint.ExpectedExOptionId;
                }
                if (mechanicHint.CardFlowBehavior == CardOrderCardFlowBehavior.ReturnToSameHandSlot)
                {
                    cardFlowBehavior = CardOrderCardFlowBehavior.ReturnToSameHandSlot;
                }
                else if (mechanicHint.CardFlowBehavior == CardOrderCardFlowBehavior.TransformToCopiedCardAfterPreCast)
                {
                    cardFlowBehavior = CardOrderCardFlowBehavior.TransformToCopiedCardAfterPreCast;
                }

                if (!string.IsNullOrWhiteSpace(mechanicHint.CopiedTargetStudentId))
                {
                    copiedTargetStudentId = mechanicHint.CopiedTargetStudentId;
                }
                if (!string.IsNullOrWhiteSpace(mechanicHint.RequestedReturnStudentId))
                {
                    requestedReturnStudentId = mechanicHint.RequestedReturnStudentId;
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(ruleSet.Error))
        {
            parts.Add(ruleSet.Error);
            isWarning = true;
        }

        return parts.Count == 0
            ? new CardOrderExStateHint()
            : new CardOrderExStateHint(
                string.Join(" ", parts),
                isWarning,
                expectedExOptionId,
                cardFlowBehavior,
                copiedTargetStudentId,
                requestedReturnStudentId);
    }

    public void AfterEx(CardOrderExStateContext context, CardOrderExResolution resolution)
    {
        UpdateAnimationLock(context);

        var ruleSet = StudentMechanicRuleRouter.Route(context.Student.MechanicsJson);
        var mechanics = ruleSet.ExCardOrderCharacters
            .Select(NormalizeMechanicName)
            .Where(item => item.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        foreach (var mechanic in mechanics)
        {
            switch (mechanic)
            {
                case AliceArmed:
                    AfterAliceArmed(context);
                    break;
                case NeroUniform:
                    AfterNeroUniform(context);
                    break;
                case HinaDress:
                    AfterHinaDress(context);
                    break;
                case HanakoSwimsuit:
                    AfterHanakoSwimsuitSelf(context, resolution);
                    break;
                case KisakiSwimsuit:
                    AfterKisakiSwimsuit(context);
                    break;
            }
        }

        AfterAnyExForHanako(context);
    }

    private void UpdateAnimationLock(CardOrderExStateContext context)
    {
        var option = StudentSkillEffectResolver.ResolveExOption(context.Student, context.Skill.ExOptionId);
        if (option is null || option.RecoverySeconds <= 0)
        {
            return;
        }

        _animationReadySeconds[context.Student.Id] =
            context.Skill.CastTime.TotalSeconds +
            Math.Max(0, option.RecoverySeconds);
    }

    private static string DisplayExOption(StudentExOption option) =>
        string.IsNullOrWhiteSpace(option.Label)
            ? option.OptionId
            : $"{option.OptionId}/{option.Label}";

    private static bool IsImplementedMechanic(string mechanic) =>
        mechanic is AliceArmed or NeroUniform or HinaDress or HanakoSwimsuit or Rio or KisakiSwimsuit;

    private CardOrderExStateHint BeforeAliceArmed(
        CardOrderExStateContext context,
        IReadOnlyList<StudentExOption> options)
    {
        var exIndex = ResolveExIndex(options, context.Skill.ExOptionId);
        var charges = _aliceCharges.GetValueOrDefault(context.Student.Id);
        if (exIndex == 2)
        {
            var projectedCharges = Math.Min(2, charges + 1);
            var isFull = projectedCharges >= 2;
            var copiedReturnText = context.CardKind == CardOrderCardKind.Copied
                ? " 并尝试让原牌回手。"
                : string.Empty;
            return new CardOrderExStateHint(
                $"本次 EX II 充能，进度 {projectedCharges}/2。" +
                (isFull ? " 无法继续充能。" : string.Empty) +
                copiedReturnText,
                charges >= 2,
                charges >= 2 ? ExOptionId(options, 1) : string.Empty,
                context.CardKind == CardOrderCardKind.Regular
                    ? CardOrderCardFlowBehavior.ReturnToSameHandSlot
                    : CardOrderCardFlowBehavior.NormalCycle,
                RequestedReturnStudentId: context.CardKind == CardOrderCardKind.Copied
                    ? context.Student.Id
                    : string.Empty);
        }

        if (exIndex == 1)
        {
            return new CardOrderExStateHint(
                $"{charges}/2 充能攻击，之后充能归 0。",
                false,
                string.Empty,
                CardOrderCardFlowBehavior.NormalCycle);
        }

        return new CardOrderExStateHint(
            "本次 EX 类型未能识别。",
            true,
            charges >= 2 ? ExOptionId(options, 1) : string.Empty,
            CardOrderCardFlowBehavior.NormalCycle);
    }

    private void AfterAliceArmed(CardOrderExStateContext context)
    {
        var options = StudentSkillEffectResolver.GetExOptions(context.Student);
        var exIndex = ResolveExIndex(options, context.Skill.ExOptionId);
        if (exIndex == 2)
        {
            _aliceCharges[context.Student.Id] = Math.Min(2, _aliceCharges.GetValueOrDefault(context.Student.Id) + 1);
        }
        else if (exIndex == 1)
        {
            _aliceCharges[context.Student.Id] = 0;
        }
    }

    private CardOrderExStateHint BeforeNeroUniform(
        CardOrderExStateContext context,
        IReadOnlyList<StudentExOption> options)
    {
        var state = _neroStates.GetValueOrDefault(context.Student.Id) ?? new NeroUniformState();
        var elapsed = context.Skill.CastTime.TotalSeconds;
        if (state.Ex2UntilSeconds <= elapsed)
        {
            state = new NeroUniformState();
        }

        var expectedIndex = state.Ex2UntilSeconds > elapsed ? 2 : 1;
        var actualIndex = ResolveExIndex(options, context.Skill.ExOptionId);
        var isWarning = actualIndex > 0 && actualIndex != expectedIndex;
        var option = ResolveOptionByIndex(options, actualIndex);
        var start = elapsed + Math.Max(0, option?.PreCastSeconds ?? context.Student.ExPreCast.TotalSeconds);
        var duration = option?.DurationSeconds > 0 ? option.DurationSeconds : 70;
        var text = actualIndex switch
        {
            1 when context.CardKind == CardOrderCardKind.Copied =>
                $"本次 EX I 尝试让原牌回手；前摇结束后切换为 EX II（至 {start + duration:0.###}s）。",
            1 => $"本次 EX I 回手；前摇结束后切换为 EX II（至 {start + duration:0.###}s）。",
            2 => "本次 EX II，之后恢复 EX I 并进入普通循环。",
            _ => "本次 EX 类型未能识别。"
        };
        return new CardOrderExStateHint(
            text,
            isWarning,
            ExOptionId(options, expectedIndex),
            actualIndex == 1 && context.CardKind == CardOrderCardKind.Regular
                ? CardOrderCardFlowBehavior.ReturnToSameHandSlot
                : CardOrderCardFlowBehavior.NormalCycle,
            RequestedReturnStudentId: actualIndex == 1 && context.CardKind == CardOrderCardKind.Copied
                ? context.Student.Id
                : string.Empty);
    }

    private void AfterNeroUniform(CardOrderExStateContext context)
    {
        var options = StudentSkillEffectResolver.GetExOptions(context.Student);
        if (ResolveExIndex(options, context.Skill.ExOptionId) != 1)
        {
            return;
        }

        var option = ResolveOptionByIndex(options, 1);
        var start = context.Skill.CastTime.TotalSeconds + Math.Max(0, option?.PreCastSeconds ?? context.Student.ExPreCast.TotalSeconds);
        var duration = option?.DurationSeconds > 0 ? option.DurationSeconds : 70;
        _neroStates[context.Student.Id] = new NeroUniformState(start + duration);
    }

    private CardOrderExStateHint BeforeHinaDress(
        CardOrderExStateContext context,
        IReadOnlyList<StudentExOption> options)
    {
        var state = _hinaStates.GetValueOrDefault(context.Student.Id) ?? new HinaDressState();
        var elapsed = context.Skill.CastTime.TotalSeconds;
        if (state.ExpectedIndex is < 2 or > 4 || state.UntilSeconds <= elapsed)
        {
            state = new HinaDressState(1, 0);
        }

        var expectedIndex = Math.Clamp(state.ExpectedIndex, 1, 4);
        var actualIndex = ResolveExIndex(options, context.Skill.ExOptionId);
        var isWarning = actualIndex > 0 && actualIndex != expectedIndex;
        var option = ResolveOptionByIndex(options, actualIndex);
        var start = elapsed + Math.Max(0, option?.PreCastSeconds ?? context.Student.ExPreCast.TotalSeconds);
        var duration = option?.DurationSeconds > 0 ? option.DurationSeconds : 10;
        var text = actualIndex switch
        {
            >= 1 and <= 3 when context.CardKind == CardOrderCardKind.Copied =>
                $"本次 EX {Roman(actualIndex)} 尝试让原牌回手；前摇结束后切换为 EX {Roman(actualIndex + 1)}（至 {start + duration:0.###}s）。",
            >= 1 and <= 3 =>
                $"本次 EX {Roman(actualIndex)} 回手；前摇结束后切换为 EX {Roman(actualIndex + 1)}（至 {start + duration:0.###}s）。",
            4 => "本次 EX IV，之后恢复 EX I 并进入普通循环。",
            _ => "本次 EX 类型未能识别。"
        };
        return new CardOrderExStateHint(
            text,
            isWarning,
            ExOptionId(options, expectedIndex),
            actualIndex is >= 1 and <= 3 && context.CardKind == CardOrderCardKind.Regular
                ? CardOrderCardFlowBehavior.ReturnToSameHandSlot
                : CardOrderCardFlowBehavior.NormalCycle,
            RequestedReturnStudentId: actualIndex is >= 1 and <= 3 &&
                                      context.CardKind == CardOrderCardKind.Copied
                ? context.Student.Id
                : string.Empty);
    }

    private void AfterHinaDress(CardOrderExStateContext context)
    {
        var options = StudentSkillEffectResolver.GetExOptions(context.Student);
        var exIndex = ResolveExIndex(options, context.Skill.ExOptionId);
        if (exIndex is >= 1 and <= 3)
        {
            var option = ResolveOptionByIndex(options, exIndex);
            var start = context.Skill.CastTime.TotalSeconds + Math.Max(0, option?.PreCastSeconds ?? context.Student.ExPreCast.TotalSeconds);
            var duration = option?.DurationSeconds > 0 ? option.DurationSeconds : 10;
            _hinaStates[context.Student.Id] = new HinaDressState(exIndex + 1, start + duration);
        }
        else if (exIndex == 4)
        {
            _hinaStates[context.Student.Id] = new HinaDressState(1, 0);
        }
    }

    private CardOrderExStateHint BeforeHanakoSwimsuit(CardOrderExStateContext context)
    {
        var energy = _hanakoEnergies.GetValueOrDefault(context.Student.Id);
        var hasEnoughEnergy = energy >= 100;
        var willReturn = hasEnoughEnergy &&
                         (context.CardKind == CardOrderCardKind.Regular ||
                          (!context.IsOriginalCardInHand && context.IsOriginalCardInDeck));
        var remainingEnergy = willReturn ? Math.Max(0, energy - 100) : energy;
        _hanakoWillConsumeEnergy[context.Student.Id] = willReturn;
        return new CardOrderExStateHint(
            willReturn
                ? $"触发连发，剩余能量 {remainingEnergy}%。"
                : $"不触发连发，剩余能量 {remainingEnergy}%。",
            false,
            string.Empty,
            willReturn && context.CardKind == CardOrderCardKind.Regular
                ? CardOrderCardFlowBehavior.ReturnToSameHandSlot
                : CardOrderCardFlowBehavior.NormalCycle,
            RequestedReturnStudentId: hasEnoughEnergy && context.CardKind == CardOrderCardKind.Copied
                ? context.Student.Id
                : string.Empty);
    }

    private static CardOrderExStateHint BeforeRio(CardOrderExStateContext context)
    {
        if (context.CardKind == CardOrderCardKind.Copied)
        {
            return new CardOrderExStateHint(
                "超链接牌与莉音复制机制的嵌套交互尚未配置。",
                true);
        }

        var target = context.Skill.EffectTargets is { Count: > 0 }
            ? context.Skill.EffectTargets[0]
            : context.Skill.Target;
        if (target.Kind != UnitKind.Student ||
            string.Equals(target.Id, context.Student.Id, StringComparison.Ordinal) ||
            context.Plan.Students.All(student => !string.Equals(student.Id, target.Id, StringComparison.Ordinal)))
        {
            return new CardOrderExStateHint("未识别到可复制的学生目标。", true);
        }

        var targetStudent = context.Plan.Students.First(student =>
            string.Equals(student.Id, target.Id, StringComparison.Ordinal));
        return new CardOrderExStateHint(
            $"复制{targetStudent.DisplayName}EX",
            false,
            string.Empty,
            CardOrderCardFlowBehavior.TransformToCopiedCardAfterPreCast,
            targetStudent.Id);
    }

    private CardOrderExStateHint BeforeKisakiSwimsuit(
        CardOrderExStateContext context,
        IReadOnlyList<StudentExOption> options)
    {
        var remaining = _kisakiSwimsuitEx2Remaining.GetValueOrDefault(context.Student.Id);
        var expectedIndex = remaining > 0 ? 2 : 1;
        var actualIndex = ResolveExIndex(options, context.Skill.ExOptionId);
        var isWarning = actualIndex > 0 && actualIndex != expectedIndex;
        var text = actualIndex switch
        {
            1 => "本次 EX I，之后两次 EX 应为 EX II。",
            2 when remaining > 1 => $"本次 EX II，之后还剩 {remaining - 1}/2 次 EX II。",
            2 when remaining == 1 => "本次 EX II，之后恢复 EX I。",
            2 => "本次 EX II，但当前通常应使用 EX I。",
            _ => "本次 EX 类型未能识别。"
        };

        return new CardOrderExStateHint(
            text,
            isWarning,
            ExOptionId(options, expectedIndex),
            CardOrderCardFlowBehavior.NormalCycle);
    }

    private void AfterKisakiSwimsuit(CardOrderExStateContext context)
    {
        var options = StudentSkillEffectResolver.GetExOptions(context.Student);
        var exIndex = ResolveExIndex(options, context.Skill.ExOptionId);
        if (exIndex == 1)
        {
            _kisakiSwimsuitEx2Remaining[context.Student.Id] = 2;
        }
        else if (exIndex == 2)
        {
            var remaining = _kisakiSwimsuitEx2Remaining.GetValueOrDefault(context.Student.Id);
            _kisakiSwimsuitEx2Remaining[context.Student.Id] = Math.Max(0, remaining - 1);
        }
    }

    private void AfterHanakoSwimsuitSelf(
        CardOrderExStateContext context,
        CardOrderExResolution resolution)
    {
        var shouldConsume = _hanakoWillConsumeEnergy.GetValueOrDefault(context.Student.Id);
        if (shouldConsume &&
            (context.CardKind == CardOrderCardKind.Regular || resolution.ReturnSucceeded))
        {
            _hanakoEnergies[context.Student.Id] = Math.Max(0, _hanakoEnergies.GetValueOrDefault(context.Student.Id) - 100);
        }
    }

    private void AfterAnyExForHanako(CardOrderExStateContext context)
    {
        foreach (var student in context.Plan.Students)
        {
            if (string.Equals(student.Id, context.Student.Id, StringComparison.Ordinal))
            {
                continue;
            }

            var ruleSet = StudentMechanicRuleRouter.Route(student.MechanicsJson);
            if (!ruleSet.ExCardOrderCharacters
                    .Select(NormalizeMechanicName)
                    .Contains(HanakoSwimsuit, StringComparer.Ordinal))
            {
                continue;
            }

            _hanakoEnergies[student.Id] = Math.Min(200, _hanakoEnergies.GetValueOrDefault(student.Id) + 40);
        }
    }

    private static string NormalizeMechanicName(string value)
    {
        var normalized = new string((value ?? string.Empty)
            .Where(char.IsLetterOrDigit)
            .Select(char.ToLowerInvariant)
            .ToArray());
        return normalized switch
        {
            "alicearmed" or "armedalice" or "alicearmedexample" or "爱丽丝武装" or "机爱" => AliceArmed,
            "nerouniform" or "uniformnero" or "尼禄制服" => NeroUniform,
            "hinadress" or "dresshina" or "日奈礼服" or "礼奈" => HinaDress,
            "hanakoswimsuit" or "swimsuithanako" or "花子泳装" or "水花" => HanakoSwimsuit,
            "rio" or "莉音" => Rio,
            "kisakiswimsuit" or "swimsuitkisaki" or "妃咲泳装" or "水妃" => KisakiSwimsuit,
            _ => normalized
        };
    }

    private static int ResolveExIndex(IReadOnlyList<StudentExOption> options, string optionId)
    {
        if (options.Count == 0)
        {
            return 1;
        }

        if (string.IsNullOrWhiteSpace(optionId))
        {
            return options.Count == 1 ? 1 : 0;
        }

        for (var index = 0; index < options.Count; index++)
        {
            if (string.Equals(options[index].OptionId, optionId, StringComparison.Ordinal))
            {
                return index + 1;
            }
        }

        var digits = new string(optionId.Where(char.IsDigit).ToArray());
        return int.TryParse(digits, out var number) && number >= 1 ? number : 0;
    }

    private static StudentExOption? ResolveOptionByIndex(IReadOnlyList<StudentExOption> options, int index) =>
        index >= 1 && index <= options.Count ? options[index - 1] : null;

    private static string ExOptionId(IReadOnlyList<StudentExOption> options, int index) =>
        ResolveOptionByIndex(options, index)?.OptionId ?? $"ex{index}";

    private static string Roman(int index) => index switch
    {
        1 => "I",
        2 => "II",
        3 => "III",
        4 => "IV",
        _ => index.ToString()
    };

    private sealed record NeroUniformState(double Ex2UntilSeconds = 0);

    private sealed record HinaDressState(int ExpectedIndex = 1, double UntilSeconds = 0);
}
