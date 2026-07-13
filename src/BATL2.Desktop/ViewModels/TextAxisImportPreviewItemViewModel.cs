using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using BATL2.Core.Domain;
using BATL2.Core.TextAxis;

namespace BATL2.Desktop.ViewModels;

public enum TextAxisImportDecisionMode
{
    Skill,
    Event,
    Ignore
}

public enum TextAxisImportTriggerMode
{
    CountdownTime,
    Cost,
    Fastest,
    AfterPrevious
}

public sealed record TextAxisImportDecisionOptionViewModel(TextAxisImportDecisionMode Mode, string Label);

public sealed record TextAxisImportTargetOptionViewModel(string Label, UnitRef? Target);

public sealed record TextAxisImportTitleOptionViewModel(
    string Label,
    bool IsEvent,
    string StudentId = "",
    string StudentName = "",
    string ExOptionId = "",
    string ExOptionLabel = "");

public sealed class TextAxisImportPreviewItemViewModel : ViewModelBase
{
    private readonly MissionPlan _plan;
    private readonly double _battleDurationSeconds;
    private readonly double _maxCost;
    private bool _isSelected;
    private TextAxisImportDecisionOptionViewModel _selectedDecision;
    private TextAxisImportTriggerMode _selectedTriggerMode;
    private string _timeInputText;
    private string _costInputText;
    private TextAxisImportTargetOptionViewModel? _selectedTargetOption;
    private TextAxisImportTitleOptionViewModel _selectedTitleOption;
    private readonly TextAxisImportTitleOptionViewModel _initialTitleOption;
    private IReadOnlyList<TextAxisImportTargetOptionViewModel> _targetOptions;
    private bool _isEditingTitle;
    private string _noteInputText;

    public TextAxisImportPreviewItemViewModel(TextAxisParsedAction action, MissionPlan plan)
    {
        _plan = plan;
        Action = action;
        _battleDurationSeconds = plan.Duration.TotalSeconds;
        _maxCost = plan.MaxCost;
        DecisionOptions = CreateDecisionOptions();
        TitleOptions = CreateTitleOptions(plan);
        _initialTitleOption = FindActionTitleOption(TitleOptions, action);
        _selectedTitleOption = _initialTitleOption;
        var onlyTargetNeedsReview = IsOnlyUnresolvedTarget(action, plan);
        _selectedDecision = action.NeedsReview && !onlyTargetNeedsReview ? DecisionOptions[2] : DecisionOptions[0];
        _isSelected = !action.NeedsReview || onlyTargetNeedsReview;
        (_selectedTriggerMode, _timeInputText, _costInputText) = CreateTriggerEditorState(action.Trigger);
        _targetOptions = CreateTargetOptions(plan, action.StudentId, action.ExOptionId);
        _selectedTargetOption = FindInitialTargetOption(_targetOptions, action, plan);
        _noteInputText = action.Note;
    }

    public TextAxisImportPreviewItemViewModel(TextAxisParsedEvent parsedEvent, MissionPlan plan)
    {
        _plan = plan;
        Event = parsedEvent;
        _battleDurationSeconds = plan.Duration.TotalSeconds;
        _maxCost = plan.MaxCost;
        DecisionOptions = CreateDecisionOptions();
        TitleOptions = CreateTitleOptions(plan);
        _initialTitleOption = TitleOptions.First(option => option.IsEvent);
        _selectedTitleOption = _initialTitleOption;
        _isSelected = !parsedEvent.NeedsReview && parsedEvent.Trigger.Kind == TextAxisTriggerKind.CountdownTime;
        _selectedDecision = DecisionOptions.First(option => option.Mode ==
            (_isSelected ? TextAxisImportDecisionMode.Event : TextAxisImportDecisionMode.Ignore));
        (_selectedTriggerMode, _timeInputText, _costInputText) = CreateTriggerEditorState(parsedEvent.Trigger);
        _targetOptions = [];
        _noteInputText = parsedEvent.Text;
    }

    public static TextAxisImportPreviewItemViewModel CreateInserted(MissionPlan plan) =>
        new(
            new TextAxisParsedEvent(
                int.MaxValue,
                int.MaxValue,
                string.Empty,
                new TextAxisTrigger(TextAxisTriggerKind.Immediate, null, "最速/auto"),
                string.Empty,
                false),
            plan)
        {
            IsSelected = true,
            IsEditingTitle = true
        };

    public TextAxisParsedAction? Action { get; }

    public TextAxisParsedEvent? Event { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (!SetProperty(ref _isSelected, value))
            {
                return;
            }

            if (!value && SelectedDecision.Mode != TextAxisImportDecisionMode.Ignore)
            {
                SelectedDecision = DecisionOptions.First(option => option.Mode == TextAxisImportDecisionMode.Ignore);
            }
            else if (value && SelectedDecision.Mode == TextAxisImportDecisionMode.Ignore)
            {
                var mode = SelectedTitleOption.IsEvent
                    ? TextAxisImportDecisionMode.Event
                    : TextAxisImportDecisionMode.Skill;
                SelectedDecision = DecisionOptions.First(option => option.Mode == mode);
            }
        }
    }

    public bool IsSkill => !SelectedTitleOption.IsEvent;

    public IReadOnlyList<TextAxisImportTitleOptionViewModel> TitleOptions { get; }

    public TextAxisImportTitleOptionViewModel SelectedTitleOption
    {
        get => _selectedTitleOption;
        set
        {
            if (value is null || !SetProperty(ref _selectedTitleOption, value))
            {
                return;
            }

            if (value.IsEvent && SelectedDecision.Mode == TextAxisImportDecisionMode.Skill)
            {
                SelectedDecision = DecisionOptions.First(option => option.Mode == TextAxisImportDecisionMode.Event);
            }
            else if (!value.IsEvent && SelectedDecision.Mode == TextAxisImportDecisionMode.Event)
            {
                SelectedDecision = DecisionOptions.First(option => option.Mode == TextAxisImportDecisionMode.Skill);
            }

            RebuildTargetOptions();
            OnPropertyChanged(nameof(MainText));
            OnPropertyChanged(nameof(IsSkill));
            OnPropertyChanged(nameof(ShowTargetEditor));
        }
    }

    public bool IsEditingTitle
    {
        get => _isEditingTitle;
        set
        {
            if (SetProperty(ref _isEditingTitle, value))
            {
                OnPropertyChanged(nameof(ShowTitleText));
            }
        }
    }

    public bool ShowTitleText => !IsEditingTitle;

    public string NoteInputText
    {
        get => _noteInputText;
        set => SetProperty(ref _noteInputText, value);
    }

    public void ToggleTitleEditor() => IsEditingTitle = !IsEditingTitle;

    public void ResetTitle()
    {
        SelectedTitleOption = _initialTitleOption;
        IsEditingTitle = false;
    }

    public IReadOnlyList<TextAxisImportDecisionOptionViewModel> DecisionOptions { get; }

    public TextAxisImportDecisionOptionViewModel SelectedDecision
    {
        get => _selectedDecision;
        set
        {
            if (value.Mode == TextAxisImportDecisionMode.Skill && SelectedTitleOption.IsEvent)
            {
                value = DecisionOptions.First(option => option.Mode == TextAxisImportDecisionMode.Event);
            }

            if (!SetProperty(ref _selectedDecision, value))
            {
                return;
            }

            if (_isSelected != (value.Mode != TextAxisImportDecisionMode.Ignore))
            {
                SetProperty(ref _isSelected, value.Mode != TextAxisImportDecisionMode.Ignore, nameof(IsSelected));
            }

            OnPropertyChanged(nameof(DecisionExplanation));
            OnPropertyChanged(nameof(ShowTriggerEditor));
            OnPropertyChanged(nameof(ShowTargetEditor));
            OnPropertyChanged(nameof(ShowNoteEditor));
            OnPropertyChanged(nameof(DecisionMode));
        }
    }

    public TextAxisImportDecisionMode DecisionMode => SelectedDecision.Mode;

    public bool ShowTriggerEditor => SelectedDecision.Mode != TextAxisImportDecisionMode.Ignore;

    public bool ShowTargetEditor => IsSkill && SelectedDecision.Mode == TextAxisImportDecisionMode.Skill;

    public bool ShowNoteEditor => SelectedDecision.Mode != TextAxisImportDecisionMode.Ignore;

    // Retained for diagnostics and existing callers; the editable controls use the fields below.
    public string TriggerText => (Action?.Trigger ?? Event?.Trigger ?? TextAxisTrigger.Unknown).ToDisplay();

    public string MainText
    {
        get
        {
            var repeat = Action is { Repeat: > 1 } action && !SelectedTitleOption.IsEvent ? $" ×{action.Repeat}" : string.Empty;
            return SelectedTitleOption.Label + repeat;
        }
    }

    public string SourceLineDisplay => string.IsNullOrWhiteSpace(SourceLine) ? string.Empty : $"-  {SourceLine}";

    public bool IsTimeTrigger
    {
        get => _selectedTriggerMode == TextAxisImportTriggerMode.CountdownTime;
        set { if (value) SelectTriggerMode(TextAxisImportTriggerMode.CountdownTime); }
    }

    public bool IsCostTrigger
    {
        get => _selectedTriggerMode == TextAxisImportTriggerMode.Cost;
        set { if (value) SelectTriggerMode(TextAxisImportTriggerMode.Cost); }
    }

    public bool IsFastestTrigger
    {
        get => _selectedTriggerMode == TextAxisImportTriggerMode.Fastest;
        set { if (value) SelectTriggerMode(TextAxisImportTriggerMode.Fastest); }
    }

    public bool IsAfterPreviousTrigger
    {
        get => _selectedTriggerMode == TextAxisImportTriggerMode.AfterPrevious;
        set { if (value) SelectTriggerMode(TextAxisImportTriggerMode.AfterPrevious); }
    }

    public string TimeInputText
    {
        get => _timeInputText;
        set => SetProperty(ref _timeInputText, value);
    }

    public string CostInputText
    {
        get => _costInputText;
        set => SetProperty(ref _costInputText, value);
    }

    public IReadOnlyList<TextAxisImportTargetOptionViewModel> TargetOptions => _targetOptions;

    public TextAxisImportTargetOptionViewModel? SelectedTargetOption
    {
        get => _selectedTargetOption;
        set => SetProperty(ref _selectedTargetOption, value);
    }

    public string ReviewText
    {
        get
        {
            if (Action is { NeedsReview: true } action)
            {
                // An unresolved EX target is harmless here: importing with the first
                // target option applies the skill's configured default target.
                if (IsOnlyUnresolvedTarget(action, _plan))
                {
                    return string.Empty;
                }

                var reasons = new List<string>();
                if (action.Confidence < 0.72)
                {
                    reasons.Add($"学生/技能匹配置信度低：{action.Confidence:0.##}");
                }

                if (action.Target.Kind == TextAxisTargetKind.Unknown)
                {
                    reasons.Add("目标无法识别");
                }

                if (action.Trigger.Kind == TextAxisTriggerKind.Unknown)
                {
                    reasons.Add("触发时间/费用不明确");
                }

                return reasons.Count == 0 ? "需确认" : "需确认：" + string.Join("；", reasons);
            }

            return Event is { NeedsReview: true }
                ? "需确认：可能是备注，也可能需要手动设为事件"
                : string.Empty;
        }
    }

    public string DecisionExplanation =>
        SelectedDecision.Mode switch
        {
            TextAxisImportDecisionMode.Skill => "会按触发条件导入为 EX/NS。",
            TextAxisImportDecisionMode.Event => "会作为关卡事件/备注导入，不消耗费用。",
            _ => "不会导入此项。"
        };

    public string SourceLine => Action?.SourceLine ?? Event?.SourceLine ?? string.Empty;

    public int LineNumber => Action?.LineNumber ?? Event?.LineNumber ?? int.MaxValue;

    public int OperationIndex => Action?.OperationIndexInLine ?? 9999;

    public int Sequence => Action?.Sequence ?? Event?.Sequence ?? int.MaxValue;

    public void CommitTriggerInputs()
    {
        if (!TimeDisplayFormatter.TryParseUserInput(TimeInputText, out var countdown))
        {
            countdown = Action?.Trigger.Kind == TextAxisTriggerKind.CountdownTime
                ? Action.Trigger.Value ?? _battleDurationSeconds
                : Event?.Trigger.Kind == TextAxisTriggerKind.CountdownTime
                    ? Event.Trigger.Value ?? _battleDurationSeconds
                    : _battleDurationSeconds;
        }

        countdown = Math.Clamp(countdown, 0, _battleDurationSeconds);
        countdown = TimeTick.FromSeconds(countdown).TotalSeconds;
        TimeInputText = TimeDisplayFormatter.Format(countdown);

        if (!double.TryParse(CostInputText, NumberStyles.Float, CultureInfo.InvariantCulture, out var cost))
        {
            cost = Action?.Trigger.Kind == TextAxisTriggerKind.Cost
                ? Action.Trigger.Value ?? _maxCost
                : Event?.Trigger.Kind == TextAxisTriggerKind.Cost
                    ? Event.Trigger.Value ?? _maxCost
                    : _maxCost;
        }

        cost = Math.Clamp(cost, -5, _maxCost);
        cost = Math.Round(cost, 1, MidpointRounding.AwayFromZero);
        CostInputText = cost.ToString("0.#", CultureInfo.InvariantCulture);
    }

    public TextAxisParsedAction CreateEditedAction()
    {
        if (SelectedTitleOption.IsEvent)
        {
            throw new InvalidOperationException("This preview item is an event.");
        }

        var original = Action;
        return new TextAxisParsedAction(
            original?.Sequence ?? int.MaxValue,
            original?.LineNumber ?? Event?.LineNumber ?? int.MaxValue,
            original?.OperationIndexInLine ?? 0,
            SourceLine,
            CreateEditedTrigger(),
            SelectedTitleOption.StudentId,
            SelectedTitleOption.StudentName,
            SkillKind.Ex,
            SelectedTitleOption.ExOptionId,
            SelectedTitleOption.ExOptionLabel,
            original?.Repeat ?? 1,
            original?.Target ?? TextAxisTarget.Default,
            NoteInputText,
            1,
            false,
            original?.IsCopiedCard);
    }

    public TextAxisParsedEvent CreateEditedEvent()
    {
        return new TextAxisParsedEvent(
            Sequence,
            LineNumber,
            SourceLine,
            CreateEditedTrigger(),
            NoteInputText,
            false);
    }

    public TextAxisTrigger CreateEditedTrigger()
    {
        CommitTriggerInputs();
        return _selectedTriggerMode switch
        {
            TextAxisImportTriggerMode.CountdownTime => new(
                TextAxisTriggerKind.CountdownTime,
                TimeDisplayFormatter.TryParseUserInput(TimeInputText, out var countdown) ? countdown : _battleDurationSeconds,
                TimeInputText),
            TextAxisImportTriggerMode.Cost => new(
                TextAxisTriggerKind.Cost,
                double.TryParse(CostInputText, NumberStyles.Float, CultureInfo.InvariantCulture, out var cost) ? cost : _maxCost,
                $"{CostInputText}c"),
            TextAxisImportTriggerMode.AfterPrevious => new(TextAxisTriggerKind.AfterPrevious, 1.0, "接上一步"),
            _ => new(TextAxisTriggerKind.Immediate, null, "最速/auto")
        };
    }

    private void SelectTriggerMode(TextAxisImportTriggerMode mode)
    {
        if (_selectedTriggerMode == mode)
        {
            return;
        }

        _selectedTriggerMode = mode;
        OnPropertyChanged(nameof(IsTimeTrigger));
        OnPropertyChanged(nameof(IsCostTrigger));
        OnPropertyChanged(nameof(IsFastestTrigger));
        OnPropertyChanged(nameof(IsAfterPreviousTrigger));
    }

    private (TextAxisImportTriggerMode Mode, string Time, string Cost) CreateTriggerEditorState(TextAxisTrigger trigger)
    {
        var mode = trigger.Kind switch
        {
            TextAxisTriggerKind.CountdownTime => TextAxisImportTriggerMode.CountdownTime,
            TextAxisTriggerKind.Cost => TextAxisImportTriggerMode.Cost,
            TextAxisTriggerKind.AfterPrevious => TextAxisImportTriggerMode.AfterPrevious,
            _ => TextAxisImportTriggerMode.Fastest
        };
        var time = TimeDisplayFormatter.Format(
            Math.Clamp(trigger.Kind == TextAxisTriggerKind.CountdownTime ? trigger.Value ?? _battleDurationSeconds : _battleDurationSeconds, 0, _battleDurationSeconds));
        var cost = Math.Clamp(trigger.Kind == TextAxisTriggerKind.Cost ? trigger.Value ?? _maxCost : _maxCost, -5, _maxCost)
            .ToString("0.#", CultureInfo.InvariantCulture);
        return (mode, time, cost);
    }

    private static IReadOnlyList<TextAxisImportTargetOptionViewModel> CreateTargetOptions(
        MissionPlan plan,
        string studentId,
        string exOptionId)
    {
        var student = plan.Students.FirstOrDefault(item => item.Id == studentId);
        var defaultTarget = student is null
            ? SkillDefaultTargetKind.Self
            : StudentSkillEffectResolver.ResolveExOption(student, exOptionId)?.DefaultTarget ?? student.ExDefaultTarget;
        var options = new List<TextAxisImportTargetOptionViewModel>
        {
            new($"技能默认（{StudentMetadataLabels.ToLabel(defaultTarget)}）", null)
        };
        options.AddRange(plan.Students.Select(item =>
            new TextAxisImportTargetOptionViewModel(item.DisplayName, UnitRef.Student(item.Id))));
        options.Add(new("主敌人", UnitRef.MainEnemy(plan.MainEnemy?.Id ?? "main-enemy")));
        options.AddRange(plan.OtherUnits.Select(unit =>
            new TextAxisImportTargetOptionViewModel(unit.DisplayName, UnitRef.OtherUnit(unit.Id))));
        options.Add(new("所有前排", UnitRef.AllFrontAllies()));
        options.Add(new("所有后排", UnitRef.AllBackAllies()));
        options.Add(new("除自身外所有学生", UnitRef.AllAlliesExceptSelf()));
        options.Add(new("除自身外所有前排", UnitRef.AllFrontAlliesExceptSelf()));
        return options;
    }

    private void RebuildTargetOptions()
    {
        if (SelectedTitleOption.IsEvent)
        {
            _targetOptions = [];
            SelectedTargetOption = null;
        }
        else
        {
            _targetOptions = CreateTargetOptionsForTitle();
            SelectedTargetOption = _targetOptions.FirstOrDefault();
        }

        OnPropertyChanged(nameof(TargetOptions));
    }

    private IReadOnlyList<TextAxisImportTargetOptionViewModel> CreateTargetOptionsForTitle()
    {
        return CreateTargetOptions(_plan, SelectedTitleOption.StudentId, SelectedTitleOption.ExOptionId);
    }

    private static IReadOnlyList<TextAxisImportDecisionOptionViewModel> CreateDecisionOptions() =>
    [
        new(TextAxisImportDecisionMode.Skill, "导入为技能"),
        new(TextAxisImportDecisionMode.Event, "作为事件/备注"),
        new(TextAxisImportDecisionMode.Ignore, "忽略")
    ];

    private static IReadOnlyList<TextAxisImportTitleOptionViewModel> CreateTitleOptions(MissionPlan plan)
    {
        var options = new List<TextAxisImportTitleOptionViewModel>();
        foreach (var student in plan.Students)
        {
            var exOptions = StudentSkillEffectResolver.GetExOptions(student);
            options.Add(new($"{student.DisplayName} EX", false, student.Id, student.DisplayName));

            options.AddRange(exOptions.Select(option => new TextAxisImportTitleOptionViewModel(
                $"{student.DisplayName} {(!string.IsNullOrWhiteSpace(option.Label) ? option.Label : "EX")}",
                false,
                student.Id,
                student.DisplayName,
                option.OptionId,
                option.Label)));
        }

        options.Add(new("关卡事件", true));
        return options;
    }

    private static TextAxisImportTitleOptionViewModel FindActionTitleOption(
        IReadOnlyList<TextAxisImportTitleOptionViewModel> options,
        TextAxisParsedAction action) =>
        options.FirstOrDefault(option =>
            !option.IsEvent &&
            option.StudentId == action.StudentId &&
            option.ExOptionId == action.ExOptionId)
        ?? new TextAxisImportTitleOptionViewModel(
            $"{action.StudentName} {action.SkillDisplay}",
            false,
            action.StudentId,
            action.StudentName,
            action.ExOptionId,
            action.ExOptionLabel);

    private static TextAxisImportTargetOptionViewModel FindInitialTargetOption(
        IReadOnlyList<TextAxisImportTargetOptionViewModel> options,
        TextAxisParsedAction action,
        MissionPlan plan)
    {
        UnitRef? target = action.Target.Kind switch
        {
            TextAxisTargetKind.Self => UnitRef.Student(action.StudentId),
            TextAxisTargetKind.Student when !string.IsNullOrWhiteSpace(action.Target.StudentId) => UnitRef.Student(action.Target.StudentId),
            TextAxisTargetKind.MainEnemy => UnitRef.MainEnemy(plan.MainEnemy?.Id ?? "main-enemy"),
            TextAxisTargetKind.AllAllies => UnitRef.AllAllies(),
            TextAxisTargetKind.AllAlliesExceptSelf => UnitRef.AllAlliesExceptSelf(),
            _ => null
        };
        return options.FirstOrDefault(option => option.Target == target) ?? options[0];
    }

    private static bool IsOnlyUnresolvedTarget(TextAxisParsedAction action, MissionPlan plan) =>
        action.SkillKind == SkillKind.Ex &&
        action.Target.Kind == TextAxisTargetKind.Unknown &&
        action.Trigger.Kind != TextAxisTriggerKind.Unknown &&
        plan.Students.Any(student => student.Id == action.StudentId);
}
