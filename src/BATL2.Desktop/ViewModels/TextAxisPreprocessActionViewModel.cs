using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using BATL2.Core.Domain;
using BATL2.Core.TextAxis;

namespace BATL2.Desktop.ViewModels;

public sealed record TextAxisPreprocessStudentOption(string Id, string Label)
{
    public override string ToString() => Label;
}

public sealed record TextAxisPreprocessExOption(string Id, string Label)
{
    public override string ToString() => Label;
}

public sealed record TextAxisPreprocessTargetOption(string Type, string StudentId, string Label)
{
    public override string ToString() => Label;
}

public sealed record TextAxisPreprocessHint(
    int LineNumber,
    int OperationIndex,
    string SourceLine,
    string Trigger,
    string StudentId,
    string ExOption,
    string TargetType,
    string TargetStudentId,
    int Repeat);

public sealed class TextAxisPreprocessActionViewModel : ViewModelBase
{
    private readonly MissionPlan _plan;
    private TextAxisPreprocessStudentOption _selectedStudent;
    private TextAxisPreprocessExOption _selectedExOption;
    private TextAxisPreprocessTargetOption _selectedTarget;

    public TextAxisPreprocessActionViewModel(TextAxisParsedAction action, MissionPlan plan)
    {
        Action = action;
        _plan = plan;
        StudentOptions = plan.Students
            .Select(student => new TextAxisPreprocessStudentOption(student.Id, student.DisplayName))
            .ToArray();
        TargetOptions = BuildTargetOptions(plan).ToArray();
        _selectedStudent = StudentOptions.FirstOrDefault(option => option.Id == action.StudentId)
            ?? StudentOptions.FirstOrDefault()
            ?? new TextAxisPreprocessStudentOption(string.Empty, "无学生");
        RebuildExOptions(action.ExOptionId);
        _selectedExOption = ExOptions.FirstOrDefault(option => option.Id == action.ExOptionId)
            ?? ExOptions.FirstOrDefault()
            ?? new TextAxisPreprocessExOption(string.Empty, "EX");
        _selectedTarget = ResolveInitialTarget(action.Target);
    }

    public TextAxisParsedAction Action { get; }

    public IReadOnlyList<TextAxisPreprocessStudentOption> StudentOptions { get; }

    public ObservableCollection<TextAxisPreprocessExOption> ExOptions { get; } = [];

    public IReadOnlyList<TextAxisPreprocessTargetOption> TargetOptions { get; }

    public TextAxisPreprocessStudentOption SelectedStudent
    {
        get => _selectedStudent;
        set
        {
            if (SetProperty(ref _selectedStudent, value))
            {
                RebuildExOptions(string.Empty);
                OnPropertyChanged(nameof(Summary));
            }
        }
    }

    public TextAxisPreprocessExOption SelectedExOption
    {
        get => _selectedExOption;
        set
        {
            if (SetProperty(ref _selectedExOption, value))
            {
                OnPropertyChanged(nameof(Summary));
            }
        }
    }

    public TextAxisPreprocessTargetOption SelectedTarget
    {
        get => _selectedTarget;
        set
        {
            if (SetProperty(ref _selectedTarget, value))
            {
                OnPropertyChanged(nameof(Summary));
            }
        }
    }

    public string SourceLine => Action.SourceLine;

    public string TriggerText => Action.Trigger.ToDisplay();

    public string OriginalGuess
    {
        get
        {
            var repeat = Action.Repeat > 1 ? $" ×{Action.Repeat}" : string.Empty;
            return $"{Action.StudentName} {Action.SkillDisplay}{repeat}";
        }
    }

    public string Summary => $"{TriggerText}：{SelectedStudent.Label} / {SelectedExOption.Label} / {SelectedTarget.Label}";

    public TextAxisPreprocessHint ToHint() =>
        new(
            Action.LineNumber,
            Action.OperationIndexInLine,
            Action.SourceLine,
            Action.Trigger.ToDisplay(),
            SelectedStudent.Id,
            SelectedExOption.Id,
            SelectedTarget.Type,
            SelectedTarget.StudentId,
            Action.Repeat);

    private void RebuildExOptions(string preferredId)
    {
        ExOptions.Clear();
        if (_plan.Students.FirstOrDefault(student => student.Id == SelectedStudent.Id) is { } student &&
            StudentSkillEffectResolver.GetExOptions(student) is { Count: > 1 } options)
        {
            foreach (var option in options)
            {
                ExOptions.Add(new TextAxisPreprocessExOption(
                    option.OptionId,
                    string.IsNullOrWhiteSpace(option.Label) ? option.OptionId : option.Label));
            }
        }
        else
        {
            ExOptions.Add(new TextAxisPreprocessExOption(string.Empty, "EX"));
        }

        SelectedExOption = ExOptions.FirstOrDefault(option => option.Id == preferredId)
            ?? ExOptions.FirstOrDefault()
            ?? new TextAxisPreprocessExOption(string.Empty, "EX");
    }

    private TextAxisPreprocessTargetOption ResolveInitialTarget(TextAxisTarget target)
    {
        var type = target.Kind switch
        {
            TextAxisTargetKind.Self => "self",
            TextAxisTargetKind.MainEnemy => "main_enemy",
            TextAxisTargetKind.AllAllies => "all_allies",
            TextAxisTargetKind.AllAlliesExceptSelf => "all_allies_except_self",
            TextAxisTargetKind.Student => "student",
            _ => "default"
        };
        return TargetOptions.FirstOrDefault(option =>
                option.Type == type &&
                (type != "student" || option.StudentId == target.StudentId)) ??
            TargetOptions.First();
    }

    private static IEnumerable<TextAxisPreprocessTargetOption> BuildTargetOptions(MissionPlan plan)
    {
        yield return new TextAxisPreprocessTargetOption("default", string.Empty, "默认目标");
        yield return new TextAxisPreprocessTargetOption("self", string.Empty, "自身");
        yield return new TextAxisPreprocessTargetOption("main_enemy", string.Empty, "主敌人");
        yield return new TextAxisPreprocessTargetOption("all_allies", string.Empty, "全体我方");
        yield return new TextAxisPreprocessTargetOption("all_allies_except_self", string.Empty, "除自身外全体我方");
        foreach (var student in plan.Students)
        {
            yield return new TextAxisPreprocessTargetOption("student", student.Id, student.DisplayName);
        }
    }
}
