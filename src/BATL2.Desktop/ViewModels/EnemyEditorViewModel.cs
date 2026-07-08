using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using Avalonia.Media.Imaging;
using BATL2.Core.Domain;
using CommunityToolkit.Mvvm.Input;

namespace BATL2.Desktop.ViewModels;

public sealed class EnemyEditorViewModel : ViewModelBase
{
    private const string BallistaControlDeviceName = "ballista control device";
    private const string BallistaControlDeviceDisplayName = "弩炮控制装置";
    private const string GregoriusChoirDisplayName = "圣咏团成员";
    private const string GregoriusOrganDisplayName = "管风琴";
    private readonly string _legacyRoot;
    private string _sourcePath = string.Empty;
    private string _fileName = string.Empty;
    private string _mainEnemyName = string.Empty;
    private string _mainEnemyImagePath = string.Empty;
    private string _commonName = string.Empty;
    private string? _currentSourceDirectory;
    private Bitmap? _mainEnemyIcon;
    private double _mainEnemyPreviewImageWidth = 325;
    private string _armorType = ArmorTypeLabels[0];
    private double _battleTimeSeconds = 240;
    private double _initialCostDelaySeconds = 2;
    private bool _isUnrestrictedBattle;
    private string _newOtherUnitName = string.Empty;
    private string _newOtherUnitKind = OtherUnitKindLabels[0];
    private string _note = string.Empty;
    private string _mechanicsJson = EnemyMechanicsCodec.DefaultJson;
    private StageSpecialMechanicOption _selectedSpecialMechanic = StageMechanicsCodec.Find(StageMechanicsCodec.None);
    private bool _isLoadingMechanicTemplate;
    private string _saveStatus = string.Empty;

    public EnemyEditorViewModel(EnemyProfile profile, string sourcePath, string legacyRoot)
    {
        _legacyRoot = legacyRoot;
        SourcePath = sourcePath;
        LoadFromProfile(profile);
        SaveCommand = new RelayCommand(Save);
        ResetCommand = new RelayCommand(ResetToDefaults);
        AddOtherUnitCommand = new RelayCommand(AddOtherUnit);
        ClearOtherUnitsCommand = new RelayCommand(ClearOtherUnits);
    }

    public static EnemyEditorViewModel CreateDefault(string legacyRoot) =>
        new(CreateDefaultProfile(), string.Empty, legacyRoot);

    public IReadOnlyList<string> ArmorTypeOptions { get; } = ArmorTypeLabels;

    public IReadOnlyList<string> OtherUnitKindOptions { get; } = OtherUnitKindLabels;

    public IReadOnlyList<StageSpecialMechanicOption> SpecialMechanicOptions { get; } = StageMechanicsCodec.Options;

    public ObservableCollection<EnemyOtherUnitEditorItemViewModel> OtherUnits { get; } = [];

    public IRelayCommand SaveCommand { get; }

    public IRelayCommand ResetCommand { get; }

    public IRelayCommand AddOtherUnitCommand { get; }

    public IRelayCommand ClearOtherUnitsCommand { get; }

    public string SaveDirectory => WorkspacePaths.StageFiles;

    public string SavePath => Path.Combine(SaveDirectory, EffectiveFileName + ".json");

    public string SourcePath
    {
        get => _sourcePath;
        private set => SetProperty(ref _sourcePath, value ?? string.Empty);
    }

    public string FileName
    {
        get => _fileName;
        set
        {
            if (SetProperty(ref _fileName, value ?? string.Empty))
            {
                OnPropertyChanged(nameof(SavePath));
            }
        }
    }

    public string MainEnemyName
    {
        get => _mainEnemyName;
        set
        {
            if (SetProperty(ref _mainEnemyName, value ?? string.Empty))
            {
                OnPropertyChanged(nameof(SavePath));
            }
        }
    }

    public string MainEnemyImagePath
    {
        get => _mainEnemyImagePath;
        set
        {
            if (SetProperty(ref _mainEnemyImagePath, value ?? string.Empty))
            {
                RefreshMainEnemyIcon();
            }
        }
    }

    public string CommonName
    {
        get => _commonName;
        set => SetProperty(ref _commonName, value ?? string.Empty);
    }

    public Bitmap? MainEnemyIcon
    {
        get => _mainEnemyIcon;
        private set => SetProperty(ref _mainEnemyIcon, value);
    }

    public double MainEnemyPreviewImageWidth
    {
        get => _mainEnemyPreviewImageWidth;
        private set => SetProperty(ref _mainEnemyPreviewImageWidth, value);
    }

    public void SetMainEnemyImagePath(string path) =>
        MainEnemyImagePath = ImportImageAndGetPortablePath(path);

    public string ArmorType
    {
        get => _armorType;
        set => SetProperty(ref _armorType, value ?? ArmorTypeLabels[0]);
    }

    public double BattleTimeSeconds
    {
        get => _battleTimeSeconds;
        set
        {
            if (SetProperty(ref _battleTimeSeconds, Math.Clamp(value, 1, 3600)) &&
                InitialCostDelaySeconds > _battleTimeSeconds)
            {
                InitialCostDelaySeconds = _battleTimeSeconds;
            }
        }
    }

    public double InitialCostDelaySeconds
    {
        get => _initialCostDelaySeconds;
        set
        {
            if (SetProperty(ref _initialCostDelaySeconds, Math.Clamp(value, 0, BattleTimeSeconds)))
            {
                OnPropertyChanged(nameof(InitialCostDelayText));
            }
        }
    }

    public string InitialCostDelayText
    {
        get => $"{InitialCostDelaySeconds:0.000}s";
        set
        {
            var text = (value ?? string.Empty).Trim().TrimEnd('s', 'S');
            if (double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var seconds) ||
                double.TryParse(text, out seconds))
            {
                InitialCostDelaySeconds = seconds;
            }
            else
            {
                OnPropertyChanged();
            }
        }
    }

    public bool IsUnrestrictedBattle
    {
        get => _isUnrestrictedBattle;
        set => SetProperty(ref _isUnrestrictedBattle, value);
    }

    public string NewOtherUnitName
    {
        get => _newOtherUnitName;
        set => SetProperty(ref _newOtherUnitName, value ?? string.Empty);
    }

    public string NewOtherUnitKind
    {
        get => _newOtherUnitKind;
        set => SetProperty(ref _newOtherUnitKind, value ?? OtherUnitKindLabels[0]);
    }

    public string Note
    {
        get => _note;
        set => SetProperty(ref _note, value ?? string.Empty);
    }

    public string MechanicsJson
    {
        get => _mechanicsJson;
        set => SetProperty(ref _mechanicsJson, value ?? StageMechanicsCodec.DefaultJson);
    }

    public StageSpecialMechanicOption SelectedSpecialMechanic
    {
        get => _selectedSpecialMechanic;
        set
        {
            var next = value ?? StageMechanicsCodec.Find(StageMechanicsCodec.None);
            var previousId = _selectedSpecialMechanic.Id;
            if (SetProperty(ref _selectedSpecialMechanic, next) &&
                !_isLoadingMechanicTemplate)
            {
                if (previousId == StageMechanicsCodec.ChokmahFireDragon &&
                    next.Id != StageMechanicsCodec.ChokmahFireDragon)
                {
                    RemoveTemplateGeneratedBallistaControlDevice();
                }
                if (previousId == StageMechanicsCodec.GregoriusLu &&
                    next.Id != StageMechanicsCodec.GregoriusLu)
                {
                    RemoveTemplateGeneratedGregoriusUnits();
                }
                MechanicsJson = StageMechanicsCodec.CreateTemplate(_selectedSpecialMechanic.Id);
                ApplyMechanicTemplateDefaults(_selectedSpecialMechanic.Id);
            }
        }
    }

    public string SaveStatus
    {
        get => _saveStatus;
        private set => SetProperty(ref _saveStatus, value ?? string.Empty);
    }

    public void LoadFromFile(string path)
    {
        try
        {
            var profile = JsonSerializer.Deserialize<EnemyProfile>(
                File.ReadAllText(path),
                EnemyMechanicsCodec.JsonOptions) ?? throw new InvalidOperationException("文件内容为空");
            SourcePath = path;
            _currentSourceDirectory = Path.GetDirectoryName(path);
            LoadFromProfile(profile);
            SaveStatus = $"已读取敌人/关卡文件：{path}{BatLAppVersion.BuildMismatchNotice(profile.AppVersion)}";
        }
        catch (Exception ex)
        {
            SaveStatus = $"读取失败：{ex.Message}";
        }
    }

    private void Save()
    {
        try
        {
            if (!StageMechanicsCodec.TryParse(MechanicsJson, out _, out var mechanicsError))
            {
                SaveStatus = $"保存失败：关卡机制 JSON 无效：{mechanicsError}";
                return;
            }

            MainEnemyImagePath = ImportImageAndGetPortablePath(MainEnemyImagePath);
            Directory.CreateDirectory(SaveDirectory);
            var path = SavePath;
            File.WriteAllText(path, JsonSerializer.Serialize(ToProfile(), EnemyMechanicsCodec.JsonOptions));
            SourcePath = path;
            SaveStatus = $"保存成功：{path}";
        }
        catch (Exception ex)
        {
            SaveStatus = $"保存失败：{ex.Message}";
        }
    }

    private void ResetToDefaults()
    {
        SourcePath = string.Empty;
        LoadFromProfile(CreateDefaultProfile());
        SaveStatus = "已重置敌人/关卡信息";
    }

    private void AddOtherUnit()
    {
        var name = NewOtherUnitName.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            SaveStatus = "添加失败：其他单位名称不能为空";
            return;
        }

        OtherUnits.Add(new EnemyOtherUnitEditorItemViewModel(
            name,
            FromOtherUnitKindLabel(NewOtherUnitKind),
            RemoveOtherUnit));
        NewOtherUnitName = string.Empty;
        SaveStatus = $"已添加其他单位：{name}";
    }

    private void RemoveOtherUnit(EnemyOtherUnitEditorItemViewModel item)
    {
        if (OtherUnits.Remove(item))
        {
            SaveStatus = $"已删除其他单位：{item.Name}";
        }
    }

    private void ClearOtherUnits()
    {
        OtherUnits.Clear();
        SaveStatus = "已清空其他单位";
    }

    private void ApplyMechanicTemplateDefaults(string templateId)
    {
        switch (templateId)
        {
            case StageMechanicsCodec.TheFuryOfSet:
                MainEnemyName = "赛特之怒";
                BattleTimeSeconds = 270;
                break;
            case StageMechanicsCodec.ChokmahFireDragon:
                MainEnemyName = "获刻玛（火龙）";
                BattleTimeSeconds = 300;
                if (!OtherUnits.Any(item => IsBallistaControlDeviceName(item.Name)))
                {
                    OtherUnits.Add(new EnemyOtherUnitEditorItemViewModel(
                        BallistaControlDeviceDisplayName,
                        StageOtherUnitKind.Enemy,
                        RemoveOtherUnit,
                        isTemplateGenerated: true,
                        id: "ballista_control_device"));
                }

                break;
            case StageMechanicsCodec.GregoriusLu:
                MainEnemyName = "格里高利 LU";
                BattleTimeSeconds = 240;
                IsUnrestrictedBattle = false;
                AddTemplateUnitIfMissing(GregoriusChoirDisplayName, "gregorius_lu_choir");
                AddTemplateUnitIfMissing(GregoriusOrganDisplayName, "gregorius_lu_organ");
                break;
        }
    }

    private void AddTemplateUnitIfMissing(string displayName, string id)
    {
        if (OtherUnits.Any(item => string.Equals(item.Name, displayName, StringComparison.Ordinal)))
        {
            return;
        }

        OtherUnits.Add(new EnemyOtherUnitEditorItemViewModel(
            displayName,
            StageOtherUnitKind.Enemy,
            RemoveOtherUnit,
            isTemplateGenerated: true,
            id: id));
    }

    private void RemoveTemplateGeneratedBallistaControlDevice()
    {
        var generated = OtherUnits
            .Where(item => item.IsTemplateGenerated && IsBallistaControlDeviceName(item.Name))
            .ToArray();
        foreach (var item in generated)
        {
            OtherUnits.Remove(item);
        }
    }

    private void RemoveTemplateGeneratedGregoriusUnits()
    {
        var generated = OtherUnits
            .Where(item => item.IsTemplateGenerated &&
                           item.Name is GregoriusChoirDisplayName or GregoriusOrganDisplayName)
            .ToArray();
        foreach (var item in generated)
        {
            OtherUnits.Remove(item);
        }
    }

    private static bool IsBallistaControlDeviceName(string? name) =>
        string.Equals(name?.Trim(), BallistaControlDeviceName, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(name?.Trim(), BallistaControlDeviceDisplayName, StringComparison.Ordinal);

    private EnemyProfile ToProfile() => new()
    {
        AppVersion = BatLAppVersion.Current,
        FileName = EffectiveFileName,
        MainEnemyName = MainEnemyName.Trim(),
        MainEnemyImagePath = MainEnemyImagePath,
        CommonName = CommonName.Trim(),
        ArmorType = ArmorType,
        BattleTimeSeconds = BattleTimeSeconds,
        InitialCostDelaySeconds = InitialCostDelaySeconds,
        IsUnrestrictedBattle = IsUnrestrictedBattle,
        OtherUnits = OtherUnits
            .Select(item => item.ToProfile())
            .Where(item => !string.IsNullOrWhiteSpace(item.Name))
            .ToList(),
        Note = Note,
        MechanicsJson = string.IsNullOrWhiteSpace(MechanicsJson) ? StageMechanicsCodec.DefaultJson : MechanicsJson,
        SpecialMechanicId = SelectedSpecialMechanic.Id
    };

    private void LoadFromProfile(EnemyProfile profile)
    {
        FileName = profile.FileName;
        MainEnemyName = profile.MainEnemyName;
        MainEnemyImagePath = profile.MainEnemyImagePath;
        CommonName = profile.CommonName;
        ArmorType = ArmorTypeLabels.Contains(profile.ArmorType, StringComparer.Ordinal)
            ? profile.ArmorType
            : ArmorTypeLabels[0];
        BattleTimeSeconds = profile.BattleTimeSeconds <= 0 ? 240 : profile.BattleTimeSeconds;
        InitialCostDelaySeconds = Math.Clamp(profile.InitialCostDelaySeconds, 0, BattleTimeSeconds);
        IsUnrestrictedBattle = profile.IsUnrestrictedBattle;
        Note = profile.Note;
        _isLoadingMechanicTemplate = true;
        MechanicsJson = string.IsNullOrWhiteSpace(profile.MechanicsJson)
            ? StageMechanicsCodec.DefaultJson
            : profile.MechanicsJson;
        var detectedTemplate = StageMechanicsCodec.Find(profile.SpecialMechanicId);
        SelectedSpecialMechanic = detectedTemplate.Id == StageMechanicsCodec.None
            ? StageMechanicsCodec.Find(StageMechanicsCodec.DetectTemplateId(MechanicsJson))
            : detectedTemplate;
        _isLoadingMechanicTemplate = false;
        OtherUnits.Clear();
        foreach (var unit in profile.OtherUnits)
        {
            var isTemplateGenerated = unit.IsTemplateGenerated ||
                                      SelectedSpecialMechanic.Id == StageMechanicsCodec.ChokmahFireDragon &&
                                      IsBallistaControlDeviceName(unit.Name) ||
                                      SelectedSpecialMechanic.Id == StageMechanicsCodec.GregoriusLu &&
                                      unit.Name is GregoriusChoirDisplayName or GregoriusOrganDisplayName;
            OtherUnits.Add(new EnemyOtherUnitEditorItemViewModel(
                unit.Name,
                unit.Kind,
                RemoveOtherUnit,
                isTemplateGenerated,
                unit.Id));
        }
        OnPropertyChanged(nameof(SavePath));
    }

    private string EffectiveFileName
    {
        get
        {
            var basis = string.IsNullOrWhiteSpace(FileName) ? MainEnemyName : FileName;
            var sanitized = SanitizeFileName(basis);
            return string.IsNullOrWhiteSpace(sanitized) ? "new_enemy_profile" : sanitized;
        }
    }

    private static string SanitizeFileName(string value)
    {
        var trimmed = value.Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            return string.Empty;
        }

        var invalid = Regex.Escape(new string(Path.GetInvalidFileNameChars()));
        return Regex.Replace(trimmed, $"[{invalid}]+", "_");
    }

    private void RefreshMainEnemyIcon()
    {
        MainEnemyIcon = null;
        MainEnemyPreviewImageWidth = 325;
        var path = ResolveImagePath(MainEnemyImagePath);
        if (path is null)
        {
            return;
        }

        try
        {
            MainEnemyIcon = new Bitmap(path);
            if (MainEnemyIcon.PixelSize.Height > 0)
            {
                MainEnemyPreviewImageWidth =
                    100d * MainEnemyIcon.PixelSize.Width / MainEnemyIcon.PixelSize.Height;
            }
        }
        catch
        {
            MainEnemyIcon = null;
        }
    }

    private string? ResolveImagePath(string? imagePath)
    {
        if (string.IsNullOrWhiteSpace(imagePath))
        {
            return null;
        }

        var candidates = Path.IsPathFullyQualified(imagePath)
            ? new[] { imagePath }
            : new[]
            {
                Path.Combine(WorkspacePaths.Root, imagePath),
                Path.Combine(_currentSourceDirectory ?? string.Empty, imagePath)
            };
        return candidates.FirstOrDefault(File.Exists);
    }

    private static string ImportImageAndGetPortablePath(string? imagePath)
    {
        if (string.IsNullOrWhiteSpace(imagePath))
        {
            return string.Empty;
        }

        var normalized = imagePath.Trim()
            .Replace('\\', Path.DirectorySeparatorChar)
            .Replace('/', Path.DirectorySeparatorChar);
        if (!Path.IsPathFullyQualified(normalized))
        {
            return normalized.StartsWith($".{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                ? normalized[2..]
                : normalized;
        }

        var fullPath = Path.GetFullPath(normalized);
        var relative = Path.GetRelativePath(WorkspacePaths.Root, fullPath);
        if (!relative.Equals("..", StringComparison.Ordinal) &&
            !relative.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
        {
            return relative;
        }

        if (!File.Exists(fullPath))
        {
            return fullPath;
        }

        Directory.CreateDirectory(WorkspacePaths.EnemyIcons);
        var destination = Path.Combine(WorkspacePaths.EnemyIcons, Path.GetFileName(fullPath));
        if (!destination.Equals(fullPath, StringComparison.OrdinalIgnoreCase))
        {
            File.Copy(fullPath, destination, overwrite: true);
        }
        return Path.GetRelativePath(WorkspacePaths.Root, destination);
    }

    private static EnemyProfile CreateDefaultProfile() => new()
    {
        AppVersion = BatLAppVersion.Current,
        FileName = "new_enemy_profile",
        MainEnemyName = "新敌人",
        ArmorType = ArmorTypeLabels[0],
        BattleTimeSeconds = 240,
        InitialCostDelaySeconds = 2,
        IsUnrestrictedBattle = false,
        MechanicsJson = StageMechanicsCodec.DefaultJson,
        SpecialMechanicId = StageMechanicsCodec.None
    };

    public static string ToOtherUnitKindLabel(StageOtherUnitKind kind) => kind switch
    {
        StageOtherUnitKind.NeutralDevice => "中立装置",
        StageOtherUnitKind.Ally => "其他我方单位",
        _ => "敌人"
    };

    public static StageOtherUnitKind FromOtherUnitKindLabel(string label) => label switch
    {
        "中立装置" => StageOtherUnitKind.NeutralDevice,
        "其他我方单位" => StageOtherUnitKind.Ally,
        _ => StageOtherUnitKind.Enemy
    };

    public static readonly string[] OtherUnitKindLabels = ["敌人", "中立装置", "其他我方单位"];

    private static readonly string[] ArmorTypeLabels = ["轻装甲", "重装甲", "复合装甲", "特殊装甲", "弹性装甲", "无"];
}
