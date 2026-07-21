using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using BATL2.Core.Domain;
using BATL2.Core.Import;
using CommunityToolkit.Mvvm.Input;

namespace BATL2.Desktop.ViewModels;

public sealed class StudentEditorViewModel : ViewModelBase
{
    private readonly string _legacyRoot;
    private string? _currentSourceDirectory;
    private string _sourcePath;
    private string _fileName = string.Empty;
    private string _displayName = string.Empty;
    private string _commonName = string.Empty;
    private string _imagePath = string.Empty;
    private int _colorR;
    private int _colorG;
    private int _colorB;
    private double _colorHue;
    private double _colorSaturation;
    private double _colorValue;
    private bool _isSyncingColor;
    private bool _isLoadingMechanicTemplate;
    private IBrush _previewBrush = Brushes.White;
    private IBrush _saturationSliderBrush = Brushes.White;
    private IBrush _valueSliderBrush = Brushes.White;
    private int _star;
    private int _level;
    private int _exLevel;
    private int _normalLevel;
    private int _passiveLevel;
    private int _subSkillLevel;
    private int _equipment1;
    private int _equipment2;
    private int _equipment3;
    private int _uniqueEquipment;
    private int _potentialHp;
    private int _potentialAttack;
    private int _potentialHealing;
    private int _affection1;
    private int _affection2;
    private int _affection3;
    private int _affection4;
    private string _position = "突击";
    private string _role = "其他";
    private string _exType = "常规";
    private int _exCost;
    private double _exPreCast;
    private double _exDuration;
    private string _exDefaultTarget = "自身";
    private int _exSkillCount = 1;
    private bool _isSyncingExSkills;
    private readonly List<ExSkillEditorItemViewModel> _cachedExSkills = [];
    private readonly List<SkillEffectEditorItemViewModel> _cachedNormalEffects = [];
    private int _normalEffectCount = 1;
    private bool _isSyncingNormalEffects;
    private string _normalType = "常规";
    private double _normalCooldown;
    private double _normalPreCast;
    private double _normalDuration;
    private string _normalDefaultTarget = "自身";
    private string _note = string.Empty;
    private string _llmHint = string.Empty;
    private bool _hasS2BuffDurationBonus;
    private string _selectedSpecialMechanicCategory = StudentSpecialMechanics.OtherCategory;
    private StudentSpecialMechanicOption _selectedSpecialMechanic = StudentSpecialMechanics.Find(StudentSpecialMechanics.None);
    private string _mechanicsJson = StudentMechanicsCodec.DefaultJson;
    private string _saveStatus = string.Empty;
    private Bitmap? _icon;
    private string _defaultContentFingerprint = string.Empty;

    public StudentEditorViewModel(StudentSnapshot student, string sourcePath, string legacyRoot)
    {
        _legacyRoot = legacyRoot;
        _sourcePath = sourcePath;
        _currentSourceDirectory = Path.GetDirectoryName(sourcePath);
        SaveCommand = new RelayCommand(Save);
        ReloadCommand = new RelayCommand(Reload);
        ResetCommand = new RelayCommand(ResetToDefaults);
        ApplyColorPresetCommand = new RelayCommand<string?>(ApplyColorPreset);
        SelectSpecialMechanicTemplateCommand = new RelayCommand<string?>(SelectSpecialMechanicTemplate);
        LoadFromSnapshot(student);
        if (string.IsNullOrWhiteSpace(sourcePath) && student.Id == "new_student")
        {
            _defaultContentFingerprint = CreateContentFingerprint();
        }
    }

    public static StudentEditorViewModel CreateDefault(string legacyRoot) =>
        new(StudentSnapshot.Minimal("new_student", "New Student", 3), string.Empty, legacyRoot);

    public IReadOnlyList<string> SkillTypeOptions { get; } = ["常规", "伤害", "buff"];

    public IReadOnlyList<string> PositionOptions { get; } = ["突击", "支援"];

    public IReadOnlyList<string> RoleOptions { get; } = ["主c", "t", "奶", "拐", "其他"];

    public IReadOnlyList<string> DefaultTargetOptions { get; } =
    [
        "自身", "全体我方", "除自身外全体我方", "全体我方前排", "全体我方后排", "主c", "主敌人"
    ];

    public IRelayCommand SaveCommand { get; }

    public IRelayCommand ReloadCommand { get; }

    public IRelayCommand ResetCommand { get; }

    public IRelayCommand<string?> ApplyColorPresetCommand { get; }

    public IRelayCommand<string?> SelectSpecialMechanicTemplateCommand { get; }

    public string SaveDirectory => WorkspacePaths.StudentFiles;

    public string SavePath
    {
        get
        {
            var snapshot = ToSnapshot();
            var fileName = string.IsNullOrWhiteSpace(snapshot.FileName) ? snapshot.DisplayName : snapshot.FileName;
            return Path.Combine(SaveDirectory, fileName + ".json");
        }
    }

    public string SourcePath
    {
        get => _sourcePath;
        private set => SetProperty(ref _sourcePath, value);
    }

    public string FileName
    {
        get => _fileName;
        set
        {
            if (SetProperty(ref _fileName, value))
            {
                OnPropertyChanged(nameof(SavePath));
            }
        }
    }

    public string DisplayName
    {
        get => _displayName;
        set
        {
            if (SetProperty(ref _displayName, value))
            {
                OnPropertyChanged(nameof(SavePath));
            }
        }
    }

    public string CommonName
    {
        get => _commonName;
        set => SetProperty(ref _commonName, value ?? string.Empty);
    }

    public string ImagePath
    {
        get => _imagePath;
        set
        {
            if (SetProperty(ref _imagePath, value ?? string.Empty))
            {
                RefreshIcon();
            }
        }
    }

    public Bitmap? Icon
    {
        get => _icon;
        private set => SetProperty(ref _icon, value);
    }

    public IBrush PreviewBrush
    {
        get => _previewBrush;
        private set => SetProperty(ref _previewBrush, value);
    }

    public int ColorR
    {
        get => _colorR;
        set
        {
            if (SetClamped(ref _colorR, value, 0, 255, nameof(ColorR)))
            {
                UpdatePreviewBrush();
                UpdateHsvFromRgb();
            }
        }
    }

    public int ColorG
    {
        get => _colorG;
        set
        {
            if (SetClamped(ref _colorG, value, 0, 255, nameof(ColorG)))
            {
                UpdatePreviewBrush();
                UpdateHsvFromRgb();
            }
        }
    }

    public int ColorB
    {
        get => _colorB;
        set
        {
            if (SetClamped(ref _colorB, value, 0, 255, nameof(ColorB)))
            {
                UpdatePreviewBrush();
                UpdateHsvFromRgb();
            }
        }
    }

    public double ColorHue
    {
        get => _colorHue;
        set
        {
            if (SetClamped(ref _colorHue, value, 0, 360, nameof(ColorHue)) && !_isSyncingColor)
            {
                UpdateRgbFromHsv();
            }
        }
    }

    public double ColorSaturation
    {
        get => _colorSaturation;
        set
        {
            if (SetClamped(ref _colorSaturation, value, 0, 100, nameof(ColorSaturation)) && !_isSyncingColor)
            {
                UpdateRgbFromHsv();
            }
        }
    }

    public double ColorValue
    {
        get => _colorValue;
        set
        {
            if (SetClamped(ref _colorValue, value, 0, 100, nameof(ColorValue)) && !_isSyncingColor)
            {
                UpdateRgbFromHsv();
            }
        }
    }

    public IBrush SaturationSliderBrush
    {
        get => _saturationSliderBrush;
        private set => SetProperty(ref _saturationSliderBrush, value);
    }

    public IBrush ValueSliderBrush
    {
        get => _valueSliderBrush;
        private set => SetProperty(ref _valueSliderBrush, value);
    }

    public int Star
    {
        get => _star;
        set => SetClamped(ref _star, value, 1, 8, nameof(Star));
    }

    public int Level
    {
        get => _level;
        set => SetClamped(ref _level, value, 1, 100, nameof(Level));
    }

    public int ExLevel
    {
        get => _exLevel;
        set => SetClamped(ref _exLevel, value, 1, 5, nameof(ExLevel));
    }

    public int NormalLevel
    {
        get => _normalLevel;
        set => SetClamped(ref _normalLevel, value, 1, 10, nameof(NormalLevel));
    }

    public int PassiveLevel
    {
        get => _passiveLevel;
        set => SetClamped(ref _passiveLevel, value, 1, 10, nameof(PassiveLevel));
    }

    public int SubSkillLevel
    {
        get => _subSkillLevel;
        set => SetClamped(ref _subSkillLevel, value, 1, 10, nameof(SubSkillLevel));
    }

    public int Equipment1
    {
        get => _equipment1;
        set => SetClamped(ref _equipment1, value, 0, 10, nameof(Equipment1));
    }

    public int Equipment2
    {
        get => _equipment2;
        set => SetClamped(ref _equipment2, value, 0, 10, nameof(Equipment2));
    }

    public int Equipment3
    {
        get => _equipment3;
        set => SetClamped(ref _equipment3, value, 0, 10, nameof(Equipment3));
    }

    public int UniqueEquipment
    {
        get => _uniqueEquipment;
        set => SetClamped(ref _uniqueEquipment, value, 0, 2, nameof(UniqueEquipment));
    }

    public int PotentialHp
    {
        get => _potentialHp;
        set => SetClamped(ref _potentialHp, value, 0, 25, nameof(PotentialHp));
    }

    public int PotentialAttack
    {
        get => _potentialAttack;
        set => SetClamped(ref _potentialAttack, value, 0, 25, nameof(PotentialAttack));
    }

    public int PotentialHealing
    {
        get => _potentialHealing;
        set => SetClamped(ref _potentialHealing, value, 0, 25, nameof(PotentialHealing));
    }

    public int Affection1
    {
        get => _affection1;
        set => SetClamped(ref _affection1, value, 0, 50, nameof(Affection1));
    }

    public int Affection2
    {
        get => _affection2;
        set => SetClamped(ref _affection2, value, 0, 50, nameof(Affection2));
    }

    public int Affection3
    {
        get => _affection3;
        set => SetClamped(ref _affection3, value, 0, 50, nameof(Affection3));
    }

    public int Affection4
    {
        get => _affection4;
        set => SetClamped(ref _affection4, value, 0, 50, nameof(Affection4));
    }

    public string Role
    {
        get => _role;
        set => SetProperty(ref _role, NormalizeRole(value));
    }

    public string Position
    {
        get => _position;
        set => SetProperty(ref _position, NormalizePosition(value));
    }

    public string ExType
    {
        get => _exType;
        set
        {
            var normalized = NormalizeSkillType(value);
            if (SetProperty(ref _exType, normalized) && !_isSyncingExSkills && ExSkills.FirstOrDefault() is { } first)
            {
                first.Type = normalized;
            }
        }
    }

    public int ExCost
    {
        get => _exCost;
        set
        {
            if (SetClamped(ref _exCost, value, 0, 10, nameof(ExCost)) && !_isSyncingExSkills && ExSkills.FirstOrDefault() is { } first)
            {
                first.Cost = _exCost;
            }
        }
    }

    public double ExPreCast
    {
        get => _exPreCast;
        set
        {
            if (SetClamped(ref _exPreCast, value, 0, 10, nameof(ExPreCast)) && !_isSyncingExSkills && ExSkills.FirstOrDefault() is { } first)
            {
                first.PreCastSeconds = _exPreCast;
            }
            OnPropertyChanged(nameof(ExPreCastDisplay));
        }
    }
    public string ExPreCastDisplay => TimeDisplayFormatter.Format(ExPreCast);

    public double ExDuration
    {
        get => _exDuration;
        set
        {
            if (SetClamped(ref _exDuration, value, 0, 300, nameof(ExDuration)) && !_isSyncingExSkills && ExSkills.FirstOrDefault() is { } first)
            {
                first.DurationSeconds = _exDuration;
            }
            OnPropertyChanged(nameof(ExDurationDisplay));
        }
    }
    public string ExDurationDisplay => TimeDisplayFormatter.Format(ExDuration);

    public string ExDefaultTarget
    {
        get => _exDefaultTarget;
        set
        {
            var normalized = NormalizeDefaultTarget(value);
            if (SetProperty(ref _exDefaultTarget, normalized) && !_isSyncingExSkills && ExSkills.FirstOrDefault() is { } first)
            {
                first.DefaultTarget = normalized;
            }
        }
    }

    public ObservableCollection<ExSkillEditorItemViewModel> ExSkills { get; } = [];

    public int ExSkillCount
    {
        get => _exSkillCount;
        set
        {
            var clamped = Math.Clamp(value, 1, 4);
            if (SetProperty(ref _exSkillCount, clamped))
            {
                ResizeExSkills(clamped);
                OnPropertyChanged(nameof(HasMultipleExSkills));
            }
        }
    }

    public bool HasMultipleExSkills => ExSkillCount > 1;

    public string NormalType
    {
        get => _normalType;
        set
        {
            var normalized = NormalizeSkillType(value);
            if (SetProperty(ref _normalType, normalized) && !_isSyncingNormalEffects && NormalEffects.FirstOrDefault() is { } first)
            {
                first.Type = normalized;
            }
        }
    }

    public string NormalDefaultTarget
    {
        get => _normalDefaultTarget;
        set => SetProperty(ref _normalDefaultTarget, NormalizeDefaultTarget(value));
    }

    public double NormalCooldown
    {
        get => _normalCooldown;
        set
        {
            if (SetClamped(ref _normalCooldown, value, 0, 300, nameof(NormalCooldown)) && !_isSyncingNormalEffects)
            {
                SynchronizeNormalCooldowns();
            }
            OnPropertyChanged(nameof(NormalCooldownDisplay));
        }
    }
    public string NormalCooldownDisplay => TimeDisplayFormatter.Format(NormalCooldown);

    public double NormalPreCast
    {
        get => _normalPreCast;
        set
        {
            if (SetClamped(ref _normalPreCast, value, 0, 10, nameof(NormalPreCast)) &&
                !_isSyncingNormalEffects && NormalEffects.FirstOrDefault() is { } first)
            {
                first.PreCastSeconds = _normalPreCast;
            }
            OnPropertyChanged(nameof(NormalPreCastDisplay));
        }
    }
    public string NormalPreCastDisplay => TimeDisplayFormatter.Format(NormalPreCast);

    public double NormalDuration
    {
        get => _normalDuration;
        set
        {
            if (SetClamped(ref _normalDuration, value, 0, 300, nameof(NormalDuration)) &&
                !_isSyncingNormalEffects && NormalEffects.FirstOrDefault() is { } first)
            {
                first.DurationSeconds = _normalDuration;
            }
            OnPropertyChanged(nameof(NormalDurationDisplay));
        }
    }
    public string NormalDurationDisplay => TimeDisplayFormatter.Format(NormalDuration);

    public ObservableCollection<SkillEffectEditorItemViewModel> NormalEffects { get; } = [];

    public int NormalEffectCount
    {
        get => _normalEffectCount;
        set
        {
            var clamped = Math.Clamp(value, 1, 5);
            if (SetProperty(ref _normalEffectCount, clamped))
            {
                ResizeNormalEffects(clamped);
            }
        }
    }

    public string Note
    {
        get => _note;
        set => SetProperty(ref _note, value);
    }

    public string LlmHint
    {
        get => _llmHint;
        set => SetProperty(ref _llmHint, value ?? string.Empty);
    }

    public bool HasS2BuffDurationBonus
    {
        get => _hasS2BuffDurationBonus;
        set => SetProperty(ref _hasS2BuffDurationBonus, value);
    }

    public IReadOnlyList<string> SpecialMechanicCategoryOptions { get; } = StudentSpecialMechanics.Categories;

    public ObservableCollection<StudentSpecialMechanicOption> SpecialMechanicOptions { get; } = [];

    public string SelectedSpecialMechanicCategory
    {
        get => _selectedSpecialMechanicCategory;
        set
        {
            var normalized = StudentSpecialMechanics.Categories.Contains(value)
                ? value
                : StudentSpecialMechanics.OtherCategory;
            if (SetProperty(ref _selectedSpecialMechanicCategory, normalized))
            {
                RebuildSpecialMechanicOptions();
            }
        }
    }

    public StudentSpecialMechanicOption SelectedSpecialMechanic
    {
        get => _selectedSpecialMechanic;
        set
        {
            var normalized = value ?? StudentSpecialMechanics.Find(StudentSpecialMechanics.None);
            if (SetProperty(ref _selectedSpecialMechanic, normalized))
            {
                OnPropertyChanged(nameof(SelectedSpecialMechanicDisplay));
            }
            if (!_isLoadingMechanicTemplate)
            {
                MechanicsJson = StudentSpecialMechanics.CreateTemplate(normalized.Id);
            }
        }
    }

    public string SelectedSpecialMechanicDisplay =>
        SelectedSpecialMechanic.Id == StudentSpecialMechanics.None
            ? "无"
            : SelectedSpecialMechanic.DisplayName;

    public void SetImagePath(string path)
    {
        ImagePath = ImportImageAndGetPortablePath(path);
    }

    public string MechanicsJson
    {
        get => _mechanicsJson;
        set => SetProperty(ref _mechanicsJson, value ?? StudentMechanicsCodec.DefaultJson);
    }

    public string SaveStatus
    {
        get => _saveStatus;
        private set => SetProperty(ref _saveStatus, value);
    }

    public StudentSnapshot ToSnapshot()
    {
        var primary = ExSkills.FirstOrDefault() ?? CreateDefaultExSkill(0, 1);
        return new(
            Id: string.IsNullOrWhiteSpace(FileName) ? DisplayName : FileName,
            FileName: string.IsNullOrWhiteSpace(FileName) ? DisplayName : FileName,
            DisplayName: DisplayName,
            ImagePath: ToPortableImagePath(ImagePath),
            ColorR: (byte)ColorR,
            ColorG: (byte)ColorG,
            ColorB: (byte)ColorB,
            Star: Star,
            Level: Level,
            ExLevel: ExLevel,
            NormalLevel: NormalLevel,
            PassiveLevel: PassiveLevel,
            SubSkillLevel: SubSkillLevel,
            Equipment1: Equipment1,
            Equipment2: Equipment2,
            Equipment3: Equipment3,
            UniqueEquipment: UniqueEquipment,
            PotentialHp: PotentialHp,
            PotentialAttack: PotentialAttack,
            PotentialHealing: PotentialHealing,
            Affection1: Affection1,
            Affection2: Affection2,
            Affection3: Affection3,
            Affection4: Affection4,
            ExCost: primary.Cost,
            ExType: ParseSkillType(primary.Type),
            ExPreCast: TimeTick.FromSeconds(Math.Max(0, primary.PreCastSeconds)),
            ExDuration: TimeTick.FromSeconds(Math.Max(0, primary.DurationSeconds)),
            NormalType: ParseSkillType(NormalType),
            NormalCooldown: TimeTick.FromSeconds(Math.Max(0, NormalCooldown)),
            NormalPreCast: TimeTick.FromSeconds(Math.Max(0, NormalPreCast)),
            NormalDuration: TimeTick.FromSeconds(Math.Max(0, NormalDuration)),
            Note: Note,
            MechanicsJson: BuildMechanicsJson(),
            SpecialMechanicId: SelectedSpecialMechanic.Id,
            Position: StudentMetadataLabels.ParsePosition(Position),
            Role: StudentMetadataLabels.ParseRole(Role),
            ExDefaultTarget: StudentMetadataLabels.ParseDefaultTarget(primary.DefaultTarget),
            NormalDefaultTarget: StudentMetadataLabels.ParseDefaultTarget(NormalDefaultTarget),
            ExSkillOptions: BuildExSkillOptions(),
            NormalSkillEffects: BuildNormalSkillEffects(),
            CommonName: CommonName.Trim(),
            LlmHint: LlmHint.Trim(),
            HasS2BuffDurationBonus: HasS2BuffDurationBonus);
    }

    public bool IsDefaultTemplateUnmodified() =>
        _defaultContentFingerprint.Length > 0 &&
        string.Equals(_defaultContentFingerprint, CreateContentFingerprint(), StringComparison.Ordinal);

    private string CreateContentFingerprint() =>
        JsonSerializer.Serialize(ToSnapshot());

    private void Save()
    {
        if (string.IsNullOrWhiteSpace(DisplayName))
        {
            SaveStatus = "保存失败：学生名不能为空";
            return;
        }

        if (!StudentMechanicsCodec.TryParse(MechanicsJson, out _, out var mechanicsError))
        {
            SaveStatus = $"保存失败：机制配置 JSON 无效：{mechanicsError}";
            return;
        }

        try
        {
            ImagePath = ImportImageAndGetPortablePath(ImagePath);
        }
        catch (Exception ex)
        {
            SaveStatus = $"保存失败：头像文件处理失败：{ex.Message}";
            return;
        }

        var snapshot = ToSnapshot();
        MechanicsJson = snapshot.MechanicsJson;
        var path = new BatLJsonFileCodec().SaveStudent(snapshot, SaveDirectory);
        SaveStatus = $"保存成功：{path}";
    }

    public bool LoadFromFile(string path)
    {
        try
        {
            _currentSourceDirectory = Path.GetDirectoryName(path);
            var snapshot = new BatLJsonFileCodec().LoadStudent(path);
            LoadFromSnapshot(snapshot);
            SourcePath = path;
            var versionNotice = Path.GetExtension(path).Equals(".json", StringComparison.OrdinalIgnoreCase)
                ? BatLAppVersion.BuildMismatchNotice(snapshot.SourceAppVersion)
                : string.Empty;
            SaveStatus = $"已读取学生文件：{path}{versionNotice}";
            return true;
        }
        catch (Exception ex)
        {
            SaveStatus = $"读取失败：{ex.Message}";
            return false;
        }
    }

    private void Reload()
    {
        var path = SourcePath;
        if (!File.Exists(path))
        {
            SaveStatus = "读取失败：当前没有可重新读取的学生文件";
            return;
        }

        _currentSourceDirectory = Path.GetDirectoryName(path);
        var snapshot = new BatLJsonFileCodec().LoadStudent(path);
        LoadFromSnapshot(snapshot);
        SourcePath = path;
        var versionNotice = Path.GetExtension(path).Equals(".json", StringComparison.OrdinalIgnoreCase)
            ? BatLAppVersion.BuildMismatchNotice(snapshot.SourceAppVersion)
            : string.Empty;
        SaveStatus = $"已重新读取学生文件{versionNotice}";
    }

    private void ResetToDefaults()
    {
        LoadFromSnapshot(StudentSnapshot.Minimal("new_student", "New Student", 3));
        SourcePath = string.Empty;
        _currentSourceDirectory = null;
        _defaultContentFingerprint = CreateContentFingerprint();
        SaveStatus = "已重置为默认学生信息";
    }

    private void ApplyColorPreset(string? preset)
    {
        var color = preset switch
        {
            "通常" => (72, 85, 130),
            "爆发" => (146, 1, 9),
            "贯通" => (190, 136, 2),
            "分解" => (19, 121, 115),
            "神秘" => (34, 111, 157),
            "振动" => (154, 70, 168),
            "备选" => (182, 83, 0),
            _ => (255, 255, 255)
        };

        ColorR = color.Item1;
        ColorG = color.Item2;
        ColorB = color.Item3;
    }

    private void LoadFromSnapshot(StudentSnapshot student)
    {
        FileName = student.FileName;
        DisplayName = student.DisplayName;
        CommonName = student.CommonName;
        ImagePath = student.ImagePath ?? string.Empty;
        Star = student.Star;
        Level = student.Level;
        ExLevel = student.ExLevel;
        NormalLevel = student.NormalLevel;
        PassiveLevel = student.PassiveLevel;
        SubSkillLevel = student.SubSkillLevel;
        Equipment1 = student.Equipment1;
        Equipment2 = student.Equipment2;
        Equipment3 = student.Equipment3;
        UniqueEquipment = student.UniqueEquipment;
        PotentialHp = student.PotentialHp;
        PotentialAttack = student.PotentialAttack;
        PotentialHealing = student.PotentialHealing;
        Affection1 = student.Affection1;
        Affection2 = student.Affection2;
        Affection3 = student.Affection3;
        Affection4 = student.Affection4;
        ColorR = student.ColorR;
        ColorG = student.ColorG;
        ColorB = student.ColorB;
        ExType = ToLegacySkillType(student.ExType);
        ExCost = student.ExCost;
        ExPreCast = student.ExPreCast.TotalSeconds;
        ExDuration = student.ExDuration.TotalSeconds;
        ExDefaultTarget = StudentMetadataLabels.ToLabel(student.ExDefaultTarget);
        NormalType = ToLegacySkillType(student.NormalType);
        NormalDefaultTarget = StudentMetadataLabels.ToLabel(student.NormalDefaultTarget);
        NormalCooldown = student.NormalCooldown.TotalSeconds;
        NormalPreCast = student.NormalPreCast.TotalSeconds;
        NormalDuration = student.NormalDuration.TotalSeconds;
        Note = student.Note;
        LlmHint = student.LlmHint;
        HasS2BuffDurationBonus = student.HasS2BuffDurationBonus;
        Position = StudentMetadataLabels.ToLabel(student.Position);
        Role = StudentMetadataLabels.ToLabel(student.Role);
        _isLoadingMechanicTemplate = true;
        MechanicsJson = StripSkillConfiguration(student.MechanicsJson);
        SelectedSpecialMechanic = StudentSpecialMechanics.Find(student.SpecialMechanicId);
        SelectedSpecialMechanicCategory = SelectedSpecialMechanic.Category;
        _isLoadingMechanicTemplate = false;
        LoadExSkills(student);
        LoadNormalEffects(student);
        RefreshIcon();
    }

    private void RebuildSpecialMechanicOptions()
    {
        var previousId = SelectedSpecialMechanic.Id;
        SpecialMechanicOptions.Clear();
        foreach (var option in StudentSpecialMechanics.Options.Where(option => option.Category == SelectedSpecialMechanicCategory))
        {
            SpecialMechanicOptions.Add(option);
        }

        var selected = SpecialMechanicOptions.FirstOrDefault(option => option.Id == previousId) ??
                       SpecialMechanicOptions.FirstOrDefault() ??
                       StudentSpecialMechanics.Find(StudentSpecialMechanics.None);
        if (!Equals(SelectedSpecialMechanic, selected))
        {
            SelectedSpecialMechanic = selected;
        }
        OnPropertyChanged(nameof(SpecialMechanicOptions));
    }

    private void SelectSpecialMechanicTemplate(string? payload)
    {
        if (string.IsNullOrWhiteSpace(payload))
        {
            return;
        }

        var parts = payload.Split('|', 2, StringSplitOptions.TrimEntries);
        var category = parts.Length == 2 ? parts[0] : string.Empty;
        var id = parts.Length == 2 ? parts[1] : parts[0];
        var option =
            StudentSpecialMechanics.Options.FirstOrDefault(item =>
                item.Id == id && string.Equals(item.Category, category, StringComparison.Ordinal)) ??
            StudentSpecialMechanics.Find(id);
        _isLoadingMechanicTemplate = false;
        SelectedSpecialMechanicCategory = option.Category;
        SelectedSpecialMechanic = option;
    }

    private void LoadExSkills(StudentSnapshot student)
    {
        ClearExSkills();
        var options = StudentSkillEffectResolver.GetExOptions(student);
        if (options.Count > 0)
        {
            foreach (var option in options.Take(4))
            {
                CacheExSkill(new ExSkillEditorItemViewModel(
                    option.OptionId,
                    _cachedExSkills.Count,
                    Math.Min(4, options.Count),
                    ToLegacySkillType(option.EffectKind),
                    Math.Clamp(option.Cost, 0, 10),
                    Math.Max(0, option.PreCastSeconds),
                    Math.Max(0, option.DurationSeconds),
                    Math.Max(0, option.ProjectileSeconds),
                    Math.Max(0, option.RecoverySeconds),
                    StudentMetadataLabels.ToLabel(option.DefaultTarget),
                    string.IsNullOrWhiteSpace(option.Label) ? $"EX {ToRoman(_cachedExSkills.Count + 1)}" : option.Label,
                    option.Effects));
            }
        }
        else
        {
            CacheExSkill(new ExSkillEditorItemViewModel(
                "ex1", 0, 1, ToLegacySkillType(student.ExType), student.ExCost,
                student.ExPreCast.TotalSeconds, student.ExDuration.TotalSeconds,
                0, 0,
                StudentMetadataLabels.ToLabel(student.ExDefaultTarget), "EX"));
        }

        foreach (var item in _cachedExSkills)
        {
            ExSkills.Add(item);
        }
        _exSkillCount = ExSkills.Count;
        UpdateExSkillPositions();
        OnPropertyChanged(nameof(ExSkillCount));
        OnPropertyChanged(nameof(HasMultipleExSkills));
        SyncPrimaryExFields();
    }

    private void ResizeExSkills(int count)
    {
        if (_cachedExSkills.Count == 0)
        {
            CacheExSkill(CreateDefaultExSkill(0, count));
        }
        while (_cachedExSkills.Count < count)
        {
            var source = _cachedExSkills[0];
            CacheExSkill(new ExSkillEditorItemViewModel(
                $"ex{_cachedExSkills.Count + 1}", _cachedExSkills.Count, count,
                source.Type, source.Cost, source.PreCastSeconds, source.DurationSeconds,
                source.ProjectileSeconds, source.RecoverySeconds,
                source.DefaultTarget,
                $"EX {ToRoman(_cachedExSkills.Count + 1)}",
                source.Effects.Select(effect => effect.ToDomain()).ToArray()));
        }

        ExSkills.Clear();
        for (var index = 0; index < count; index++)
        {
            ExSkills.Add(_cachedExSkills[index]);
        }
        UpdateExSkillPositions();
        SyncPrimaryExFields();
    }

    private ExSkillEditorItemViewModel CreateDefaultExSkill(int index, int totalCount) =>
        new($"ex{index + 1}", index, totalCount, ExType, ExCost, ExPreCast, ExDuration,
            0, 0,
            ExDefaultTarget,
            totalCount == 1 ? "EX" : $"EX {ToRoman(index + 1)}");

    private void CacheExSkill(ExSkillEditorItemViewModel item)
    {
        item.PropertyChanged += OnExSkillPropertyChanged;
        _cachedExSkills.Add(item);
    }

    private void ClearExSkills()
    {
        foreach (var item in _cachedExSkills)
        {
            item.PropertyChanged -= OnExSkillPropertyChanged;
        }
        ExSkills.Clear();
        _cachedExSkills.Clear();
    }

    private void UpdateExSkillPositions()
    {
        for (var index = 0; index < ExSkills.Count; index++)
        {
            ExSkills[index].UpdatePosition(index, ExSkills.Count);
        }
    }

    private void OnExSkillPropertyChanged(object? sender, PropertyChangedEventArgs _)
    {
        if (ReferenceEquals(sender, ExSkills.FirstOrDefault()))
        {
            SyncPrimaryExFields();
        }
    }

    private void SyncPrimaryExFields()
    {
        if (ExSkills.FirstOrDefault() is not { } first)
        {
            return;
        }
        _isSyncingExSkills = true;
        ExType = first.Type;
        ExCost = first.Cost;
        ExPreCast = first.PreCastSeconds;
        ExDuration = first.DurationSeconds;
        ExDefaultTarget = first.DefaultTarget;
        _isSyncingExSkills = false;
    }

    private string BuildMechanicsJson()
    {
        return StripSkillConfiguration(MechanicsJson);
    }

    private IReadOnlyList<StudentExOption>? BuildExSkillOptions()
    {
        if (ExSkills.Count <= 1 &&
            ExSkills.All(item => item.EffectCount <= 1 &&
                                 item.ProjectileSeconds <= 0 &&
                                 item.RecoverySeconds <= 0))
        {
            return null;
        }

        return ExSkills.Select(item => new StudentExOption
        {
            OptionId = item.Id,
            Label = string.IsNullOrWhiteSpace(item.CommonName) ? item.DisplayLabel : item.CommonName.Trim(),
            Cost = item.Cost,
            EffectKind = ParseSkillType(item.Type),
            PreCastSeconds = item.PreCastSeconds,
            DurationSeconds = item.DurationSeconds,
            ProjectileSeconds = item.ProjectileSeconds,
            RecoverySeconds = item.RecoverySeconds,
            DefaultTarget = StudentMetadataLabels.ParseDefaultTarget(item.DefaultTarget),
            Effects = item.EffectCount > 1
                ? item.Effects.Select(effect => effect.ToDomain()).ToList()
                : []
        }).ToArray();
    }

    private IReadOnlyList<StudentSkillEffect>? BuildNormalSkillEffects() =>
        NormalEffectCount > 1
            ? NormalEffects.Select(effect => effect.ToDomain()).ToArray()
            : null;

    private static string StripSkillConfiguration(string? mechanicsJson)
    {
        var source = string.IsNullOrWhiteSpace(mechanicsJson)
            ? StudentMechanicsCodec.DefaultJson
            : mechanicsJson;
        try
        {
            var root = JsonNode.Parse(source) as JsonObject ?? [];
            var changed = root.Remove("ex_options");
            changed |= root.Remove("normal_effects");
            return changed
                ? root.ToJsonString(new JsonSerializerOptions { WriteIndented = true })
                : source;
        }
        catch (JsonException)
        {
            return source;
        }
    }

    private void LoadNormalEffects(StudentSnapshot student)
    {
        ClearNormalEffects();
        var configuredEffects = StudentSkillEffectResolver.GetNormalEffects(student);
        IReadOnlyList<StudentSkillEffect> effects =
            configuredEffects.Count > 0
                ? configuredEffects.Take(5).ToArray()
                : [new StudentSkillEffect
                {
                    EffectKind = student.NormalType,
                    PreCastSeconds = student.NormalPreCast.TotalSeconds,
                    DurationSeconds = student.NormalDuration.TotalSeconds
                }];
        foreach (var effect in effects)
        {
            CacheNormalEffect(new SkillEffectEditorItemViewModel(
                _cachedNormalEffects.Count,
                ToLegacySkillType(effect.EffectKind),
                0,
                student.NormalCooldown.TotalSeconds,
                effect.PreCastSeconds,
                effect.DurationSeconds,
                StudentMetadataLabels.ToLabel(effect.DefaultTarget ?? student.NormalDefaultTarget)));
        }
        _normalEffectCount = _cachedNormalEffects.Count;
        foreach (var effect in _cachedNormalEffects)
        {
            NormalEffects.Add(effect);
        }
        OnPropertyChanged(nameof(NormalEffectCount));
        SyncPrimaryNormalFields();
    }

    private void ResizeNormalEffects(int count)
    {
        while (_cachedNormalEffects.Count < count)
        {
            var source = _cachedNormalEffects[0];
            CacheNormalEffect(new SkillEffectEditorItemViewModel(
                _cachedNormalEffects.Count,
                source.Type,
                0,
                NormalCooldown,
                source.PreCastSeconds,
                source.DurationSeconds,
                source.DefaultTarget));
        }
        NormalEffects.Clear();
        for (var index = 0; index < count; index++)
        {
            _cachedNormalEffects[index].UpdateIndex(index);
            NormalEffects.Add(_cachedNormalEffects[index]);
        }
        SynchronizeNormalCooldowns();
    }

    private void CacheNormalEffect(SkillEffectEditorItemViewModel effect)
    {
        effect.PropertyChanged += OnNormalEffectPropertyChanged;
        _cachedNormalEffects.Add(effect);
    }

    private void ClearNormalEffects()
    {
        foreach (var effect in _cachedNormalEffects)
        {
            effect.PropertyChanged -= OnNormalEffectPropertyChanged;
        }
        _cachedNormalEffects.Clear();
        NormalEffects.Clear();
    }

    private void OnNormalEffectPropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (_isSyncingNormalEffects || sender is not SkillEffectEditorItemViewModel effect)
        {
            return;
        }
        if (args.PropertyName == nameof(SkillEffectEditorItemViewModel.CooldownSeconds) && effect.IsPrimaryEffect)
        {
            NormalCooldown = effect.CooldownSeconds;
            return;
        }
        if (effect.IsPrimaryEffect)
        {
            SyncPrimaryNormalFields();
        }
    }

    private void SyncPrimaryNormalFields()
    {
        if (NormalEffects.FirstOrDefault() is not { } first)
        {
            return;
        }
        _isSyncingNormalEffects = true;
        NormalType = first.Type;
        NormalDefaultTarget = first.DefaultTarget;
        NormalCooldown = first.CooldownSeconds;
        NormalPreCast = first.PreCastSeconds;
        NormalDuration = first.DurationSeconds;
        _isSyncingNormalEffects = false;
        SynchronizeNormalCooldowns();
    }

    private void SynchronizeNormalCooldowns()
    {
        _isSyncingNormalEffects = true;
        foreach (var effect in _cachedNormalEffects)
        {
            effect.CooldownSeconds = NormalCooldown;
        }
        _isSyncingNormalEffects = false;
    }

    private static string ToRoman(int value) => value switch
    {
        1 => "I", 2 => "II", 3 => "III", 4 => "IV", _ => value.ToString()
    };

    private void RefreshIcon()
    {
        try
        {
            Icon = LoadIcon(ImagePath);
        }
        catch
        {
            Icon = null;
        }
    }

    private Bitmap? LoadIcon(string? imagePath)
    {
        var absoluteImagePath = ResolveImagePath(_legacyRoot, _currentSourceDirectory, imagePath);
        return absoluteImagePath is null ? null : new Bitmap(absoluteImagePath);
    }

    private void UpdatePreviewBrush() =>
        PreviewBrush = new SolidColorBrush(Color.FromRgb((byte)ColorR, (byte)ColorG, (byte)ColorB));

    private void UpdateHsvFromRgb()
    {
        if (_isSyncingColor)
        {
            return;
        }

        _isSyncingColor = true;
        var (hue, saturation, value) = RgbToHsv(ColorR, ColorG, ColorB);
        ColorHue = Math.Round(hue, 2);
        ColorSaturation = Math.Round(saturation * 100, 2);
        ColorValue = Math.Round(value * 100, 2);
        _isSyncingColor = false;
        UpdateColorSliderBrushes();
    }

    private void UpdateRgbFromHsv()
    {
        _isSyncingColor = true;
        var (red, green, blue) = HsvToRgb(ColorHue, ColorSaturation / 100, ColorValue / 100);
        ColorR = red;
        ColorG = green;
        ColorB = blue;
        _isSyncingColor = false;
        UpdatePreviewBrush();
        UpdateColorSliderBrushes();
    }

    private void UpdateColorSliderBrushes()
    {
        var saturationStart = HsvToColor(ColorHue, 0, ColorValue / 100);
        var saturationEnd = HsvToColor(ColorHue, 1, ColorValue / 100);
        SaturationSliderBrush = CreateHorizontalGradient(saturationStart, saturationEnd);

        var valueStart = HsvToColor(ColorHue, ColorSaturation / 100, 0);
        var valueEnd = HsvToColor(ColorHue, ColorSaturation / 100, 1);
        ValueSliderBrush = CreateHorizontalGradient(valueStart, valueEnd);
    }

    private static LinearGradientBrush CreateHorizontalGradient(Color start, Color end) =>
        new()
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(start, 0),
                new GradientStop(end, 1)
            }
        };

    private static (double Hue, double Saturation, double Value) RgbToHsv(int red, int green, int blue)
    {
        var r = red / 255d;
        var g = green / 255d;
        var b = blue / 255d;
        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var delta = max - min;

        var hue = delta == 0
            ? 0
            : max == r
                ? 60 * (((g - b) / delta) % 6)
                : max == g
                    ? 60 * (((b - r) / delta) + 2)
                    : 60 * (((r - g) / delta) + 4);

        if (hue < 0)
        {
            hue += 360;
        }

        var saturation = max == 0 ? 0 : delta / max;
        return (hue, saturation, max);
    }

    private static (int Red, int Green, int Blue) HsvToRgb(double hue, double saturation, double value)
    {
        hue = ((hue % 360) + 360) % 360;
        saturation = Clamp(saturation, 0, 1);
        value = Clamp(value, 0, 1);

        var chroma = value * saturation;
        var x = chroma * (1 - Math.Abs((hue / 60 % 2) - 1));
        var m = value - chroma;
        var (r1, g1, b1) = hue switch
        {
            < 60 => (chroma, x, 0d),
            < 120 => (x, chroma, 0d),
            < 180 => (0d, chroma, x),
            < 240 => (0d, x, chroma),
            < 300 => (x, 0d, chroma),
            _ => (chroma, 0d, x)
        };

        return (
            (int)Math.Round((r1 + m) * 255),
            (int)Math.Round((g1 + m) * 255),
            (int)Math.Round((b1 + m) * 255));
    }

    private static Color HsvToColor(double hue, double saturation, double value)
    {
        var (red, green, blue) = HsvToRgb(hue, saturation, value);
        return Color.FromRgb((byte)red, (byte)green, (byte)blue);
    }

    private static string NormalizeSkillType(string? value) =>
        value switch
        {
            "Damage" => "伤害",
            "Buff" => "buff",
            "伤害" => "伤害",
            "buff" => "buff",
            "默认" => "常规",
            "常规" => "常规",
            _ => "常规"
        };

    private static string ToLegacySkillType(SkillEffectKind value) =>
        value switch
        {
            SkillEffectKind.Damage => "伤害",
            SkillEffectKind.Buff => "buff",
            _ => "常规"
        };

    internal static SkillEffectKind ParseSkillTypeLabel(string value) =>
        value switch
        {
            "伤害" => SkillEffectKind.Damage,
            "buff" => SkillEffectKind.Buff,
            "默认" or "常规" => SkillEffectKind.Default,
            _ => SkillEffectKind.Default
        };

    private static SkillEffectKind ParseSkillType(string value) => ParseSkillTypeLabel(value);

    private static string NormalizeRole(string? value) =>
        StudentMetadataLabels.ToLabel(StudentMetadataLabels.ParseRole(value));

    private static string NormalizePosition(string? value) =>
        StudentMetadataLabels.ToLabel(StudentMetadataLabels.ParsePosition(value));

    private static string NormalizeDefaultTarget(string? value) =>
        StudentMetadataLabels.ToLabel(StudentMetadataLabels.ParseDefaultTarget(value));

    private bool SetClamped(ref int field, int value, int min, int max, string propertyName)
    {
        var clamped = Clamp(value, min, max);
        if (SetProperty(ref field, clamped, propertyName))
        {
            return true;
        }

        if (value != clamped)
        {
            OnPropertyChanged(propertyName);
        }

        return false;
    }

    private bool SetClamped(ref double field, double value, double min, double max, string propertyName)
    {
        var clamped = Clamp(value, min, max);
        if (SetProperty(ref field, clamped, propertyName))
        {
            return true;
        }

        if (!clamped.Equals(value))
        {
            OnPropertyChanged(propertyName);
        }

        return false;
    }

    private static int Clamp(int value, int min, int max) => Math.Clamp(value, min, max);

    private static double Clamp(double value, double min, double max) => Math.Clamp(value, min, max);

    private static string? ResolveImagePath(string legacyRoot, string? sourceDirectory, string? imagePath)
    {
        if (string.IsNullOrWhiteSpace(imagePath))
        {
            return null;
        }

        var portablePath = ToPortableImagePath(imagePath);
        if (!Path.IsPathFullyQualified(portablePath))
        {
            var portableWorkspacePath = Path.Combine(WorkspacePaths.Root, portablePath);
            if (File.Exists(portableWorkspacePath))
            {
                return portableWorkspacePath;
            }
        }

        if (Path.IsPathFullyQualified(imagePath))
        {
            return File.Exists(imagePath) ? imagePath : null;
        }

        var workspacePath = Path.Combine(legacyRoot, imagePath);
        if (File.Exists(workspacePath))
        {
            return workspacePath;
        }

        var legacyPath = Path.Combine(legacyRoot, "src", imagePath);
        if (File.Exists(legacyPath))
        {
            return legacyPath;
        }

        if (!string.IsNullOrWhiteSpace(sourceDirectory))
        {
            var sourceRelativePath = Path.Combine(sourceDirectory, imagePath);
            if (File.Exists(sourceRelativePath))
            {
                return sourceRelativePath;
            }
        }

        return null;
    }

    public static string ToPortableImagePath(string? imagePath)
    {
        if (string.IsNullOrWhiteSpace(imagePath))
        {
            return string.Empty;
        }

        var normalized = imagePath.Trim()
            .Replace('\\', Path.DirectorySeparatorChar)
            .Replace('/', Path.DirectorySeparatorChar);
        var portableSegments = normalized.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
        for (var index = 0; index + 1 < portableSegments.Length; index++)
        {
            if (portableSegments[index].Equals("texture_files", StringComparison.OrdinalIgnoreCase) &&
                portableSegments[index + 1].Equals("student_icons", StringComparison.OrdinalIgnoreCase))
            {
                return Path.Combine(portableSegments[index..]);
            }
        }

        if (!Path.IsPathFullyQualified(normalized))
        {
            return normalized.StartsWith($".{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                ? normalized[2..]
                : normalized;
        }

        var fullPath = Path.GetFullPath(normalized);
        var relativeToWorkspace = Path.GetRelativePath(WorkspacePaths.Root, fullPath);
        if (!relativeToWorkspace.Equals("..", StringComparison.Ordinal) &&
            !relativeToWorkspace.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
        {
            return relativeToWorkspace;
        }

        return fullPath;
    }

    private static string ImportImageAndGetPortablePath(string? imagePath)
    {
        var originalPath = imagePath?.Trim().Replace(Path.AltDirectorySeparatorChar, Path.DirectorySeparatorChar)
            ?? string.Empty;
        var portablePath = ToPortableImagePath(imagePath);
        if (string.IsNullOrWhiteSpace(portablePath))
        {
            return portablePath;
        }

        if (!Path.IsPathFullyQualified(portablePath))
        {
            var portableDestination = Path.Combine(WorkspacePaths.Root, portablePath);
            if (Path.IsPathFullyQualified(originalPath) &&
                File.Exists(originalPath) &&
                !File.Exists(portableDestination))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(portableDestination)!);
                File.Copy(originalPath, portableDestination, overwrite: true);
            }

            return portablePath;
        }

        if (!File.Exists(portablePath))
        {
            return portablePath;
        }

        Directory.CreateDirectory(WorkspacePaths.StudentIcons);
        var destination = Path.Combine(WorkspacePaths.StudentIcons, Path.GetFileName(portablePath));
        if (!Path.GetFullPath(destination).Equals(Path.GetFullPath(portablePath), StringComparison.OrdinalIgnoreCase))
        {
            File.Copy(portablePath, destination, overwrite: true);
        }

        return Path.GetRelativePath(WorkspacePaths.Root, destination);
    }
}
