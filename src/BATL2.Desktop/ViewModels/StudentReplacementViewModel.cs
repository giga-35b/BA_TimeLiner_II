using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using BATL2.Core.Domain;

namespace BATL2.Desktop.ViewModels;

public sealed class StudentReplacementViewModel : ViewModelBase
{
    private StudentSelectionItemViewModel? _selectedCurrentStudent;
    private StudentSelectionItemViewModel? _selectedReplacementStudent;
    private bool _applyS2BuffDurationBonus;

    public StudentReplacementViewModel(
        string workspaceRoot,
        IEnumerable<StudentSnapshot> currentStudents,
        Action<string>? notify = null)
    {
        foreach (var student in currentStudents)
        {
            CurrentStudents.Add(new StudentSelectionItemViewModel(student, workspaceRoot));
        }

        var library = new StudentSelectionViewModel(workspaceRoot, [], notify);
        foreach (var item in library.AvailableStudents)
        {
            AvailableStudents.Add(item);
        }
    }

    public ObservableCollection<StudentSelectionItemViewModel> CurrentStudents { get; } = [];

    public ObservableCollection<StudentSelectionItemViewModel> AvailableStudents { get; } = [];

    public StudentSelectionItemViewModel? SelectedCurrentStudent
    {
        get => _selectedCurrentStudent;
        set
        {
            if (SetProperty(ref _selectedCurrentStudent, value))
            {
                OnPropertyChanged(nameof(CanApply));
                OnPropertyChanged(nameof(ValidationMessage));
            }
        }
    }

    public StudentSelectionItemViewModel? SelectedReplacementStudent
    {
        get => _selectedReplacementStudent;
        set
        {
            if (SetProperty(ref _selectedReplacementStudent, value))
            {
                ApplyS2BuffDurationBonus = false;
                OnPropertyChanged(nameof(CanApply));
                OnPropertyChanged(nameof(ValidationMessage));
                OnPropertyChanged(nameof(ShowS2BuffOption));
            }
        }
    }

    public bool ShowS2BuffOption => SelectedReplacementStudent?.Student.HasS2BuffDurationBonus == true;

    public bool ApplyS2BuffDurationBonus
    {
        get => _applyS2BuffDurationBonus;
        set => SetProperty(ref _applyS2BuffDurationBonus, value);
    }

    public StudentSnapshot? CreateReplacementSnapshot()
    {
        var student = SelectedReplacementStudent?.Student;
        return student is null
            ? null
            : student with
        {
            ApplyS2BuffDurationBonus = student.HasS2BuffDurationBonus && ApplyS2BuffDurationBonus
        };
    }

    public bool CanApply =>
        SelectedCurrentStudent is not null &&
        SelectedReplacementStudent is not null &&
        (SelectedCurrentStudent.Student.Id == SelectedReplacementStudent.Student.Id ||
         CurrentStudents.All(item => item.Student.Id != SelectedReplacementStudent.Student.Id));

    public string ValidationMessage =>
        SelectedCurrentStudent is null || SelectedReplacementStudent is null
            ? "请分别选择要替换的学生和新学生。"
            : CanApply
                ? $"{SelectedCurrentStudent.DisplayName} → {SelectedReplacementStudent.DisplayName}"
                : "新学生已经在当前作战计划中，不能产生重复学生。";
}
