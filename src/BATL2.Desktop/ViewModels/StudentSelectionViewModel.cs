using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using BATL2.Core.Domain;
using BATL2.Core.Import;

namespace BATL2.Desktop.ViewModels;

public sealed class StudentSelectionViewModel : ViewModelBase
{
    private const string All = "全部";
    private readonly string _workspaceRoot;
    private readonly Action<string>? _notify;
    private readonly List<StudentSelectionItemViewModel> _allStudents = [];
    private string _statusMessage = string.Empty;
    private string _searchText = string.Empty;
    private string _selectedAttackType = All;
    private string _selectedPosition = All;
    private string _selectedRole = All;

    public StudentSelectionViewModel(
        string workspaceRoot,
        IEnumerable<StudentSnapshot> selectedStudents,
        Action<string>? notify = null,
        bool singleSelectionMode = false)
    {
        _workspaceRoot = workspaceRoot;
        _notify = notify;
        IsSingleSelectionMode = singleSelectionMode;
        LoadStudentLibrary();

        foreach (var student in selectedStudents)
        {
            SelectedStudents.Add(new StudentSelectionItemViewModel(student, workspaceRoot));
        }
    }

    public ObservableCollection<StudentSelectionItemViewModel> AvailableStudents { get; } = [];

    public ObservableCollection<StudentSelectionItemViewModel> SelectedStudents { get; } = [];

    public IReadOnlyList<string> AttackTypeOptions { get; } =
        [All, "爆发", "贯通", "分解", "神秘", "振动", "其他"];

    public IReadOnlyList<string> PositionOptions { get; } = [All, "前排", "后排"];

    public IReadOnlyList<string> RoleOptions { get; } = [All, "主c", "t", "奶", "拐", "其他"];

    public bool IsSingleSelectionMode { get; }

    public int LibraryColumnSpan => IsSingleSelectionMode ? 2 : 1;

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value ?? string.Empty))
            {
                RefreshAvailableStudents();
            }
        }
    }

    public string SelectedAttackType
    {
        get => _selectedAttackType;
        set
        {
            if (SetProperty(ref _selectedAttackType, value ?? All))
            {
                RefreshAvailableStudents();
            }
        }
    }

    public string SelectedPosition
    {
        get => _selectedPosition;
        set
        {
            if (SetProperty(ref _selectedPosition, value ?? All))
            {
                RefreshAvailableStudents();
            }
        }
    }

    public string SelectedRole
    {
        get => _selectedRole;
        set
        {
            if (SetProperty(ref _selectedRole, value ?? All))
            {
                RefreshAvailableStudents();
            }
        }
    }

    public string StatusMessage
    {
        get => _statusMessage;
        private set
        {
            if (SetProperty(ref _statusMessage, value) && !string.IsNullOrWhiteSpace(value))
            {
                _notify?.Invoke(value);
            }
        }
    }

    public IReadOnlyList<StudentSnapshot> SelectedSnapshots =>
        SelectedStudents.Select(item => item.ToSelectedSnapshot()).ToArray();

    public void Add(StudentSelectionItemViewModel item)
    {
        if (IsSingleSelectionMode)
        {
            SelectedStudents.Clear();
            SelectedStudents.Add(new StudentSelectionItemViewModel(item.Student, _workspaceRoot, item.SourcePath));
            StatusMessage = $"已选择 {item.DisplayName}";
            return;
        }

        if (SelectedStudents.Any(selected => selected.Student.Id == item.Student.Id))
        {
            StatusMessage = $"{item.DisplayName} 已在选择列表中";
            return;
        }

        SelectedStudents.Add(new StudentSelectionItemViewModel(item.Student, _workspaceRoot, item.SourcePath));
        StatusMessage = $"已添加 {item.DisplayName}";
    }

    public void Remove(StudentSelectionItemViewModel item)
    {
        if (SelectedStudents.Remove(item))
        {
            StatusMessage = $"已移除 {item.DisplayName}";
        }
    }

    public void MoveSelected(StudentSelectionItemViewModel item, int insertionIndex)
    {
        var oldIndex = SelectedStudents.IndexOf(item);
        if (oldIndex < 0 || IsSingleSelectionMode)
        {
            return;
        }

        insertionIndex = Math.Clamp(insertionIndex, 0, SelectedStudents.Count);
        if (insertionIndex > oldIndex)
        {
            insertionIndex--;
        }
        if (insertionIndex == oldIndex)
        {
            return;
        }

        SelectedStudents.Move(oldIndex, insertionIndex);
        StatusMessage = $"已移动 {item.DisplayName}";
    }

    public bool AddExternalFile(string path)
    {
        try
        {
            var student = new BatLJsonFileCodec().LoadStudent(path);
            var fullPath = Path.GetFullPath(path);
            var existing = _allStudents.FirstOrDefault(item =>
                item.SourcePath is not null &&
                string.Equals(Path.GetFullPath(item.SourcePath), fullPath, StringComparison.OrdinalIgnoreCase));
            var item = existing ?? new StudentSelectionItemViewModel(student, _workspaceRoot, path);
            if (existing is null)
            {
                _allStudents.Add(item);
                UpdateDuplicateDisplayNames();
                RefreshAvailableStudents();
            }

            Add(item);
            if (Path.GetExtension(path).Equals(".json", StringComparison.OrdinalIgnoreCase))
            {
                StatusMessage = $"已添加 {item.DisplayName}{BatLAppVersion.BuildMismatchNotice(student.SourceAppVersion)}";
            }
            return true;
        }
        catch (Exception ex)
        {
            StatusMessage = $"读取失败：{ex.Message}";
            return false;
        }
    }

    private void RefreshAvailableStudents()
    {
        var filtered = _allStudents.Where(MatchesFilters).ToArray();
        AvailableStudents.Clear();
        foreach (var item in filtered)
        {
            AvailableStudents.Add(item);
        }
        OnPropertyChanged(nameof(AvailableStudents));
    }

    private bool MatchesFilters(StudentSelectionItemViewModel item)
    {
        var student = item.Student;
        var search = SearchText.Trim();
        if (search.Length > 0 &&
            !Contains(student.DisplayName, search) &&
            !Contains(student.FileName, search) &&
            !Contains(student.CommonName, search))
        {
            return false;
        }

        if (SelectedAttackType != All && ClassifyAttackType(student) != SelectedAttackType)
        {
            return false;
        }
        if (SelectedPosition != All && ClassifyPosition(student) != SelectedPosition)
        {
            return false;
        }
        return SelectedRole == All || ClassifyRole(student) == SelectedRole;
    }

    private static bool Contains(string? value, string search) =>
        !string.IsNullOrWhiteSpace(value) && value.Contains(search, StringComparison.OrdinalIgnoreCase);

    private static string ClassifyAttackType(StudentSnapshot student) =>
        (student.ColorR, student.ColorG, student.ColorB) switch
        {
            (146, 1, 9) => "爆发",
            (190, 136, 2) => "贯通",
            (19, 121, 115) => "分解",
            (34, 111, 157) => "神秘",
            (154, 70, 168) => "振动",
            _ => "其他"
        };

    private static string ClassifyPosition(StudentSnapshot student) =>
        student.Position == StudentPositionKind.Special ? "后排" : "前排";

    private static string ClassifyRole(StudentSnapshot student) => student.Role switch
    {
        StudentRoleKind.MainC => "主c",
        StudentRoleKind.Tank => "t",
        StudentRoleKind.Healer => "奶",
        StudentRoleKind.Support => "拐",
        _ => "其他"
    };

    private void LoadStudentLibrary()
    {
        var workspaceDirectory = Path.Combine(_workspaceRoot, "student_files");
        var legacyDirectory = Path.Combine(_workspaceRoot, "src", "student_files");
        var directory = Directory.Exists(workspaceDirectory) ? workspaceDirectory : legacyDirectory;

        if (!Directory.Exists(directory))
        {
            StatusMessage = $"学生目录不存在：{workspaceDirectory}";
            return;
        }

        var failedCount = 0;
        var versionMismatchCount = 0;
        var files = Directory.GetFiles(directory, "*.json")
            .Concat(Directory.GetFiles(directory, "*.csv"))
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase);
        var codec = new BatLJsonFileCodec();
        foreach (var path in files)
        {
            try
            {
                var student = codec.LoadStudent(path);
                if (Path.GetExtension(path).Equals(".json", StringComparison.OrdinalIgnoreCase) &&
                    !BatLAppVersion.IsSynchronized(student.SourceAppVersion))
                {
                    versionMismatchCount++;
                }
                _allStudents.Add(new StudentSelectionItemViewModel(student, _workspaceRoot, path));
            }
            catch
            {
                failedCount++;
            }
        }

        UpdateDuplicateDisplayNames();
        RefreshAvailableStudents();
        var versionNotice = versionMismatchCount == 0
            ? string.Empty
            : $"，其中 {versionMismatchCount} 个 JSON 文件版本不同步";
        StatusMessage = failedCount == 0
            ? $"已读取 {AvailableStudents.Count} 个学生文件{versionNotice}"
            : $"已读取 {AvailableStudents.Count} 个学生文件，跳过 {failedCount} 个无效文件{versionNotice}";
    }

    private void UpdateDuplicateDisplayNames()
    {
        var duplicateNames = _allStudents
            .GroupBy(item => item.DisplayName, StringComparer.Ordinal)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .ToHashSet(StringComparer.Ordinal);
        foreach (var item in _allStudents)
        {
            item.ShowSourceFileName = duplicateNames.Contains(item.DisplayName);
        }
    }
}
