using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Encodings.Web;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using BATL2.Core.Domain;
using BATL2.Core.Import;
using BATL2.Core.TextAxis;
using BATL2.Core.Timeline;
using BATL2.Desktop.Services;

namespace BATL2.Desktop.ViewModels;

public sealed class MissionPageViewModel : ViewModelBase
{
    private static readonly double[] NormalBattleMaxCosts = [10.0, 10.5, 11.0];
    private static readonly double[] UnrestrictedBattleMaxCosts = [20.0, 20.5, 21.0, 21.5, 22.0];

    private MissionPlan _plan;
    private string _sourcePath;
    private string _stageSourcePath = string.Empty;
    private string _selectedStudentId = string.Empty;
    private readonly List<TargetOptionViewModel> _targetOptions = [];
    private readonly ObservableCollection<TargetOptionViewModel> _selectedTimelineTargetOptions = [];
    private readonly ObservableCollection<MissionStudentChoiceViewModel> _studentSkillChoices = [];
    private readonly ObservableCollection<InitialCardOrderStudentViewModel> _initialCardOrderStudents = [];
    private readonly ObservableCollection<ExOptionChoiceViewModel> _exOptionChoices = [];
    private readonly ObservableCollection<ExEffectChoiceViewModel> _exEffectChoices = [];
    private readonly List<UnitRef> _exEffectTargets = [];
    private TargetOptionViewModel? _selectedTargetOption;
    private ExOptionChoiceViewModel? _selectedExOption;
    private ExEffectChoiceViewModel? _selectedExEffect;
    private bool _isSettingDefaultTargetOption;
    private bool _selectedTargetIsAutomaticDefault = true;
    private ExOptionChoiceViewModel? _selectedTimelineExOption;
    private TargetOptionViewModel? _selectedTimelineTargetOption;
    private bool _selectedTimelineUseCopiedCard;
    private string _newOtherUnitName = string.Empty;
    private bool _hideOtherUnits;
    private double _skillTimeSeconds;
    private int _skillExCost;
    private bool _skillUseCopiedCard;
    private string _operationStatus = string.Empty;
    private double _snapSeconds = 1.0;
    private string _status = string.Empty;
    private string _summary = string.Empty;
    private string _costPreview = string.Empty;
    private TimelineViewModel _timeline = new(1, 10, [], []);
    private readonly Stack<TimelineEditSnapshot> _undoSkillSnapshots = [];
    private readonly Stack<TimelineEditSnapshot> _redoSkillSnapshots = [];
    private TimelineEditSnapshot? _dragStartSnapshot;
    private string? _selectedTimelineSkillId;
    private string? _selectedTimelineEventId;
    private string? _selectedCostCheckpointId;
    private string? _selectedDirectCostChangeId;
    private TimelineSelectionKind _selectedTimelineKind;
    private string _selectedTimelineTitle = string.Empty;
    private string _selectedTimelineTimeText = string.Empty;
    private string _selectedTimelineEndTimeText = string.Empty;
    private string _selectedTimelineValueText = string.Empty;
    private string _selectedTimelineNote = string.Empty;
    private bool _isLoadingSelectedTimelineEditor;
    private bool _selectedTimelineCostEditorTouched;
    private bool _selectedTimelineHasCostManualOverride;
    private string _selectedTimelineCostTextOnFocus = string.Empty;
    private double _eventStartSeconds;
    private double _eventEndSeconds;
    private string _eventNote = string.Empty;
    private readonly ObservableCollection<StageMechanicChoiceViewModel> _stageMechanicChoices = [];
    private readonly ObservableCollection<TargetOptionViewModel> _stageMechanicTargetOptions = [];
    private StageMechanicChoiceViewModel? _selectedStageMechanicChoice;
    private TargetOptionViewModel? _selectedStageMechanicTargetOption;
    private string? _selectedStageMechanicChangeId;
    private string? _selectedStudentMechanicTriggerId;
    private double _stageMechanicPointTimeSeconds;
    private double _stageMechanicIntervalStartSeconds;
    private double _stageMechanicIntervalEndSeconds;
    private string _stageMechanicNote = string.Empty;
    private readonly ObservableCollection<StudentMechanicTriggerChoiceViewModel> _studentMechanicTriggerChoices = [];
    private StudentMechanicTriggerChoiceViewModel? _selectedStudentMechanicTriggerChoice;
    private double _studentMechanicTriggerTimeSeconds;
    private string _studentMechanicTriggerNote = string.Empty;
    private double _recoveryNodeTimeSeconds;
    private double _recoveryPerSecond = 0.42;
    private int _recoveryUnitCount;
    private int _recoveryFlatAmount;
    private double _recoveryPercent;
    private int _recoveryResult;
    private bool _isUpdatingRecoveryFormula;
    private double _directChangeTimeSeconds;
    private double _directChangeAmount;
    private string _directChangeNote = string.Empty;
    private string _textAxisImportText = string.Empty;
    private bool _textAxisUseLlm = true;
    private string _textAxisModel = "deepseek-v4-flash";
    private string _textAxisApiKey = string.Empty;
    private bool _textAxisRememberApiKey;
    private string _textAxisImportStatus = string.Empty;
    private string _textAxisImportSummary = string.Empty;
    private string _textAxisDebugUserInput = string.Empty;
    private string _textAxisDebugModelOutput = string.Empty;
    private string _textAxisAdditionalInstructions = string.Empty;
    private string _textAxisPreprocessSourceText = string.Empty;
    private string _textAxisConfirmedPreprocessSourceText = string.Empty;
    private bool _textAxisImportIsBusy;
    private readonly ObservableCollection<TextAxisImportPreviewItemViewModel> _textAxisImportPreviewItems = [];
    private readonly ObservableCollection<TextAxisAliasMappingViewModel> _textAxisAliasMappings = [];

    public MissionPageViewModel(MissionPlan plan, string sourcePath = "")
    {
        using var operation = DiagnosticLog.Begin(
            "MissionPageViewModel.ctor",
            $"source={sourcePath}; students={plan.Students.Count}; skills={plan.SkillCasts.Count}; events={plan.Events.Count}");
        _plan = plan;
        DiagnosticLog.Write("MissionPageViewModel.ctor: EnsureStageProfileSnapshot");
        EnsureStageProfileSnapshot();
        DiagnosticLog.Write("MissionPageViewModel.ctor: EnsureTimelineObjectIds");
        EnsureTimelineObjectIds();
        _sourcePath = sourcePath;
        _selectedStudentId = plan.Students.FirstOrDefault()?.Id ?? string.Empty;
        _skillExCost = plan.Students.FirstOrDefault()?.ExCost ?? 0;
        DiagnosticLog.Write("MissionPageViewModel.ctor: RebuildStudentSkillChoices");
        RebuildStudentSkillChoices();
        DiagnosticLog.Write("MissionPageViewModel.ctor: EnsureInitialCardOrder");
        EnsureInitialCardOrder(autoConfigureIfEmpty: true);
        DiagnosticLog.Write("MissionPageViewModel.ctor: RebuildTargetOptions");
        RebuildTargetOptions(selectDefault: true);
        DiagnosticLog.Write("MissionPageViewModel.ctor: RebuildStageMechanicChoices");
        RebuildStageMechanicChoices();
        RebuildStudentMechanicTriggerChoices();
        DiagnosticLog.Write("MissionPageViewModel.ctor: InitializeCountdownInputs");
        InitializeCountdownInputs();
        DiagnosticLog.Write("MissionPageViewModel.ctor: LoadTextAxisApiKeySettings");
        LoadTextAxisApiKeySettings();
        DiagnosticLog.Write("MissionPageViewModel.ctor: ResetRecoveryFormula");
        ResetRecoveryFormula();
        DiagnosticLog.Write("MissionPageViewModel.ctor: RefreshComputedViews");
        RefreshComputedViews();
    }

    private void EnsureStageProfileSnapshot()
    {
        if (_plan.StageProfileSnapshot is not null)
        {
            return;
        }

        _plan.StageProfileSnapshot = new EnemyProfile
        {
            AppVersion = BatLAppVersion.Current,
            FileName = string.IsNullOrWhiteSpace(_plan.MainEnemy?.DisplayName)
                ? "embedded_stage"
                : _plan.MainEnemy.DisplayName,
            MainEnemyName = _plan.MainEnemy?.DisplayName ?? string.Empty,
            MainEnemyImagePath = _plan.MainEnemy?.ImagePath ?? string.Empty,
            CommonName = _plan.MainEnemy?.CommonName ?? string.Empty,
            BattleTimeSeconds = _plan.Duration.TotalSeconds,
            InitialCostDelaySeconds = _plan.InitialCostDelay.TotalSeconds,
            IsUnrestrictedBattle = _plan.IsUnrestrictedBattle,
            OtherUnits = _plan.OtherUnits.Select(unit => new StageOtherUnitProfile
            {
                Id = unit.Id,
                Name = unit.DisplayName,
                Kind = StageOtherUnitKind.Enemy
            }).ToList(),
            MechanicsJson = _plan.StageMechanicsJson,
            SpecialMechanicId = StageMechanicsCodec.DetectTemplateId(_plan.StageMechanicsJson)
        };
    }

    public string SourcePath
    {
        get => _sourcePath;
        private set => SetProperty(ref _sourcePath, value);
    }

    public string SaveDirectory => WorkspacePaths.PlanFiles;

    public string StudentExportDirectory => WorkspacePaths.StudentFiles;

    public string GetDefaultStudentExportDirectory(DateTime? timestamp = null) =>
        Path.Combine(
            StudentExportDirectory,
            "export_" + (timestamp ?? DateTime.Now).ToString("yyyyMMdd_HHmm", CultureInfo.InvariantCulture));

    public string MissionSavePath
    {
        get
        {
            var fileName = Path.GetFileNameWithoutExtension(string.IsNullOrWhiteSpace(MissionFileName) ? "mission" : MissionFileName);
            foreach (var invalidCharacter in Path.GetInvalidFileNameChars())
            {
                fileName = fileName.Replace(invalidCharacter, '_');
            }
            return Path.Combine(SaveDirectory, fileName + ".json");
        }
    }

    public string MissionFileName
    {
        get => _plan.Title;
        set
        {
            var normalized = value ?? string.Empty;
            if (_plan.Title == normalized)
            {
                return;
            }

            _plan.Title = normalized;
            RefreshComputedViews();
            OnPropertyChanged();
            OnPropertyChanged(nameof(MissionSavePath));
        }
    }

    public string StageSourcePath => _stageSourcePath;

    public string StageInformationText
    {
        get
        {
            var stage = _plan.StageProfileSnapshot;
            if (stage is null)
            {
                return "未载入关卡文件";
            }

            var battleType = stage.IsUnrestrictedBattle ? "制约解除决战" : "一般战斗";
            var units = stage.OtherUnits.Count == 0
                ? "无"
                : string.Join("、", stage.OtherUnits.Select(unit => unit.Name));
            var template = StageMechanicsCodec.Find(stage.SpecialMechanicId).Label;
            var mechanismNames = StageMechanicsCodec.TryParse(stage.MechanicsJson, out var mechanics, out _)
                ? mechanics.Rules
                    .Select(rule => rule.DisplayName)
                    .Where(name => !string.IsNullOrWhiteSpace(name))
                    .Distinct(StringComparer.Ordinal)
                    .ToArray()
                : [];
            var mechanisms = mechanismNames.Length == 0 ? "无" : string.Join("、", mechanismNames);
            return
                $"关卡文件：{stage.FileName}\n" +
                $"主敌人：{stage.MainEnemyName}｜护甲属性：{stage.ArmorType}\n" +
                $"战斗时间：{stage.BattleTimeSeconds:0.###}s｜初始回费延迟：{stage.InitialCostDelaySeconds:0.000}s｜战斗类型：{battleType}\n" +
                $"其他单位：{units}\n" +
                $"机制模板：{template}｜特殊机制：{mechanisms}";
        }
    }

    public void LoadStageProfile(string path)
    {
        try
        {
            var loaded = JsonSerializer.Deserialize<EnemyProfile>(
                File.ReadAllText(path),
                EnemyMechanicsCodec.JsonOptions) ?? throw new InvalidDataException("关卡文件内容为空");
            var normalizedUnits = loaded.OtherUnits
                .Where(unit => !string.IsNullOrWhiteSpace(unit.Name))
                .Select((unit, index) => new StageOtherUnitProfile
                {
                    Id = string.IsNullOrWhiteSpace(unit.Id) ? $"stage-unit-{index + 1}" : unit.Id,
                    Name = unit.Name.Trim(),
                    Kind = unit.Kind,
                    IsTemplateGenerated = unit.IsTemplateGenerated
                })
                .ToList();
            var stage = new EnemyProfile
            {
                AppVersion = loaded.AppVersion,
                SchemaVersion = loaded.SchemaVersion,
                FileName = string.IsNullOrWhiteSpace(loaded.FileName)
                    ? Path.GetFileNameWithoutExtension(path)
                    : loaded.FileName,
                MainEnemyName = loaded.MainEnemyName,
                MainEnemyImagePath = loaded.MainEnemyImagePath,
                CommonName = loaded.CommonName,
                ArmorType = loaded.ArmorType,
                BattleTimeSeconds = Math.Clamp(loaded.BattleTimeSeconds, 1, 3600),
                InitialCostDelaySeconds = Math.Clamp(
                    loaded.InitialCostDelaySeconds,
                    0,
                    Math.Clamp(loaded.BattleTimeSeconds, 1, 3600)),
                IsUnrestrictedBattle = loaded.IsUnrestrictedBattle,
                OtherUnits = normalizedUnits,
                Note = loaded.Note,
                MechanicsJson = string.IsNullOrWhiteSpace(loaded.MechanicsJson)
                    ? StageMechanicsCodec.DefaultJson
                    : loaded.MechanicsJson,
                SpecialMechanicId = StageMechanicsCodec.Find(loaded.SpecialMechanicId).Id == StageMechanicsCodec.None
                    ? StageMechanicsCodec.DetectTemplateId(loaded.MechanicsJson)
                    : StageMechanicsCodec.Find(loaded.SpecialMechanicId).Id
            };
            if (!StageMechanicsCodec.TryParse(stage.MechanicsJson, out _, out var mechanicsError))
            {
                throw new InvalidDataException($"关卡机制 JSON 无效：{mechanicsError}");
            }

            ApplyStageProfile(stage);
            _stageSourcePath = path;
            OnPropertyChanged(nameof(StageSourcePath));
            OnPropertyChanged(nameof(StageInformationText));
            OperationStatus = $"已读取关卡文件：{path}{BatLAppVersion.BuildMismatchNotice(loaded.AppVersion)}";
        }
        catch (Exception ex)
        {
            OperationStatus = $"读取关卡文件失败：{ex.Message}";
        }
    }

    private void ApplyStageProfile(EnemyProfile stage)
    {
        var oldUnitNames = _plan.OtherUnits.ToDictionary(unit => unit.Id, unit => unit.DisplayName, StringComparer.Ordinal);
        var newUnits = stage.OtherUnits
            .Select(unit => new EnemySnapshot(unit.Id, unit.Name))
            .ToArray();
        var newUnitsByName = newUnits
            .GroupBy(unit => unit.DisplayName, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);

        _plan.StageProfileSnapshot = stage;
        _plan.Duration = TimeTick.FromSeconds(stage.BattleTimeSeconds);
        _plan.InitialCostDelay = TimeTick.FromSeconds(stage.InitialCostDelaySeconds);
        _plan.IsUnrestrictedBattle = stage.IsUnrestrictedBattle;
        _plan.MaxCost = stage.IsUnrestrictedBattle ? 20 : 10;
        _plan.MainEnemy = EnemySnapshot.Main(stage.MainEnemyName, stage.MainEnemyImagePath, stage.CommonName);
        _plan.StageMechanicsJson = stage.MechanicsJson;
        _plan.OtherUnits.Clear();
        _plan.OtherUnits.AddRange(newUnits);
        for (var index = 0; index < _plan.SkillCasts.Count; index++)
        {
            var skill = _plan.SkillCasts[index];
            var clampedTime = new TimeTick(Math.Min(skill.CastTime.Value, _plan.Duration.Value));
            var target = skill.Target;
            if (target.Kind == UnitKind.OtherUnit && oldUnitNames.TryGetValue(target.Id, out var oldName))
            {
                target = newUnitsByName.TryGetValue(oldName, out var replacement)
                    ? UnitRef.OtherUnit(replacement.Id)
                    : UnitRef.MainEnemy(_plan.MainEnemy.Id);
            }
            var effectTargets = MapEffectTargets(skill.EffectTargets, effectTarget =>
            {
                if (effectTarget.Kind != UnitKind.OtherUnit || !oldUnitNames.TryGetValue(effectTarget.Id, out var effectOldName))
                {
                    return effectTarget;
                }
                return newUnitsByName.TryGetValue(effectOldName, out var replacement)
                    ? UnitRef.OtherUnit(replacement.Id)
                    : UnitRef.MainEnemy(_plan.MainEnemy.Id);
            });
            _plan.SkillCasts[index] = skill with { CastTime = clampedTime, Target = target, EffectTargets = effectTargets };
        }
        _plan.StageMechanicChanges.Clear();
        _plan.SuppressedAutomaticStageMechanicIds.Clear();
        StageMechanicRuntime.Synchronize(_plan);
        ResetDefaultCostTimeline();
        RebuildTargetOptions(selectDefault: true);
        RebuildStageMechanicChoices();
        InitializeCountdownInputs();
        NotifyEditableProperties();
        RefreshComputedViews();
    }

    public int MissionDurationSeconds
    {
        get => (int)Math.Round(_plan.Duration.TotalSeconds);
        set
        {
            var clamped = Math.Clamp(value, 1, 600);
            if (MissionDurationSeconds == clamped)
            {
                return;
            }

            _plan.Duration = TimeTick.FromSeconds(clamped);
            if (_plan.InitialCostDelay.TotalSeconds > clamped)
            {
                _plan.InitialCostDelay = TimeTick.FromSeconds(clamped);
            }
            ResetDefaultCostTimeline();
            SkillTimeSeconds = Math.Min(SkillTimeSeconds, clamped);
            EventStartSeconds = Math.Min(EventStartSeconds, clamped);
            EventEndSeconds = Math.Min(EventEndSeconds, clamped);
            RecoveryNodeTimeSeconds = Math.Min(RecoveryNodeTimeSeconds, clamped);
            DirectChangeTimeSeconds = Math.Min(DirectChangeTimeSeconds, clamped);
            RefreshComputedViews();
            OnPropertyChanged();
            OnPropertyChanged(nameof(MissionDurationDisplay));
            OnPropertyChanged(nameof(InitialCostDelaySeconds));
            OnPropertyChanged(nameof(InitialCostDelayDisplay));
            OnPropertyChanged(nameof(SkillTimeSeconds));
            OnPropertyChanged(nameof(EventStartSeconds));
            OnPropertyChanged(nameof(EventEndSeconds));
            OnPropertyChanged(nameof(RecoveryNodeTimeSeconds));
            OnPropertyChanged(nameof(DirectChangeTimeSeconds));
        }
    }

    public string MissionDurationDisplay => TimeDisplayFormatter.Format(MissionDurationSeconds);

    public int InitialCostDelaySeconds
    {
        get => (int)Math.Round(_plan.InitialCostDelay.TotalSeconds);
        set
        {
            var clamped = Math.Clamp(value, 0, Math.Min(60, MissionDurationSeconds));
            if (InitialCostDelaySeconds == clamped)
            {
                return;
            }

            _plan.InitialCostDelay = TimeTick.FromSeconds(clamped);
            ResetDefaultCostTimeline();
            RefreshComputedViews();
            OnPropertyChanged();
            OnPropertyChanged(nameof(InitialCostDelayDisplay));
        }
    }

    public string InitialCostDelayDisplay => TimeDisplayFormatter.Format(InitialCostDelaySeconds);

    public string EnemyName
    {
        get => _plan.MainEnemy?.DisplayName ?? string.Empty;
        set
        {
            var normalized = value ?? string.Empty;
            if (EnemyName == normalized)
            {
                return;
            }

            _plan.MainEnemy = new EnemySnapshot(
                _plan.MainEnemy?.Id ?? "main-enemy",
                normalized,
                _plan.MainEnemy?.ImagePath ?? string.Empty,
                _plan.MainEnemy?.CommonName ?? string.Empty);
            RebuildTargetOptions();
            RefreshComputedViews();
            OnPropertyChanged();
        }
    }

    public bool IsUnrestrictedBattle
    {
        get => _plan.IsUnrestrictedBattle;
        set
        {
            if (_plan.IsUnrestrictedBattle == value)
            {
                return;
            }

            _plan.IsUnrestrictedBattle = value;
            UpdateRecoveryResultFromFormula();
            DirectChangeAmount = Math.Clamp(DirectChangeAmount, -_plan.MaxCost, _plan.MaxCost);
            RefreshComputedViews();
            OnPropertyChanged();
            OnPropertyChanged(nameof(MissionMaxCost));
            OnPropertyChanged(nameof(RecoveryPerSecond));
            OnPropertyChanged(nameof(DirectChangeAmount));
        }
    }

    public double MissionMaxCost
    {
        get => _plan.MaxCost;
        set
        {
            var snapped = SnapMaxCost(value, IsUnrestrictedBattle);
            if (Math.Abs(_plan.MaxCost - snapped) < 0.0001)
            {
                return;
            }

            _plan.MaxCost = snapped;
            UpdateRecoveryResultFromFormula();
            DirectChangeAmount = Math.Clamp(DirectChangeAmount, -snapped, snapped);
            RefreshComputedViews();
            OnPropertyChanged();
            OnPropertyChanged(nameof(RecoveryPerSecond));
            OnPropertyChanged(nameof(DirectChangeAmount));
        }
    }

    public string MissionNote
    {
        get => _plan.Note;
        set
        {
            var normalized = value ?? string.Empty;
            if (_plan.Note == normalized)
            {
                return;
            }

            _plan.Note = normalized;
            OnPropertyChanged();
        }
    }

    public IReadOnlyList<StudentSnapshot> Students => _plan.Students;

    public IReadOnlyList<EnemySnapshot> OtherUnits => _plan.OtherUnits.ToArray();

    public IReadOnlyList<TargetOptionViewModel> TargetOptions => _targetOptions;

    public IReadOnlyList<TargetOptionViewModel> SelectedTimelineTargetOptions => _selectedTimelineTargetOptions;

    public ObservableCollection<MissionStudentChoiceViewModel> StudentSkillChoices => _studentSkillChoices;

    public ObservableCollection<InitialCardOrderStudentViewModel> InitialCardOrderStudents => _initialCardOrderStudents;

    public ObservableCollection<ExOptionChoiceViewModel> ExOptionChoices => _exOptionChoices;

    public bool HasMultipleEx => _exOptionChoices.Count > 1;

    public ObservableCollection<ExEffectChoiceViewModel> ExEffectChoices => _exEffectChoices;

    public bool HasMultipleExEffects => _exEffectChoices.Count > 1;

    public ExOptionChoiceViewModel? SelectedExOption
    {
        get => _selectedExOption;
        set
        {
            if (SetProperty(ref _selectedExOption, value))
            {
                foreach (var option in _exOptionChoices)
                {
                    option.IsSelected = ReferenceEquals(option, value);
                }
                if (value is not null)
                {
                    SkillExCost = value.Cost;
                }
                RebuildExEffectChoices();
                if (!HasMultipleExEffects)
                {
                    SelectDefaultTargetForSelectedStudent(SkillKind.Ex);
                }
            }
        }
    }

    public ExEffectChoiceViewModel? SelectedExEffect
    {
        get => _selectedExEffect;
        set
        {
            if (!SetProperty(ref _selectedExEffect, value))
            {
                return;
            }
            foreach (var effect in _exEffectChoices)
            {
                effect.IsSelected = ReferenceEquals(effect, value);
            }
            SelectTargetForSelectedExEffect();
        }
    }

    public IReadOnlyList<double> SnapSecondOptions { get; } = [1.0, 0.5, 0.1, 1.0 / 30.0];

    public string Status
    {
        get => _status;
        private set => SetProperty(ref _status, value);
    }

    public string Summary
    {
        get => _summary;
        private set => SetProperty(ref _summary, value);
    }

    public string CostPreview
    {
        get => _costPreview;
        private set => SetProperty(ref _costPreview, value);
    }

    public TimelineViewModel Timeline
    {
        get => _timeline;
        private set => SetProperty(ref _timeline, value);
    }

    public string SelectedStudentId
    {
        get => _selectedStudentId;
        set
        {
            if (SetProperty(ref _selectedStudentId, value))
            {
                OnPropertyChanged(nameof(SelectedStudent));
                OnPropertyChanged(nameof(SelectedStudentSummary));
                SkillExCost = SelectedStudent?.ExCost ?? 0;
                SkillUseCopiedCard = false;
                RebuildExOptionChoices();
                RebuildTargetOptions(selectDefault: true);
                UpdateSelectedStudentChoice();
            }
        }
    }

    public StudentSnapshot? SelectedStudent
    {
        get => _plan.Students.FirstOrDefault(student => student.Id == SelectedStudentId);
        set => SelectedStudentId = value?.Id ?? string.Empty;
    }

    public string SelectedStudentSummary =>
        SelectedStudent is { } student
            ? $"EX {student.ExCost} | {student.ExType} | NS {TimeDisplayFormatter.Format(student.NormalCooldown.TotalSeconds)} | {student.NormalType}"
            : "未选择学生";

    public TargetOptionViewModel? SelectedTargetOption
    {
        get => _selectedTargetOption;
        set
        {
            if (SetProperty(ref _selectedTargetOption, value) && !_isSettingDefaultTargetOption)
            {
                _selectedTargetIsAutomaticDefault = false;
                if (SelectedExEffect is { } effect && value is not null && effect.Index < _exEffectTargets.Count)
                {
                    _exEffectTargets[effect.Index] = value.Target;
                }
            }
        }
    }

    public string NewOtherUnitName
    {
        get => _newOtherUnitName;
        set => SetProperty(ref _newOtherUnitName, value ?? string.Empty);
    }

    public bool ShowOtherUnits
    {
        get => !HideOtherUnits;
        set => HideOtherUnits = !value;
    }

    public bool HideOtherUnits
    {
        get => _hideOtherUnits;
        set
        {
            if (SetProperty(ref _hideOtherUnits, value))
            {
                OnPropertyChanged(nameof(ShowOtherUnits));
                RefreshComputedViews();
            }
        }
    }

    public double SkillTimeSeconds
    {
        get => _skillTimeSeconds;
        set
        {
            if (SetProperty(ref _skillTimeSeconds, NormalizeFrameTime(value)))
            {
                OnPropertyChanged(nameof(SkillTimeDisplay));
            }
        }
    }

    public string SkillTimeDisplay => TimeDisplayFormatter.Format(SkillTimeSeconds);

    public double SnapSeconds
    {
        get => _snapSeconds;
        set => SetProperty(ref _snapSeconds, value <= 0 ? 1.0 : value);
    }

    public int SkillExCost
    {
        get => _skillExCost;
        set
        {
            if (SetProperty(ref _skillExCost, Math.Clamp(value, 0, 10)))
            {
                OnPropertyChanged(nameof(SkillExMinusOneCost));
                OnPropertyChanged(nameof(SkillExHalfCost));
            }
        }
    }

    public int SkillExMinusOneCost => Math.Max(0, SkillExCost - 1);

    public int SkillExHalfCost => (int)Math.Ceiling(SkillExCost / 2d);

    public bool SkillUseCopiedCard
    {
        get => _skillUseCopiedCard;
        set => SetProperty(ref _skillUseCopiedCard, value);
    }

    public bool HasCopyCardMechanicStudent => _plan.Students.Any(HasCopyCardMechanic);

    public string OperationStatus
    {
        get => _operationStatus;
        private set
        {
            if (SetProperty(ref _operationStatus, value) && !string.IsNullOrWhiteSpace(value))
            {
                DiagnosticLog.WriteUserAction("Mission.OperationStatus", value.Replace(Environment.NewLine, " "));
            }
        }
    }

    public double EventStartSeconds
    {
        get => _eventStartSeconds;
        set
        {
            if (SetProperty(ref _eventStartSeconds, NormalizeFrameTime(value)))
            {
                OnPropertyChanged(nameof(EventStartDisplay));
            }
        }
    }

    public string EventStartDisplay => TimeDisplayFormatter.Format(EventStartSeconds);

    public double EventEndSeconds
    {
        get => _eventEndSeconds;
        set
        {
            if (SetProperty(ref _eventEndSeconds, NormalizeFrameTime(value)))
            {
                OnPropertyChanged(nameof(EventEndDisplay));
            }
        }
    }

    public string EventEndDisplay => TimeDisplayFormatter.Format(EventEndSeconds);

    public string EventNote
    {
        get => _eventNote;
        set => SetProperty(ref _eventNote, value ?? string.Empty);
    }

    public IReadOnlyList<StageMechanicChoiceViewModel> StageMechanicChoices => _stageMechanicChoices;

    public IReadOnlyList<TargetOptionViewModel> StageMechanicTargetOptions => _stageMechanicTargetOptions;

    public StageMechanicChoiceViewModel? SelectedStageMechanicChoice
    {
        get => _selectedStageMechanicChoice;
        set
        {
            if (SetProperty(ref _selectedStageMechanicChoice, value))
            {
                RebuildStageMechanicTargetOptions();
                OnPropertyChanged(nameof(IsStageMechanicPointSelected));
                OnPropertyChanged(nameof(IsStageMechanicIntervalSelected));
                OnPropertyChanged(nameof(IsStageMechanicTargetSelectionEnabled));
            }
        }
    }

    public TargetOptionViewModel? SelectedStageMechanicTargetOption
    {
        get => _selectedStageMechanicTargetOption;
        set => SetProperty(ref _selectedStageMechanicTargetOption, value);
    }

    public bool HasStageMechanicChoices => _stageMechanicChoices.Count > 0;

    public bool IsStageMechanicTargetSelectionEnabled =>
        SelectedStageMechanicChoice?.RequiresTarget == true &&
        _stageMechanicTargetOptions.Count > 0;

    public bool IsStageMechanicPointSelected =>
        SelectedStageMechanicChoice?.IsPointMechanism == true;

    public bool IsStageMechanicIntervalSelected =>
        SelectedStageMechanicChoice?.IsIntervalMechanism == true;

    public double StageMechanicPointTimeSeconds
    {
        get => _stageMechanicPointTimeSeconds;
        set
        {
            if (SetProperty(ref _stageMechanicPointTimeSeconds, NormalizeFrameTime(value)))
            {
                OnPropertyChanged(nameof(StageMechanicPointTimeDisplay));
            }
        }
    }

    public string StageMechanicPointTimeDisplay => TimeDisplayFormatter.Format(StageMechanicPointTimeSeconds);

    public double StageMechanicIntervalStartSeconds
    {
        get => _stageMechanicIntervalStartSeconds;
        set
        {
            if (SetProperty(ref _stageMechanicIntervalStartSeconds, NormalizeFrameTime(value)))
            {
                OnPropertyChanged(nameof(StageMechanicIntervalStartDisplay));
            }
        }
    }

    public string StageMechanicIntervalStartDisplay => TimeDisplayFormatter.Format(StageMechanicIntervalStartSeconds);

    public double StageMechanicIntervalEndSeconds
    {
        get => _stageMechanicIntervalEndSeconds;
        set
        {
            if (SetProperty(ref _stageMechanicIntervalEndSeconds, NormalizeFrameTime(value)))
            {
                OnPropertyChanged(nameof(StageMechanicIntervalEndDisplay));
            }
        }
    }

    public string StageMechanicIntervalEndDisplay => TimeDisplayFormatter.Format(StageMechanicIntervalEndSeconds);

    public string StageMechanicNote
    {
        get => _stageMechanicNote;
        set => SetProperty(ref _stageMechanicNote, value ?? string.Empty);
    }

    public IReadOnlyList<StudentMechanicTriggerChoiceViewModel> StudentMechanicTriggerChoices => _studentMechanicTriggerChoices;

    public StudentMechanicTriggerChoiceViewModel? SelectedStudentMechanicTriggerChoice
    {
        get => _selectedStudentMechanicTriggerChoice;
        set => SetProperty(ref _selectedStudentMechanicTriggerChoice, value);
    }

    public bool HasStudentMechanicTriggerChoices => _studentMechanicTriggerChoices.Count > 0;

    public double StudentMechanicTriggerTimeSeconds
    {
        get => _studentMechanicTriggerTimeSeconds;
        set
        {
            if (SetProperty(ref _studentMechanicTriggerTimeSeconds, NormalizeFrameTime(value)))
            {
                OnPropertyChanged(nameof(StudentMechanicTriggerTimeDisplay));
            }
        }
    }

    public string StudentMechanicTriggerTimeDisplay => TimeDisplayFormatter.Format(StudentMechanicTriggerTimeSeconds);

    public string StudentMechanicTriggerNote
    {
        get => _studentMechanicTriggerNote;
        set => SetProperty(ref _studentMechanicTriggerNote, value ?? string.Empty);
    }

    public bool CanDeleteSelectedTimelineObject =>
        !string.IsNullOrWhiteSpace(_selectedTimelineSkillId) ||
        !string.IsNullOrWhiteSpace(_selectedTimelineEventId) ||
        !string.IsNullOrWhiteSpace(_selectedStageMechanicChangeId) ||
        !string.IsNullOrWhiteSpace(_selectedStudentMechanicTriggerId) ||
        !string.IsNullOrWhiteSpace(_selectedCostCheckpointId) ||
        !string.IsNullOrWhiteSpace(_selectedDirectCostChangeId);

    public bool HasSelectedTimelineObject => _selectedTimelineKind != TimelineSelectionKind.None;

    public bool SelectedTimelineHasEnd =>
        _selectedTimelineKind == TimelineSelectionKind.Event ||
        _selectedTimelineKind == TimelineSelectionKind.StageMechanic &&
        !string.IsNullOrWhiteSpace(_selectedStageMechanicChangeId) &&
        _plan.StageMechanicChanges.FirstOrDefault(item => item.Id == _selectedStageMechanicChangeId)?.EndTime is not null;

    public bool SelectedTimelineAllowsNegativeEnd => _selectedTimelineKind == TimelineSelectionKind.StageMechanic;

    public bool SelectedTimelineHasValue => _selectedTimelineKind is
        TimelineSelectionKind.Ex or TimelineSelectionKind.RecoveryRate or TimelineSelectionKind.DirectCostChange;

    public bool SelectedTimelineHasValueWithExOption => SelectedTimelineHasValue && SelectedTimelineHasExOption;

    public bool SelectedTimelineHasValueWithoutExOption => SelectedTimelineHasValue && !SelectedTimelineHasExOption;

    public bool SelectedTimelineUsesStandaloneTimeRow => !SelectedTimelineHasValueWithoutExOption;

    public bool SelectedTimelineHasTarget => _selectedTimelineKind is TimelineSelectionKind.Ex or TimelineSelectionKind.Normal;

    public bool SelectedTimelineHasExOption => _selectedTimelineKind == TimelineSelectionKind.Ex && HasMultipleEx;

    public bool SelectedTimelineCanUseCopiedCard =>
        _selectedTimelineKind == TimelineSelectionKind.Ex && HasCopyCardMechanicStudent;

    public bool SelectedTimelineHasNote => _selectedTimelineKind is
        TimelineSelectionKind.Ex or TimelineSelectionKind.Normal or TimelineSelectionKind.Event or
        TimelineSelectionKind.DirectCostChange or TimelineSelectionKind.StageMechanic or
        TimelineSelectionKind.StudentMechanic;

    public string SelectedTimelineTitle
    {
        get => _selectedTimelineTitle;
        private set => SetProperty(ref _selectedTimelineTitle, value);
    }

    public string SelectedTimelineTimeText
    {
        get => _selectedTimelineTimeText;
        set => SetProperty(ref _selectedTimelineTimeText, value ?? string.Empty);
    }

    public string SelectedTimelineEndTimeText
    {
        get => _selectedTimelineEndTimeText;
        set => SetProperty(ref _selectedTimelineEndTimeText, value ?? string.Empty);
    }

    public string SelectedTimelineValueLabel => _selectedTimelineKind switch
    {
        TimelineSelectionKind.Ex => "费用",
        TimelineSelectionKind.RecoveryRate => "回费速度",
        TimelineSelectionKind.DirectCostChange => "费用增减",
        _ => "数值"
    };

    public string SelectedTimelineValueText
    {
        get => _selectedTimelineValueText;
        set => SetProperty(ref _selectedTimelineValueText, value ?? string.Empty);
    }

    public TargetOptionViewModel? SelectedTimelineTargetOption
    {
        get => _selectedTimelineTargetOption;
        set => SetProperty(ref _selectedTimelineTargetOption, value);
    }

    public ExOptionChoiceViewModel? SelectedTimelineExOption
    {
        get => _selectedTimelineExOption;
        set => SetProperty(ref _selectedTimelineExOption, value);
    }

    public string SelectedTimelineNote
    {
        get => _selectedTimelineNote;
        set => SetProperty(ref _selectedTimelineNote, value ?? string.Empty);
    }

    public bool SelectedTimelineUseCopiedCard
    {
        get => _selectedTimelineUseCopiedCard;
        set => SetProperty(ref _selectedTimelineUseCopiedCard, value);
    }

    public bool SelectedTimelineHasCostManualOverride
    {
        get => _selectedTimelineHasCostManualOverride;
        private set
        {
            if (SetProperty(ref _selectedTimelineHasCostManualOverride, value))
            {
                OnPropertyChanged(nameof(SelectedTimelineShowsCostOverrideBadge));
                OnPropertyChanged(nameof(SelectedTimelineCostOverrideIcon));
                OnPropertyChanged(nameof(SelectedTimelineCostOverrideForeground));
            }
        }
    }

    public bool SelectedTimelineShowsCostOverrideBadge =>
        _selectedTimelineKind == TimelineSelectionKind.Ex;

    public string SelectedTimelineCostOverrideIcon =>
        SelectedTimelineHasCostManualOverride ? "🔒" : "🔓";

    public string SelectedTimelineCostOverrideForeground =>
        SelectedTimelineHasCostManualOverride ? "#EF9A9A" : "#FFFFFF";

    public double RecoveryNodeTimeSeconds
    {
        get => _recoveryNodeTimeSeconds;
        set
        {
            if (SetProperty(ref _recoveryNodeTimeSeconds, NormalizeFrameTime(value)))
            {
                OnPropertyChanged(nameof(RecoveryNodeTimeDisplay));
            }
        }
    }

    public string RecoveryNodeTimeDisplay => TimeDisplayFormatter.Format(RecoveryNodeTimeSeconds);

    public double RecoveryPerSecond
    {
        get => _recoveryPerSecond;
        set
        {
            if (SetProperty(ref _recoveryPerSecond, ClampFinite(value, 0, MissionMaxCost)) && !_isUpdatingRecoveryFormula)
            {
                _recoveryResult = (int)Math.Round(_recoveryPerSecond * 10000, MidpointRounding.AwayFromZero);
                OnPropertyChanged(nameof(RecoveryResult));
            }
        }
    }

    public int RecoveryUnitCount
    {
        get => _recoveryUnitCount;
        set
        {
            if (SetProperty(ref _recoveryUnitCount, Math.Clamp(value, 0, Math.Max(10, Students.Count))))
            {
                UpdateRecoveryResultFromFormula();
            }
        }
    }

    public int RecoveryFlatAmount
    {
        get => _recoveryFlatAmount;
        set
        {
            if (SetProperty(ref _recoveryFlatAmount, Math.Clamp(value, -10000, 100000)))
            {
                UpdateRecoveryResultFromFormula();
            }
        }
    }

    public double RecoveryPercent
    {
        get => _recoveryPercent;
        set
        {
            if (SetProperty(ref _recoveryPercent, ClampFinite(value, -100, 1000)))
            {
                UpdateRecoveryResultFromFormula();
            }
        }
    }

    public int RecoveryResult
    {
        get => _recoveryResult;
        set
        {
            var maximum = (int)Math.Round(MissionMaxCost * 10000, MidpointRounding.AwayFromZero);
            var clamped = Math.Clamp(value, 0, maximum);
            var changed = SetProperty(ref _recoveryResult, clamped);
            var perSecond = clamped / 10000d;
            if (!changed && Math.Abs(_recoveryPerSecond - perSecond) < 0.0000001)
            {
                return;
            }

            _isUpdatingRecoveryFormula = true;
            RecoveryPerSecond = perSecond;
            _isUpdatingRecoveryFormula = false;
        }
    }

    public double DirectChangeTimeSeconds
    {
        get => _directChangeTimeSeconds;
        set
        {
            if (SetProperty(ref _directChangeTimeSeconds, NormalizeFrameTime(value)))
            {
                OnPropertyChanged(nameof(DirectChangeTimeDisplay));
            }
        }
    }

    public string DirectChangeTimeDisplay => TimeDisplayFormatter.Format(DirectChangeTimeSeconds);

    public double DirectChangeAmount
    {
        get => _directChangeAmount;
        set => SetProperty(ref _directChangeAmount, ClampFinite(value, -MissionMaxCost, MissionMaxCost));
    }

    public string DirectChangeNote
    {
        get => _directChangeNote;
        set => SetProperty(ref _directChangeNote, value ?? string.Empty);
    }

    public string TextAxisImportText
    {
        get => _textAxisImportText;
        set
        {
            if (SetProperty(ref _textAxisImportText, value ?? string.Empty))
            {
                _textAxisPreprocessSourceText = string.Empty;
                _textAxisConfirmedPreprocessSourceText = string.Empty;
                OnPropertyChanged(nameof(IsTextAxisPreprocessConfirmedForCurrentText));
            }
        }
    }

    public bool TextAxisUseLlm
    {
        get => _textAxisUseLlm;
        set => SetProperty(ref _textAxisUseLlm, value);
    }

    public IReadOnlyList<string> TextAxisModelOptions { get; } = ["deepseek-v4-flash", "deepseek-v4-pro"];

    public string TextAxisModel
    {
        get => _textAxisModel;
        set => SetProperty(ref _textAxisModel, TextAxisModelOptions.Contains(value) ? value : TextAxisModelOptions[0]);
    }

    public string TextAxisApiKey
    {
        get => _textAxisApiKey;
        set
        {
            if (SetProperty(ref _textAxisApiKey, value ?? string.Empty) && TextAxisRememberApiKey)
            {
                SaveTextAxisApiKeySettings();
            }
        }
    }

    public bool TextAxisRememberApiKey
    {
        get => _textAxisRememberApiKey;
        set
        {
            if (!SetProperty(ref _textAxisRememberApiKey, value))
            {
                return;
            }

            if (value)
            {
                SaveTextAxisApiKeySettings();
            }
            else
            {
                ClearTextAxisApiKeySettings();
            }
        }
    }

    public string TextAxisImportStatus
    {
        get => _textAxisImportStatus;
        private set => SetProperty(ref _textAxisImportStatus, value);
    }

    public string TextAxisImportSummary
    {
        get => _textAxisImportSummary;
        private set => SetProperty(ref _textAxisImportSummary, value);
    }

    public bool TextAxisImportIsBusy
    {
        get => _textAxisImportIsBusy;
        private set => SetProperty(ref _textAxisImportIsBusy, value);
    }

    public ObservableCollection<TextAxisImportPreviewItemViewModel> TextAxisImportPreviewItems => _textAxisImportPreviewItems;

    public ObservableCollection<TextAxisAliasMappingViewModel> TextAxisAliasMappings => _textAxisAliasMappings;

    public bool IsTextAxisPreprocessConfirmedForCurrentText =>
        _textAxisConfirmedPreprocessSourceText == TextAxisImportText;

    public string TextAxisAdditionalInstructions
    {
        get => _textAxisAdditionalInstructions;
        set => SetProperty(ref _textAxisAdditionalInstructions, value ?? string.Empty);
    }

    public string TextAxisDebugUserInput
    {
        get => _textAxisDebugUserInput;
        private set => SetProperty(ref _textAxisDebugUserInput, value);
    }

    public string TextAxisDebugModelOutput
    {
        get => _textAxisDebugModelOutput;
        private set => SetProperty(ref _textAxisDebugModelOutput, value);
    }

    public void ClearOperationStatus() => OperationStatus = string.Empty;

    public async Task ParseTextAxisImportAsync()
    {
        if (TextAxisImportIsBusy)
        {
            return;
        }

        TextAxisImportIsBusy = true;
        using var statusCts = new CancellationTokenSource();
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        var currentStage = "本地预处理";
        var statusTask = RunTextAxisImportStatusTimer(
            () => currentStage,
            stopwatch,
            statusCts.Token);
        void ReportStage(string stage)
        {
            currentStage = stage;
            TextAxisImportStatus = $"{stage} | 已用时 {stopwatch.Elapsed.TotalSeconds:0.0}s";
        }

        try
        {
            ReportStage("本地预处理");
            var normalizedInput = TextAxisTextNormalizer.Normalize(TextAxisImportText);
            TextAxisDebugUserInput = normalizedInput;
            TextAxisDebugModelOutput = string.Empty;
            var localResult = new TextAxisLocalParser(
                _plan,
                IsTextAxisPreprocessConfirmedForCurrentText ? BuildTextAxisLocalAliasOverrides() : []).Parse(TextAxisImportText);
            EnsureTextAxisPreprocessItems(localResult);
            var preprocessHints = BuildTextAxisPreprocessHintsJson();
            var result = localResult;

            if (TextAxisUseLlm && !string.IsNullOrWhiteSpace(TextAxisApiKey))
            {
                try
                {
                    var prompt = DeepSeekTextAxisClient.CreatePrompt(_plan, normalizedInput, preprocessHints);
                    TextAxisDebugUserInput = FormatTextAxisPrompt(prompt.SystemPrompt, prompt.UserPrompt);
                    var progress = new Progress<DeepSeekTextAxisProgressStage>(stage =>
                    {
                        ReportStage(stage switch
                        {
                            DeepSeekTextAxisProgressStage.Submitting => "提交中",
                            DeepSeekTextAxisProgressStage.WaitingForModel => "已提交，等待模型输出",
                            DeepSeekTextAxisProgressStage.ReceivingOutput => "模型输出中",
                            _ => currentStage
                        });
                    });
                    var response = await new DeepSeekTextAxisClient().ParseAsync(
                        TextAxisApiKey,
                        TextAxisModel,
                        _plan,
                        normalizedInput,
                        preprocessHints,
                        progress);
                    TextAxisDebugUserInput = FormatTextAxisPrompt(response.SystemPrompt, response.UserPrompt);
                    TextAxisDebugModelOutput = response.ModelOutput;
                    ReportStage("本地后处理");
                    if (string.Equals(response.FinishReason, "length", StringComparison.OrdinalIgnoreCase))
                    {
                        localResult.Diagnostics.Insert(0, "LLM 输出达到长度上限，已回退到本地解析；可在调试窗口查看截断内容。");
                    }
                    else if (new TextAxisLlmJsonParser(_plan).TryParse(
                                 response.ModelOutput,
                                 out var llmResult,
                                 out var llmError,
                                 normalizedInput))
                    {
                        result = llmResult;
                        result.Diagnostics.Insert(0, "已使用 LLM 解析；请检查黄色/需确认项目。");
                    }
                    else
                    {
                        localResult.Diagnostics.Insert(0, $"LLM 返回无法解析，已回退到本地解析：{llmError}");
                    }
                }
                catch (Exception ex)
                {
                    ReportStage("本地后处理");
                    localResult.Diagnostics.Insert(0, $"LLM 调用失败，已回退到本地解析：{ex.Message}");
                }
            }
            else if (TextAxisUseLlm)
            {
                result.Diagnostics.Insert(0, "未填写 API Key，已使用本地规则解析。");
            }

            LoadTextAxisImportResult(result);
            ReportStage("已完成");
            OperationStatus = $"作业文本解析完成：{result.Actions.Count} 个技能候选，{result.Events.Count} 个事件候选";
        }
        finally
        {
            statusCts.Cancel();
            try
            {
                await statusTask;
            }
            catch (OperationCanceledException)
            {
            }

            TextAxisImportIsBusy = false;
        }
    }

    public void RefreshTextAxisPreprocessItems()
    {
        _textAxisConfirmedPreprocessSourceText = string.Empty;
        OnPropertyChanged(nameof(IsTextAxisPreprocessConfirmedForCurrentText));
        var localResult = new TextAxisLocalParser(_plan).Parse(TextAxisImportText);
        RebuildTextAxisPreprocessItems(localResult);
        TextAxisImportStatus = $"简称预处理完成：识别到 {TextAxisAliasMappings.Count} 个疑似 EX 词条；请检查映射后再解析。";
    }

    public void PrepareTextAxisPreprocessItems()
    {
        if (_textAxisPreprocessSourceText == TextAxisImportText)
        {
            return;
        }

        RefreshTextAxisPreprocessItems();
    }

    public void ConfirmTextAxisPreprocessItems()
    {
        _textAxisConfirmedPreprocessSourceText = TextAxisImportText;
        OnPropertyChanged(nameof(IsTextAxisPreprocessConfirmedForCurrentText));
    }

    public void AddTextAxisAliasMapping()
    {
        var options = BuildTextAxisAliasOptions();
        _textAxisAliasMappings.Add(new TextAxisAliasMappingViewModel(
            string.Empty,
            0,
            [],
            options,
            options.FirstOrDefault(option => option.Kind == TextAxisAliasMappingKind.NonEx)));
    }

    public void RemoveTextAxisAliasMapping(TextAxisAliasMappingViewModel mapping) =>
        _textAxisAliasMappings.Remove(mapping);

    private void EnsureTextAxisPreprocessItems(TextAxisImportResult localResult)
    {
        if (_textAxisPreprocessSourceText != TextAxisImportText)
        {
            RebuildTextAxisPreprocessItems(localResult);
        }
    }

    private void RebuildTextAxisPreprocessItems(TextAxisImportResult localResult)
    {
        _textAxisAliasMappings.Clear();
        var options = BuildTextAxisAliasOptions().ToArray();
        var candidates = ExtractTextAxisAliasCandidates(TextAxisImportText)
            .GroupBy(item => item.Term, StringComparer.Ordinal)
            .Select(group => new
            {
                Term = group.Key,
                Count = group.Count(),
                Examples = group.Select(item => item.SourceLine).Distinct(StringComparer.Ordinal).Take(5).ToArray()
            })
            .OrderByDescending(item => item.Count)
            .ThenBy(item => item.Term, StringComparer.Ordinal)
            .ToArray();

        foreach (var candidate in candidates)
        {
            var defaultOption = GuessTextAxisAliasOption(candidate.Term, options);
            _textAxisAliasMappings.Add(new TextAxisAliasMappingViewModel(
                candidate.Term,
                candidate.Count,
                candidate.Examples,
                options,
                defaultOption));
        }
        _textAxisPreprocessSourceText = TextAxisImportText;
        OnPropertyChanged(nameof(TextAxisAliasMappings));
        OnPropertyChanged(nameof(IsTextAxisPreprocessConfirmedForCurrentText));
    }

    private string BuildTextAxisPreprocessHintsJson()
    {
        var hints = _textAxisAliasMappings
            .Where(item => !string.IsNullOrWhiteSpace(item.Term))
            .OrderByDescending(item => item.Count)
            .ThenBy(item => item.Term, StringComparer.Ordinal)
            .Select(item => item.ToHint())
            .ToArray();
        if (hints.Length == 0 && string.IsNullOrWhiteSpace(TextAxisAdditionalInstructions))
        {
            return string.Empty;
        }

        return JsonSerializer.Serialize(new
        {
            alias_mappings = hints,
            additional_instructions = TextAxisAdditionalInstructions.Trim()
        }, new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        });
    }

    private IReadOnlyList<TextAxisLocalAliasOverride> BuildTextAxisLocalAliasOverrides() =>
        _textAxisAliasMappings
            .Where(item => item.SelectedOption.Kind == TextAxisAliasMappingKind.Ex &&
                           !string.IsNullOrWhiteSpace(item.Term) &&
                           !string.IsNullOrWhiteSpace(item.SelectedOption.StudentId))
            .Select(item => new TextAxisLocalAliasOverride(
                item.Term,
                item.SelectedOption.StudentId,
                item.SelectedOption.ExOptionId))
            .ToArray();

    private IReadOnlyList<TextAxisAliasOption> BuildTextAxisAliasOptions()
    {
        var options = new List<TextAxisAliasOption>
        {
            new(TextAxisAliasMappingKind.NonEx, "非EX"),
            new(TextAxisAliasMappingKind.SegmentationError, "断句错误"),
            new(TextAxisAliasMappingKind.Custom, "自定义")
        };

        foreach (var student in _plan.Students)
        {
            var exOptions = StudentSkillEffectResolver.GetExOptions(student);
            if (exOptions.Count > 1)
            {
                foreach (var option in exOptions)
                {
                    var label = string.IsNullOrWhiteSpace(option.Label)
                        ? $"{student.DisplayName} {option.OptionId}"
                        : $"{student.DisplayName} {option.Label}";
                    options.Add(new TextAxisAliasOption(TextAxisAliasMappingKind.Ex, label, student.Id, option.OptionId));
                }
            }
            else
            {
                options.Add(new TextAxisAliasOption(TextAxisAliasMappingKind.Ex, $"{student.DisplayName} EX", student.Id));
            }
        }

        return options;
    }

    private TextAxisAliasOption? GuessTextAxisAliasOption(string term, IReadOnlyList<TextAxisAliasOption> options)
    {
        var simple = TextAxisTextNormalizer.SimplifyName(term);
        var exOptionMatch = options
            .Where(option => option.Kind == TextAxisAliasMappingKind.Ex && !string.IsNullOrWhiteSpace(option.ExOptionId))
            .Select(option => new
            {
                Option = option,
                Score = ScoreExOptionAlias(simple, option)
            })
            .Where(item => item.Score > 0)
            .OrderByDescending(item => item.Score)
            .FirstOrDefault();
        if (exOptionMatch is not null)
        {
            return exOptionMatch.Option;
        }

        return options
            .Where(option => option.Kind == TextAxisAliasMappingKind.Ex)
            .Select(option => new
            {
                Option = option,
                Score = _plan.Students.FirstOrDefault(student => student.Id == option.StudentId) is { } student
                    ? ScoreStudentAlias(simple, student)
                    : 0
            })
            .Where(item => item.Score > 0)
            .OrderByDescending(item => item.Score)
            .FirstOrDefault()
            ?.Option;
    }

    private static double ScoreExOptionAlias(string simple, TextAxisAliasOption option)
    {
        var label = TextAxisTextNormalizer.SimplifyName(option.Label);
        var optionId = TextAxisTextNormalizer.SimplifyName(option.ExOptionId);
        if (!string.IsNullOrWhiteSpace(optionId) && simple == optionId)
        {
            return 0.9;
        }

        var labelTail = label.Length > 0
            ? label.Split(' ', StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? label
            : label;
        if (simple == labelTail || label.EndsWith(simple, StringComparison.Ordinal) && simple.Length >= 2)
        {
            return 1.0;
        }

        return 0;
    }

    private static double ScoreStudentAlias(string simple, StudentSnapshot student)
    {
        var display = TextAxisTextNormalizer.SimplifyName(student.DisplayName);
        var fileName = TextAxisTextNormalizer.SimplifyName(student.FileName);
        var id = TextAxisTextNormalizer.SimplifyName(student.Id);
        var commonNames = SplitStudentCommonNames(student.CommonName)
            .Select(TextAxisTextNormalizer.SimplifyName)
            .Where(name => name.Length > 0)
            .ToArray();
        if (simple == display || simple == fileName || simple == id || commonNames.Contains(simple, StringComparer.Ordinal))
        {
            return 1.0;
        }

        if (display.Length > 0 && simple == display[..1])
        {
            return 0.82;
        }

        if (display.Length > 0 && simple == display[^1..])
        {
            return 0.8;
        }

        if (simple.Length >= 2 && display.Contains(simple, StringComparison.Ordinal))
        {
            return 0.72;
        }

        return 0;
    }

    private IEnumerable<(string Term, string SourceLine)> ExtractTextAxisAliasCandidates(string text)
    {
        var knownAliases = BuildKnownStudentAliases();
        var normalized = TextAxisTextNormalizer.Normalize(text);
        foreach (var sourceLine in normalized.Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0))
        {
            if (!IsLikelyTextAxisOperationLine(sourceLine))
            {
                continue;
            }

            var operations = Regex.Replace(sourceLine, @"\([^)]*\)|\[[^]]*\]", " ");
            foreach (var rawToken in Regex.Split(operations, @"[\s,;]+|(?<=\S)[-+](?=\S)"))
            {
                foreach (var segment in Regex.Split(rawToken, @"(?=(?:最速|即|auto))", RegexOptions.IgnoreCase))
                {
                    var matchedKnownAliases = FindKnownStudentAliases(segment, knownAliases).ToArray();
                    if (matchedKnownAliases.Length > 0)
                    {
                        foreach (var alias in matchedKnownAliases)
                        {
                            yield return (alias, sourceLine);
                        }

                        continue;
                    }

                    var term = NormalizeTextAxisAliasTerm(segment);
                    if (IsLikelyTextAxisAliasTerm(term))
                    {
                        yield return (term, sourceLine);
                    }
                }
            }
        }
    }

    private static bool IsLikelyTextAxisOperationLine(string sourceLine)
    {
        if (sourceLine.StartsWith('(') || sourceLine.StartsWith('[') ||
            Regex.IsMatch(sourceLine, @"^\s*(?:站位|牌序|选牌|前排提示|备注)\s*[:：]", RegexOptions.IgnoreCase))
        {
            return false;
        }

        var withoutNotes = Regex.Replace(sourceLine, @"\([^)]*\)|\[[^]]*\]", " ");
        return Regex.IsMatch(withoutNotes, @"(?:^|[\s,;+\-])(?:最速|即|auto)", RegexOptions.IgnoreCase) ||
               Regex.IsMatch(withoutNotes, @"(?:^|[\s,;+\-])\d+(?:(?::\d+)|(?:\.\d+)){0,2}(?:[cC]|费)?(?=\s*[\p{L}])") ||
               withoutNotes.Contains(',');
    }

    private static string NormalizeTextAxisAliasTerm(string rawToken)
    {
        var token = rawToken.Trim();
        if (string.IsNullOrWhiteSpace(token))
        {
            return string.Empty;
        }

        token = Regex.Replace(token, @"^(?:(?:auto|最速|即|满费|速接|秒开|后|再)\s*)+", string.Empty, RegexOptions.IgnoreCase);
        token = Regex.Replace(
            token,
            @"^(?:\d{1,2}:\d{1,2}(?:(?:\.|:)\d{1,3})?|\d{1,2}\.\d{2}\.\d{1,3}|\d+(?:\.\d+)?)(?:[cC]|费)?\s*",
            string.Empty,
            RegexOptions.IgnoreCase);
        token = Regex.Replace(token, @"^(?:(?:auto|最速|即|满费|速接|秒开|接|后|再)\s*)+", string.Empty, RegexOptions.IgnoreCase);
        token = Regex.Replace(token, @"(?:\*|x|X)\d+$", string.Empty).Trim();
        var targetMatch = Regex.Match(token, @"^(?<actor>[^\[\(]+)[\[\(].+[\]\)]$");
        if (targetMatch.Success)
        {
            token = targetMatch.Groups["actor"].Value.Trim();
        }

        token = token
            .Replace("EX", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("技能", string.Empty, StringComparison.Ordinal)
            .Trim();
        return token;
    }

    private IReadOnlyList<string> BuildKnownStudentAliases() =>
        _plan.Students
            .SelectMany(student =>
                new[] { student.DisplayName }
                    .Concat(SplitStudentCommonNames(student.CommonName))
                    .Concat(SplitDisplayNameAliases(student.DisplayName)))
            .Where(alias => !string.IsNullOrWhiteSpace(alias))
            .Select(alias => alias.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(alias => alias.Length)
            .ToArray();

    private static IEnumerable<string> SplitStudentCommonNames(string? commonName) =>
        string.IsNullOrWhiteSpace(commonName)
            ? []
            : Regex.Split(commonName, @"[\s,，、;；/／\\＼\-－—―]+")
                .Where(alias => !string.IsNullOrWhiteSpace(alias));

    private static IEnumerable<string> SplitDisplayNameAliases(string displayName)
    {
        var baseName = Regex.Replace(displayName, @"[（(][^）)]*[）)]", string.Empty).Trim();
        return baseName.Length > 0 && !baseName.Equals(displayName, StringComparison.Ordinal)
            ? [baseName]
            : [];
    }

    private static IEnumerable<string> FindKnownStudentAliases(
        string segment,
        IReadOnlyList<string> knownAliases)
    {
        var occupied = new bool[segment.Length];
        foreach (var alias in knownAliases)
        {
            var searchIndex = 0;
            while (searchIndex < segment.Length)
            {
                var index = segment.IndexOf(alias, searchIndex, StringComparison.OrdinalIgnoreCase);
                if (index < 0)
                {
                    break;
                }

                var end = index + alias.Length;
                if (!occupied[index..end].Contains(true))
                {
                    for (var position = index; position < end; position++)
                    {
                        occupied[position] = true;
                    }

                    yield return alias;
                }

                searchIndex = index + Math.Max(1, alias.Length);
            }
        }
    }

    private static bool IsLikelyTextAxisAliasTerm(string term)
    {
        if (string.IsNullOrWhiteSpace(term))
        {
            return false;
        }

        var simple = TextAxisTextNormalizer.SimplifyName(term);
        if (simple.Length == 0 || double.TryParse(simple, out _))
        {
            return false;
        }

        var noteWords = new[] { "普通攻击", "确认", "装置", "出现", "破坏", "撤退", "结束", "换弹", "ns中", "注意", "范围", "暴击", "本体", "枪", "打晕" };
        return !noteWords.Any(word => simple.Contains(TextAxisTextNormalizer.SimplifyName(word), StringComparison.Ordinal));
    }

    private static string TextAxisSettingsPath =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "BATL2",
            "text_axis_import.json");

    private static string FormatTextAxisPrompt(string systemPrompt, string userPrompt) =>
        $"[system]\n{systemPrompt}\n\n[user]\n{userPrompt}";

    private void LoadTextAxisApiKeySettings()
    {
        try
        {
            if (!File.Exists(TextAxisSettingsPath))
            {
                return;
            }

            var settings = JsonSerializer.Deserialize<TextAxisImportSettings>(File.ReadAllText(TextAxisSettingsPath));
            if (settings is null || string.IsNullOrWhiteSpace(settings.ApiKey))
            {
                return;
            }

            _textAxisApiKey = settings.ApiKey;
            _textAxisRememberApiKey = true;
            OnPropertyChanged(nameof(TextAxisApiKey));
            OnPropertyChanged(nameof(TextAxisRememberApiKey));
        }
        catch
        {
            // Ignore malformed local settings and let the user enter the key again.
        }
    }

    private void SaveTextAxisApiKeySettings()
    {
        try
        {
            if (string.IsNullOrWhiteSpace(TextAxisApiKey))
            {
                ClearTextAxisApiKeySettings();
                return;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(TextAxisSettingsPath) ?? ".");
            File.WriteAllText(
                TextAxisSettingsPath,
                JsonSerializer.Serialize(
                    new TextAxisImportSettings(TextAxisApiKey, BatLAppVersion.Current),
                    new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex)
        {
            OperationStatus = $"API Key 保存失败：{ex.Message}";
        }
    }

    private void ClearTextAxisApiKeySettings()
    {
        try
        {
            if (File.Exists(TextAxisSettingsPath))
            {
                File.Delete(TextAxisSettingsPath);
            }
        }
        catch (Exception ex)
        {
            OperationStatus = $"API Key 清除失败：{ex.Message}";
        }
    }

    public bool HasSelectedTextAxisImportItems() =>
        TextAxisImportPreviewItems.Any(item => item.IsSelected && item.DecisionMode != TextAxisImportDecisionMode.Ignore);

    public void InsertTextAxisImportPreviewItemAfter(TextAxisImportPreviewItemViewModel item)
    {
        var index = _textAxisImportPreviewItems.IndexOf(item);
        _textAxisImportPreviewItems.Insert(
            index < 0 ? _textAxisImportPreviewItems.Count : index + 1,
            TextAxisImportPreviewItemViewModel.CreateInserted(_plan));
    }

    public void RemoveTextAxisImportPreviewItem(TextAxisImportPreviewItemViewModel item) =>
        _textAxisImportPreviewItems.Remove(item);

    public void ImportSelectedTextAxisItems(bool clearExistingTimeline = false)
    {
        var selectedItems = TextAxisImportPreviewItems
            .Where(item => item.IsSelected && item.DecisionMode != TextAxisImportDecisionMode.Ignore)
            .ToArray();
        if (selectedItems.Length == 0)
        {
            OperationStatus = "导入失败：没有选中的候选项";
            return;
        }

        using var operation = DiagnosticLog.Begin(
            "ImportSelectedTextAxisItems",
            $"selected={selectedItems.Length}; clearExisting={clearExistingTimeline}; " +
            $"students={_plan.Students.Count}; existingSkills={_plan.SkillCasts.Count}");
        DiagnosticLog.Write("ImportSelectedTextAxisItems: CaptureSkillSnapshotForUndo");
        CaptureSkillSnapshotForUndo();
        if (clearExistingTimeline)
        {
            _plan.SkillCasts.Clear();
            _plan.Events.Clear();
            _plan.CostCheckpoints.Clear();
            _plan.DirectCostChanges.Clear();
        }

        var importedSkills = 0;
        var importedEvents = 0;
        var skipped = 0;
        var simulationPlan = CreateSimulationPlan();
        var lastElapsed = 0d;

        for (var selectedIndex = 0; selectedIndex < selectedItems.Length; selectedIndex++)
        {
            var item = selectedItems[selectedIndex];
            if (selectedIndex == 0 || selectedIndex % 10 == 0 || selectedIndex == selectedItems.Length - 1)
            {
                DiagnosticLog.Write($"ImportSelectedTextAxisItems: processing {selectedIndex + 1}/{selectedItems.Length}");
            }

            if (item.IsSkill && item.DecisionMode == TextAxisImportDecisionMode.Skill)
            {
                var action = item.CreateEditedAction();
                for (var repeat = 0; repeat < action.Repeat; repeat++)
                {
                    if (!TryCreateSkillCastFromTextAxisAction(
                            action,
                            repeat,
                            simulationPlan,
                            item.SelectedTargetOption?.Target,
                            ref lastElapsed,
                            out var cast))
                    {
                        skipped++;
                        continue;
                    }

                    _plan.SkillCasts.Add(cast);
                    simulationPlan.SkillCasts.Add(cast);
                    importedSkills++;
                }
            }
            else if (item.DecisionMode == TextAxisImportDecisionMode.Event)
            {
                var parsedEvent = item.CreateEditedEvent();
                if (TryCreateEventFromTextAxisEvent(parsedEvent, simulationPlan, ref lastElapsed, out var missionEvent))
                {
                    _plan.Events.Add(missionEvent);
                    simulationPlan.Events.Add(missionEvent);
                    importedEvents++;
                }
            }
        }

        if (clearExistingTimeline)
        {
            DiagnosticLog.Write("ImportSelectedTextAxisItems: ApplyAutomaticCostTimelineToPlan");
            ApplyAutomaticCostTimelineToPlan(simulationPlan);
            DiagnosticLog.Write("ImportSelectedTextAxisItems: automatic cost timeline applied");
        }

        AutoConfigureInitialCardOrder(captureUndo: false, refresh: false, updateStatus: false);
        DiagnosticLog.Write("ImportSelectedTextAxisItems: RefreshComputedViews");
        RefreshComputedViews();
        DiagnosticLog.Write("ImportSelectedTextAxisItems: RefreshComputedViews completed");
        OperationStatus = clearExistingTimeline
            ? $"作业导入完成：已清空旧轴并重建，技能 {importedSkills} 个，事件 {importedEvents} 个，跳过 {skipped} 个；费用轴已同步，可撤销。"
            : $"作业导入完成：技能 {importedSkills} 个，事件 {importedEvents} 个，跳过 {skipped} 个；可撤销。";
    }

    public void AddSkillCast(SkillKind kind)
    {
        AddSkillCastCore(
            kind,
            CountdownToElapsed(SkillTimeSeconds),
            kind == SkillKind.Ex ? SkillExCost : null,
            applyDragSnap: false);
    }

    public void AddSkillCastAt(SkillKind kind, double seconds, int? costOverride)
    {
        AddSkillCastCore(kind, seconds, costOverride, applyDragSnap: true);
    }

    private void AddSkillCastCore(SkillKind kind, double elapsedSeconds, int? costOverride, bool applyDragSnap)
    {
        if (SelectedStudent is not { } student)
        {
            OperationStatus = "添加失败：未选择学生";
            return;
        }

        var time = applyDragSnap ? SnapTime(elapsedSeconds) : NormalizeElapsedTime(elapsedSeconds);
        EnsureAutomaticDefaultTargetForKind(kind);
        var exOption = kind == SkillKind.Ex && HasMultipleEx ? SelectedExOption : null;
        var effectTargets = kind == SkillKind.Ex && HasMultipleExEffects
            ? _exEffectTargets.ToArray()
            : null;
        var target = effectTargets is { Length: > 0 }
            ? effectTargets[0]
            : ResolveTarget(student, kind);
        var effect = kind == SkillKind.Ex ? exOption?.EffectKind ?? student.ExType : student.NormalType;
        var templateCost = kind == SkillKind.Ex
            ? ResolveSkillTemplateCost(student, exOption?.Id ?? string.Empty)
            : 0;
        costOverride = kind == SkillKind.Ex
            ? Math.Clamp(costOverride ?? templateCost, 0, 10)
            : null;
        var isManualCostOverride = kind == SkillKind.Ex &&
                                   costOverride.HasValue &&
                                   costOverride.Value != templateCost;
        CaptureSkillSnapshotForUndo();
        _plan.SkillCasts.Add(new SkillCast(
            student.Id,
            kind,
            TimeTick.FromSeconds(time),
            target,
            CostOverride: costOverride,
            EffectKind: effect,
            Id: Guid.NewGuid().ToString("N"),
            ExOptionId: exOption?.Id ?? string.Empty,
            EffectTargets: effectTargets,
            IsCopiedCard: kind == SkillKind.Ex && HasCopyCardMechanicStudent ? SkillUseCopiedCard : null,
            IsCostManualOverride: isManualCostOverride));
        OperationStatus = $"已添加 {student.DisplayName} {(kind == SkillKind.Ex ? "EX" : "NS")} @ {FormatCountdown(time)}";
        SkillTimeSeconds = ElapsedToCountdown(time);
        RefreshComputedViews();
    }

    public void SelectTimelineObject(TimelineBarViewModel bar)
    {
        _selectedTimelineSkillId = bar.Kind is TimelineBarKind.Ex or TimelineBarKind.Normal
            ? bar.SourceSkillId
            : null;
        _selectedTimelineEventId = bar.Kind == TimelineBarKind.Event
            ? bar.SourceEventId
            : null;
        _selectedStageMechanicChangeId = bar.Kind == TimelineBarKind.StageMechanic
            ? bar.SourceStageMechanicChangeId
            : null;
        _selectedStudentMechanicTriggerId = bar.Kind == TimelineBarKind.StudentMechanic
            ? bar.SourceStudentMechanicTriggerId
            : null;
        _selectedCostCheckpointId = null;
        _selectedDirectCostChangeId = null;
        if (!string.IsNullOrWhiteSpace(_selectedTimelineSkillId) &&
            _plan.SkillCasts.FirstOrDefault(item => item.Id == _selectedTimelineSkillId) is { } selectedSkill)
        {
            SelectedStudentId = selectedSkill.StudentId;
        }
        LoadSelectedTimelineEditor();
        OnPropertyChanged(nameof(CanDeleteSelectedTimelineObject));
        OperationStatus = bar.Details.Replace('\n', ' ');
    }

    public void SelectCostMarker(TimelineCostMarkerViewModel marker)
    {
        _selectedTimelineSkillId = null;
        _selectedTimelineEventId = null;
        _selectedStageMechanicChangeId = null;
        _selectedStudentMechanicTriggerId = null;
        _selectedCostCheckpointId = marker.Kind == TimelineCostMarkerKind.RecoveryRate ? marker.Id : null;
        _selectedDirectCostChangeId = marker.Kind == TimelineCostMarkerKind.DirectChange ? marker.Id : null;
        LoadSelectedTimelineEditor();
        OnPropertyChanged(nameof(CanDeleteSelectedTimelineObject));
        OperationStatus = marker.Details.Replace('\n', ' ');
    }

    public void ClearTimelineSelection()
    {
        _selectedTimelineSkillId = null;
        _selectedTimelineEventId = null;
        _selectedStageMechanicChangeId = null;
        _selectedStudentMechanicTriggerId = null;
        _selectedCostCheckpointId = null;
        _selectedDirectCostChangeId = null;
        _selectedTimelineKind = TimelineSelectionKind.None;
        NotifySelectedTimelineEditorProperties();
        OnPropertyChanged(nameof(CanDeleteSelectedTimelineObject));
    }

    public void BeginSkillDrag(string skillId)
    {
        if (_plan.SkillCasts.Any(skill => skill.Id == skillId))
        {
            _dragStartSnapshot = CreateTimelineEditSnapshot();
        }
    }

    private async Task RunTextAxisImportStatusTimer(
        Func<string> stageProvider,
        System.Diagnostics.Stopwatch stopwatch,
        CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            TextAxisImportStatus = $"{stageProvider()} | 已用时 {stopwatch.Elapsed.TotalSeconds:0.0}s";
            await Task.Delay(500, cancellationToken);
        }
    }

    public void MoveSkillCast(string skillId, double seconds)
    {
        var index = _plan.SkillCasts.FindIndex(skill => skill.Id == skillId);
        if (index < 0)
        {
            return;
        }

        var snapped = SnapTime(seconds);
        var newTime = TimeTick.FromSeconds(snapped);
        if (_plan.SkillCasts[index].CastTime == newTime)
        {
            return;
        }

        _plan.SkillCasts[index] = _plan.SkillCasts[index] with { CastTime = newTime };
        OperationStatus = $"移动技能至 {FormatCountdown(snapped)}";
        RefreshComputedViews();
    }

    public double? GetSkillCastTime(string skillId) =>
        _plan.SkillCasts.FirstOrDefault(skill => skill.Id == skillId)?.CastTime.TotalSeconds;

    public void CompleteSkillDrag()
    {
        if (_dragStartSnapshot is null)
        {
            LoadSelectedTimelineEditor();
            return;
        }

        if (!SnapshotMatchesCurrentPlan(_dragStartSnapshot))
        {
            _undoSkillSnapshots.Push(_dragStartSnapshot);
            _redoSkillSnapshots.Clear();
        }

        _dragStartSnapshot = null;
        LoadSelectedTimelineEditor();
    }

    public void DeleteSkillCast(string skillId)
    {
        var index = _plan.SkillCasts.FindIndex(skill => skill.Id == skillId);
        if (index < 0)
        {
            return;
        }

        CaptureSkillSnapshotForUndo();
        var removed = _plan.SkillCasts[index];
        _plan.SkillCasts.RemoveAt(index);
        OperationStatus = $"已删除 {(removed.Kind == SkillKind.Ex ? "EX" : "NS")}";
        RefreshComputedViews();
        ClearTimelineSelection();
    }

    public void AddMissionEvent()
    {
        var start = NormalizeElapsedTime(CountdownToElapsed(Math.Max(EventStartSeconds, EventEndSeconds)));
        var end = NormalizeElapsedTime(CountdownToElapsed(Math.Min(EventStartSeconds, EventEndSeconds)));
        CaptureSkillSnapshotForUndo();
        _plan.Events.Add(new MissionEvent(
            TimeTick.FromSeconds(start),
            TimeTick.FromSeconds(end),
            EventNote.Trim(),
            Guid.NewGuid().ToString("N")));
        OperationStatus = $"已添加关卡事件 @ {FormatCountdown(start)}";
        RefreshComputedViews();
    }

    public void BeginEventDrag(string eventId)
    {
        if (_plan.Events.Any(item => item.Id == eventId))
        {
            _dragStartSnapshot = CreateTimelineEditSnapshot();
        }
    }

    public void MoveMissionEvent(string eventId, double startSeconds)
    {
        var index = _plan.Events.FindIndex(item => item.Id == eventId);
        if (index < 0)
        {
            return;
        }

        var item = _plan.Events[index];
        var duration = Math.Max(0, item.EndTime.TotalSeconds - item.StartTime.TotalSeconds);
        var snapped = Math.Clamp(SnapTime(startSeconds), 0, Math.Max(0, MissionDurationSeconds - duration));
        var newStart = TimeTick.FromSeconds(snapped);
        var newEnd = TimeTick.FromSeconds(snapped + duration);
        if (item.StartTime == newStart && item.EndTime == newEnd)
        {
            return;
        }

        _plan.Events[index] = item with { StartTime = newStart, EndTime = newEnd };
        OperationStatus = $"移动关卡事件至 {FormatCountdown(snapped)}";
        RefreshComputedViews();
    }

    public double? GetMissionEventStartTime(string eventId) =>
        _plan.Events.FirstOrDefault(item => item.Id == eventId)?.StartTime.TotalSeconds;

    public void DeleteMissionEvent(string eventId)
    {
        var index = _plan.Events.FindIndex(item => item.Id == eventId);
        if (index < 0)
        {
            return;
        }

        CaptureSkillSnapshotForUndo();
        _plan.Events.RemoveAt(index);
        OperationStatus = "已删除关卡事件";
        RefreshComputedViews();
        ClearTimelineSelection();
    }

    public void AddStageMechanicPoint()
    {
        if (SelectedStageMechanicChoice is not { IsPointMechanism: true } choice)
        {
            OperationStatus = "添加失败：当前关卡没有可用机制";
            return;
        }

        if (choice.RequiresTarget && SelectedStageMechanicTargetOption is null)
        {
            OperationStatus = "添加失败：当前机制需要选择对象";
            return;
        }

        var elapsed = CountdownToElapsed(StageMechanicPointTimeSeconds);
        var note = StageMechanicNote.Trim();
        if (choice.MechanismId == StageMechanicsCodec.SendOff &&
            SelectedStageMechanicTargetOption is { } sendOffTarget)
        {
            note = string.IsNullOrWhiteSpace(note)
                ? $"送人：{sendOffTarget.Label}"
                : $"送人：{sendOffTarget.Label}｜{note}";
        }
        CaptureSkillSnapshotForUndo();
        _plan.StageMechanicChanges.Add(new StageMechanicChangePoint(
            choice.MechanismId,
            TimeTick.FromSeconds(NormalizeElapsedTime(elapsed)),
            null,
            false,
            Guid.NewGuid().ToString("N"),
            note)
        {
            Target = SelectedStageMechanicTargetOption?.Target
        });
        OperationStatus = $"已添加机制变化点：{choice.DisplayName} @ {FormatCountdown(elapsed)}";
        RefreshComputedViews();
    }

    public void AddStageMechanicInterval()
    {
        if (SelectedStageMechanicChoice is not { IsIntervalMechanism: true } choice)
        {
            OperationStatus = "添加失败：当前关卡没有可用机制";
            return;
        }

        var start = CountdownToElapsed(Math.Max(StageMechanicIntervalStartSeconds, StageMechanicIntervalEndSeconds));
        var end = CountdownToElapsed(Math.Min(StageMechanicIntervalStartSeconds, StageMechanicIntervalEndSeconds));
        var link = string.Equals(choice.TimingMode, StageMechanicTimingModes.FloatingFixedDuration, StringComparison.Ordinal);
        CaptureSkillSnapshotForUndo();
        _plan.StageMechanicChanges.Add(new StageMechanicChangePoint(
            choice.MechanismId,
            TimeTick.FromSeconds(NormalizeElapsedTime(start)),
            TimeTick.FromSeconds(NormalizeElapsedTime(end)),
            link,
            Guid.NewGuid().ToString("N"),
            StageMechanicNote.Trim()));
        OperationStatus = $"已添加机制区间：{choice.DisplayName} @ {FormatCountdown(start)} - {FormatCountdown(end)}";
        RefreshComputedViews();
    }

    public void AddStudentMechanicTrigger()
    {
        if (SelectedStudentMechanicTriggerChoice is not { } choice)
        {
            OperationStatus = "添加失败：当前没有可手动触发的学生机制";
            return;
        }

        var elapsed = CountdownToElapsed(StudentMechanicTriggerTimeSeconds);
        CaptureSkillSnapshotForUndo();
        _plan.StudentMechanicTriggers.Add(new StudentMechanicTriggerPoint(
            choice.StudentId,
            choice.RuleId,
            TimeTick.FromSeconds(NormalizeElapsedTime(elapsed)),
            Guid.NewGuid().ToString("N"),
            StudentMechanicTriggerNote.Trim()));
        OperationStatus = $"已添加学生机制触发点：{choice.DisplayName} @ {FormatCountdown(elapsed)}";
        RefreshComputedViews();
    }

    public void BeginStageMechanicDrag(string changeId)
    {
        if (_plan.StageMechanicChanges.Any(change => change.Id == changeId))
        {
            _dragStartSnapshot = CreateTimelineEditSnapshot();
        }
    }

    public void MoveStageMechanicChange(string changeId, double startSeconds)
    {
        var index = _plan.StageMechanicChanges.FindIndex(change => change.Id == changeId);
        if (index < 0)
        {
            return;
        }

        var item = _plan.StageMechanicChanges[index];
        var duration = item.EndTime is null ? (double?)null : Math.Max(0, item.EndTime.Value.TotalSeconds - item.StartTime.TotalSeconds);
        var snapped = SnapTime(startSeconds);
        var newStart = TimeTick.FromSeconds(snapped);
        var preservesExtendedEnd = item.EndTime is { } existingEnd && existingEnd.Value > _plan.Duration.Value;
        TimeTick? newEnd = duration is null
            ? null
            : TimeTick.FromSeconds(preservesExtendedEnd
                ? snapped + duration.Value
                : NormalizeElapsedTime(snapped + duration.Value));
        if (item.StartTime == newStart && item.EndTime == newEnd)
        {
            return;
        }

        _plan.StageMechanicChanges[index] = item with
        {
            StartTime = newStart,
            EndTime = newEnd,
            IsTimeOverridden = true
        };
        OperationStatus = $"移动机制变化点至 {FormatCountdown(snapped)}";
        RefreshComputedViews();
    }

    public double? GetStageMechanicChangeStartTime(string changeId) =>
        _plan.StageMechanicChanges.FirstOrDefault(change => change.Id == changeId)?.StartTime.TotalSeconds;

    public void BeginStudentMechanicTriggerDrag(string triggerId)
    {
        if (_plan.StudentMechanicTriggers.Any(trigger => trigger.Id == triggerId))
        {
            _dragStartSnapshot = CreateTimelineEditSnapshot();
        }
    }

    public void MoveStudentMechanicTrigger(string triggerId, double seconds)
    {
        var index = _plan.StudentMechanicTriggers.FindIndex(trigger => trigger.Id == triggerId);
        if (index < 0)
        {
            return;
        }

        var item = _plan.StudentMechanicTriggers[index];
        var time = TimeTick.FromSeconds(NormalizeElapsedTime(SnapTime(seconds)));
        if (item.Time == time)
        {
            return;
        }

        _plan.StudentMechanicTriggers[index] = item with { Time = time };
        OperationStatus = $"绉诲姩瀛︾敓鏈哄埗瑙﹀彂鐐硅嚦 {FormatCountdown(time.TotalSeconds)}";
        RefreshComputedViews();
    }

    public double? GetStudentMechanicTriggerTime(string triggerId) =>
        _plan.StudentMechanicTriggers.FirstOrDefault(trigger => trigger.Id == triggerId)?.Time.TotalSeconds;

    public void DeleteStageMechanicChange(string changeId)
    {
        var index = _plan.StageMechanicChanges.FindIndex(change => change.Id == changeId);
        if (index < 0)
        {
            return;
        }

        CaptureSkillSnapshotForUndo();
        if (StageMechanicRuntime.IsAutomaticChangeId(_plan.StageMechanicChanges[index].Id))
        {
            _plan.SuppressedAutomaticStageMechanicIds.Add(_plan.StageMechanicChanges[index].Id);
        }
        _plan.StageMechanicChanges.RemoveAt(index);
        OperationStatus = "已删除机制变化点";
        RefreshComputedViews();
        ClearTimelineSelection();
    }

    public void DeleteStudentMechanicTrigger(string triggerId)
    {
        var index = _plan.StudentMechanicTriggers.FindIndex(trigger => trigger.Id == triggerId);
        if (index < 0)
        {
            return;
        }

        CaptureSkillSnapshotForUndo();
        _plan.StudentMechanicTriggers.RemoveAt(index);
        OperationStatus = "宸插垹闄ゅ鐢熸満鍒惰Е鍙戠偣";
        RefreshComputedViews();
        ClearTimelineSelection();
    }

    public void DeleteSelectedTimelineObject()
    {
        if (!string.IsNullOrWhiteSpace(_selectedTimelineSkillId))
        {
            DeleteSkillCast(_selectedTimelineSkillId);
        }
        else if (!string.IsNullOrWhiteSpace(_selectedTimelineEventId))
        {
            DeleteMissionEvent(_selectedTimelineEventId);
        }
        else if (!string.IsNullOrWhiteSpace(_selectedStageMechanicChangeId))
        {
            DeleteStageMechanicChange(_selectedStageMechanicChangeId);
        }
        else if (!string.IsNullOrWhiteSpace(_selectedStudentMechanicTriggerId))
        {
            DeleteStudentMechanicTrigger(_selectedStudentMechanicTriggerId);
        }
        else if (!string.IsNullOrWhiteSpace(_selectedCostCheckpointId))
        {
            DeleteCostCheckpoint(_selectedCostCheckpointId);
        }
        else if (!string.IsNullOrWhiteSpace(_selectedDirectCostChangeId))
        {
            DeleteDirectCostChange(_selectedDirectCostChangeId);
        }
    }

    public void ApplySelectedTimelineObjectEdits()
    {
        var before = CreateTimelineEditSnapshot();
        if (!string.IsNullOrWhiteSpace(_selectedTimelineSkillId))
        {
            var index = _plan.SkillCasts.FindIndex(item => item.Id == _selectedTimelineSkillId);
            if (index >= 0)
            {
                var item = _plan.SkillCasts[index];
                var student = _plan.Students.FirstOrDefault(candidate => candidate.Id == item.StudentId);
                var countdown = ParseClockOrFallback(SelectedTimelineTimeText, ElapsedToCountdown(item.CastTime.TotalSeconds));
                var elapsed = CountdownToElapsed(countdown);
                var target = SelectedTimelineTargetOption?.Target ?? item.Target;
                var exOption = item.Kind == SkillKind.Ex
                    ? SelectedTimelineExOption
                    : null;
                var templateCost = item.Kind == SkillKind.Ex && student is not null
                    ? ResolveSkillTemplateCost(student, exOption?.Id ?? item.ExOptionId)
                    : 0;
                var previousTemplateCost = item.Kind == SkillKind.Ex && student is not null
                    ? ResolveSkillTemplateCost(student, item.ExOptionId)
                    : 0;
                var previousDisplayedCost = item.IsCostManualOverride
                    ? item.CostOverride ?? previousTemplateCost
                    : ResolveDisplayedSkillCost(item, student) ?? previousTemplateCost;
                var parsedCost = Math.Clamp(
                    ParseIntOrFallback(SelectedTimelineValueText, previousDisplayedCost),
                    0,
                    (int)Math.Ceiling(MissionMaxCost + 10));
                var costValueChangedByEditor = item.Kind == SkillKind.Ex &&
                                               !_selectedTimelineCostEditorTouched &&
                                               !item.IsCostManualOverride &&
                                               parsedCost != previousDisplayedCost;
                var shouldKeepManualCost = item.Kind == SkillKind.Ex &&
                                           (item.IsCostManualOverride || _selectedTimelineCostEditorTouched || costValueChangedByEditor);
                var cost = item.Kind == SkillKind.Ex
                    ? shouldKeepManualCost ? parsedCost : item.CostOverride
                    : item.CostOverride;
                var isManualCostOverride = item.Kind == SkillKind.Ex && shouldKeepManualCost;
                var copiedCardValue = item.Kind == SkillKind.Ex && HasCopyCardMechanicStudent
                    ? item.IsCopiedCard.HasValue || SelectedTimelineUseCopiedCard
                        ? SelectedTimelineUseCopiedCard
                        : (bool?)null
                    : item.IsCopiedCard;
                _plan.SkillCasts[index] = item with
                {
                    CastTime = TimeTick.FromSeconds(elapsed),
                    CostOverride = cost,
                    IsCostManualOverride = isManualCostOverride,
                    Target = target,
                    EffectTargets = item.EffectTargets is { Count: > 0 }
                        ? item.EffectTargets.Select((effectTarget, effectIndex) => effectIndex == 0 ? target : effectTarget).ToArray()
                        : item.EffectTargets,
                    Note = SelectedTimelineNote.Trim(),
                    ExOptionId = exOption?.Id ?? item.ExOptionId,
                    EffectKind = exOption?.EffectKind ?? item.EffectKind,
                    IsCopiedCard = copiedCardValue
                };
            }
        }
        else if (!string.IsNullOrWhiteSpace(_selectedTimelineEventId))
        {
            var index = _plan.Events.FindIndex(item => item.Id == _selectedTimelineEventId);
            if (index >= 0)
            {
                var item = _plan.Events[index];
                var startCountdown = ParseClockOrFallback(SelectedTimelineTimeText, ElapsedToCountdown(item.StartTime.TotalSeconds));
                var endCountdown = ParseClockOrFallback(SelectedTimelineEndTimeText, ElapsedToCountdown(item.EndTime.TotalSeconds));
                var start = CountdownToElapsed(Math.Max(startCountdown, endCountdown));
                var end = CountdownToElapsed(Math.Min(startCountdown, endCountdown));
                _plan.Events[index] = item with
                {
                    StartTime = TimeTick.FromSeconds(start),
                    EndTime = TimeTick.FromSeconds(end),
                    Note = SelectedTimelineNote.Trim()
                };
            }
        }
        else if (!string.IsNullOrWhiteSpace(_selectedStageMechanicChangeId))
        {
            var index = _plan.StageMechanicChanges.FindIndex(item => item.Id == _selectedStageMechanicChangeId);
            if (index >= 0)
            {
                var item = _plan.StageMechanicChanges[index];
                var startCountdown = ParseClockOrFallback(SelectedTimelineTimeText, ElapsedToCountdown(item.StartTime.TotalSeconds));
                var fallbackEnd = item.EndTime?.TotalSeconds ?? item.StartTime.TotalSeconds;
                var fallbackEndCountdown = _plan.Duration.TotalSeconds - fallbackEnd;
                var endCountdown = ParseSignedClockOrFallback(SelectedTimelineEndTimeText, fallbackEndCountdown);
                var startElapsed = _plan.Duration.TotalSeconds - startCountdown;
                var endElapsed = _plan.Duration.TotalSeconds - endCountdown;
                var start = NormalizeElapsedTime(Math.Min(startElapsed, endElapsed));
                var end = item.EndTime is null
                    ? (TimeTick?)null
                    : TimeTick.FromSeconds(NormalizeUnboundedElapsedTime(Math.Max(startElapsed, endElapsed)));
                _plan.StageMechanicChanges[index] = item with
                {
                    StartTime = TimeTick.FromSeconds(start),
                    EndTime = end,
                    Note = SelectedTimelineNote.Trim(),
                    IsTimeOverridden = true
                };
            }
        }
        else if (!string.IsNullOrWhiteSpace(_selectedStudentMechanicTriggerId))
        {
            var index = _plan.StudentMechanicTriggers.FindIndex(item => item.Id == _selectedStudentMechanicTriggerId);
            if (index >= 0)
            {
                var item = _plan.StudentMechanicTriggers[index];
                var countdown = ParseClockOrFallback(SelectedTimelineTimeText, ElapsedToCountdown(item.Time.TotalSeconds));
                _plan.StudentMechanicTriggers[index] = item with
                {
                    Time = TimeTick.FromSeconds(CountdownToElapsed(countdown)),
                    Note = SelectedTimelineNote.Trim()
                };
            }
        }
        else if (!string.IsNullOrWhiteSpace(_selectedCostCheckpointId))
        {
            var index = _plan.CostCheckpoints.FindIndex(item => item.Id == _selectedCostCheckpointId);
            if (index >= 0)
            {
                var item = _plan.CostCheckpoints[index];
                var countdown = ParseClockOrFallback(SelectedTimelineTimeText, ElapsedToCountdown(item.Time.TotalSeconds));
                var scaledSpeed = Math.Clamp(
                    ParseIntOrFallback(SelectedTimelineValueText, (int)Math.Round(item.RecoveryPerSecond * 10000)),
                    0,
                    (int)Math.Round(MissionMaxCost * 10000));
                _plan.CostCheckpoints[index] = item with
                {
                    Time = TimeTick.FromSeconds(CountdownToElapsed(countdown)),
                    RecoveryPerSecond = scaledSpeed / 10000d
                };
            }
        }
        else if (!string.IsNullOrWhiteSpace(_selectedDirectCostChangeId))
        {
            var index = _plan.DirectCostChanges.FindIndex(item => item.Id == _selectedDirectCostChangeId);
            if (index >= 0)
            {
                var item = _plan.DirectCostChanges[index];
                var countdown = ParseClockOrFallback(SelectedTimelineTimeText, ElapsedToCountdown(item.Time.TotalSeconds));
                var amount = ClampFinite(
                    ParseDoubleOrFallback(SelectedTimelineValueText, item.Amount),
                    -MissionMaxCost,
                    MissionMaxCost);
                _plan.DirectCostChanges[index] = item with
                {
                    Time = TimeTick.FromSeconds(CountdownToElapsed(countdown)),
                    Amount = amount,
                    Note = SelectedTimelineNote.Trim()
                };
            }
        }

        var changed = !SnapshotMatchesCurrentPlan(before);
        if (changed)
        {
            _dragStartSnapshot = null;
            _undoSkillSnapshots.Push(before);
            _redoSkillSnapshots.Clear();
        }

        _selectedTimelineCostEditorTouched = false;
        if (changed)
        {
            RefreshComputedViews();
            LoadSelectedTimelineEditor();
            OperationStatus = "已应用选中对象的修改";
        }
    }

    public void ApplySelectedTimelineObjectEditsFromEditor()
    {
        if (_isLoadingSelectedTimelineEditor || !HasSelectedTimelineObject)
        {
            return;
        }

        ApplySelectedTimelineObjectEdits();
    }

    public void MarkSelectedTimelineCostOverrideTouchedFromEditor()
    {
        _selectedTimelineCostTextOnFocus = SelectedTimelineValueText;
    }

    public void ToggleSelectedTimelineCostManualOverrideFromEditor()
    {
        if (_isLoadingSelectedTimelineEditor ||
            _selectedTimelineKind != TimelineSelectionKind.Ex ||
            string.IsNullOrWhiteSpace(_selectedTimelineSkillId))
        {
            return;
        }

        if (SelectedTimelineHasCostManualOverride)
        {
            ClearSelectedTimelineCostManualOverrideFromEditor();
            return;
        }

        _selectedTimelineCostEditorTouched = true;
        ApplySelectedTimelineObjectEdits();
        OperationStatus = "已启用费用超控";
    }

    public void ClearSelectedTimelineCostManualOverrideFromEditor()
    {
        if (_selectedTimelineKind != TimelineSelectionKind.Ex ||
            string.IsNullOrWhiteSpace(_selectedTimelineSkillId))
        {
            return;
        }

        var index = _plan.SkillCasts.FindIndex(item => item.Id == _selectedTimelineSkillId);
        if (index < 0)
        {
            return;
        }

        var before = CreateTimelineEditSnapshot();
        _plan.SkillCasts[index] = _plan.SkillCasts[index] with
        {
            CostOverride = null,
            IsCostManualOverride = false
        };
        _selectedTimelineCostEditorTouched = false;

        if (!SnapshotMatchesCurrentPlan(before))
        {
            _undoSkillSnapshots.Push(before);
            _redoSkillSnapshots.Clear();
        }

        RefreshComputedViews();
        LoadSelectedTimelineEditor();
        OperationStatus = "已取消费用超控并重新计算费用";
    }

    public void AddCostCheckpoint()
    {
        AddCostCheckpointCore(CountdownToElapsed(RecoveryNodeTimeSeconds), applyDragSnap: false);
    }

    public void AddCostCheckpointAt(double seconds)
    {
        AddCostCheckpointCore(seconds, applyDragSnap: true);
    }

    public void AutomaticallySetCostTimeline()
    {
        CaptureSkillSnapshotForUndo();
        var generated = ApplyAutomaticCostTimelineToPlan(_plan);

        var mechanismSummary = generated.Descriptions.Count == 0
            ? "未启用学生特殊机制"
            : string.Join("；", generated.Descriptions);
        OperationStatus = $"已自动重建费用轴：{mechanismSummary}。本次操作可撤销。";
        RefreshComputedViews();
        ClearTimelineSelection();
    }

    public void RecalculateExSkillCosts()
    {
        var exCount = _plan.SkillCasts.Count(cast => cast.Kind == SkillKind.Ex);
        if (exCount == 0)
        {
            OperationStatus = "当前作战计划没有 EX 技能记录，无需重算费用";
            return;
        }

        CaptureSkillSnapshotForUndo();
        DiagnosticLog.Write($"RecalculateExSkillCosts: start | exCount={exCount}");
        for (var index = 0; index < _plan.SkillCasts.Count; index++)
        {
            var cast = _plan.SkillCasts[index];
            if (cast.Kind == SkillKind.Ex)
            {
                _plan.SkillCasts[index] = cast with
                {
                    CostOverride = null,
                    IsCostManualOverride = false
                };
            }
        }

        var result = new CostTimelineCalculator().Calculate(_plan);
        for (var index = 0; index < _plan.SkillCasts.Count; index++)
        {
            var cast = _plan.SkillCasts[index];
            if (cast.Kind != SkillKind.Ex)
            {
                continue;
            }

            var fallbackCost = _plan.Students.FirstOrDefault(student => student.Id == cast.StudentId) is { } student
                ? ResolveSkillTemplateCost(student, cast.ExOptionId)
                : 0;
            var resolvedCost = result.ResolvedCostFor(cast.Id) ?? fallbackCost;
            _plan.SkillCasts[index] = cast with
            {
                CostOverride = Math.Max(0, resolvedCost),
                IsCostManualOverride = false
            };
        }

        DiagnosticLog.Write("RecalculateExSkillCosts: completed");
        OperationStatus = $"已重算 {exCount} 个 EX 的费用，并清除费用超控";
        RefreshComputedViews();
        LoadSelectedTimelineEditor();
    }

    private AutomaticCostTimeline ApplyAutomaticCostTimelineToPlan(MissionPlan sourcePlan)
    {
        using var operation = DiagnosticLog.Begin(
            "ApplyAutomaticCostTimelineToPlan",
            $"students={sourcePlan.Students.Count}; skills={sourcePlan.SkillCasts.Count}; " +
            $"stageChanges={sourcePlan.StageMechanicChanges.Count}");
        DiagnosticLog.Write("ApplyAutomaticCostTimelineToPlan: synchronize source stage mechanics");
        StageMechanicRuntime.Synchronize(sourcePlan);
        if (!ReferenceEquals(sourcePlan, _plan))
        {
            StageMechanicRuntime.Synchronize(_plan);
        }
        DiagnosticLog.Write("ApplyAutomaticCostTimelineToPlan: build automatic timeline");
        var generated = new AutomaticCostTimelineBuilder().Build(sourcePlan);
        DiagnosticLog.Write(
            $"ApplyAutomaticCostTimelineToPlan: built | costNodes={generated.CostCheckpoints.Count}; " +
            $"directChanges={generated.DirectCostChanges.Count}");
        _plan.CostCheckpoints.Clear();
        _plan.CostCheckpoints.AddRange(generated.CostCheckpoints);
        _plan.DirectCostChanges.Clear();
        _plan.DirectCostChanges.AddRange(generated.DirectCostChanges);
        return generated;
    }

    private void AddCostCheckpointCore(double elapsedSeconds, bool applyDragSnap)
    {
        CaptureSkillSnapshotForUndo();
        var time = applyDragSnap ? SnapTime(elapsedSeconds) : NormalizeElapsedTime(elapsedSeconds);
        _plan.CostCheckpoints.Add(new CostCheckpoint(
            TimeTick.FromSeconds(time),
            RecoveryPerSecond,
            Guid.NewGuid().ToString("N"),
            "用户手动添加"));
        OperationStatus = $"已添加回费速度节点 @ {FormatCountdown(time)}";
        RefreshComputedViews();
    }

    public void AddDirectCostChange()
    {
        AddDirectCostChangeCore(CountdownToElapsed(DirectChangeTimeSeconds), applyDragSnap: false);
    }

    public void AddDirectCostChangeAt(double seconds)
    {
        AddDirectCostChangeCore(seconds, applyDragSnap: true);
    }

    private void AddDirectCostChangeCore(double elapsedSeconds, bool applyDragSnap)
    {
        CaptureSkillSnapshotForUndo();
        var time = applyDragSnap ? SnapTime(elapsedSeconds) : NormalizeElapsedTime(elapsedSeconds);
        _plan.DirectCostChanges.Add(new DirectCostChange(
            TimeTick.FromSeconds(time),
            DirectChangeAmount,
            DirectChangeNote.Trim(),
            Guid.NewGuid().ToString("N"),
            "用户手动添加"));
        OperationStatus = $"已添加费用增减 @ {FormatCountdown(time)}";
        RefreshComputedViews();
    }

    public double SnapTimelineTime(double seconds) => SnapTime(seconds);

    public void BeginCostMarkerDrag(string id, TimelineCostMarkerKind kind)
    {
        var exists = kind == TimelineCostMarkerKind.RecoveryRate
            ? _plan.CostCheckpoints.Any(item => item.Id == id)
            : _plan.DirectCostChanges.Any(item => item.Id == id);
        if (exists)
        {
            _dragStartSnapshot = CreateTimelineEditSnapshot();
        }
    }

    public void MoveCostMarker(string id, TimelineCostMarkerKind kind, double seconds)
    {
        var snapped = SnapTime(seconds);
        if (kind == TimelineCostMarkerKind.RecoveryRate)
        {
            var index = _plan.CostCheckpoints.FindIndex(item => item.Id == id);
            if (index < 0 || _plan.CostCheckpoints[index].Time.TotalSeconds == snapped)
            {
                return;
            }
            _plan.CostCheckpoints[index] = _plan.CostCheckpoints[index] with { Time = TimeTick.FromSeconds(snapped) };
        }
        else
        {
            var index = _plan.DirectCostChanges.FindIndex(item => item.Id == id);
            if (index < 0 || _plan.DirectCostChanges[index].Time.TotalSeconds == snapped)
            {
                return;
            }
            _plan.DirectCostChanges[index] = _plan.DirectCostChanges[index] with { Time = TimeTick.FromSeconds(snapped) };
        }

        OperationStatus = $"移动费用对象至 {FormatCountdown(snapped)}";
        RefreshComputedViews();
    }

    public double? GetCostMarkerTime(string id, TimelineCostMarkerKind kind) =>
        kind == TimelineCostMarkerKind.RecoveryRate
            ? _plan.CostCheckpoints.FirstOrDefault(item => item.Id == id)?.Time.TotalSeconds
            : _plan.DirectCostChanges.FirstOrDefault(item => item.Id == id)?.Time.TotalSeconds;

    public void DeleteCostCheckpoint(string id)
    {
        var index = _plan.CostCheckpoints.FindIndex(item => item.Id == id);
        if (index < 0)
        {
            return;
        }
        CaptureSkillSnapshotForUndo();
        _plan.CostCheckpoints.RemoveAt(index);
        OperationStatus = "已删除回费速度节点";
        RefreshComputedViews();
        ClearTimelineSelection();
    }

    public void DeleteDirectCostChange(string id)
    {
        var index = _plan.DirectCostChanges.FindIndex(item => item.Id == id);
        if (index < 0)
        {
            return;
        }
        CaptureSkillSnapshotForUndo();
        _plan.DirectCostChanges.RemoveAt(index);
        OperationStatus = "已删除费用增减事件";
        RefreshComputedViews();
        ClearTimelineSelection();
    }

    public void UndoSkillEdit(bool preserveSelection = false)
    {
        if (_undoSkillSnapshots.Count == 0)
        {
            OperationStatus = "没有可撤销的技能编辑";
            return;
        }

        var selection = preserveSelection ? CaptureTimelineSelectionState() : null;
        _redoSkillSnapshots.Push(CreateTimelineEditSnapshot());
        RestoreTimelineEditSnapshot(_undoSkillSnapshots.Pop());
        if (selection is not null)
        {
            RestoreTimelineSelectionState(selection);
        }
        OperationStatus = "已撤销时间轴编辑";
    }

    public void RedoSkillEdit(bool preserveSelection = false)
    {
        if (_redoSkillSnapshots.Count == 0)
        {
            OperationStatus = "没有可重做的技能编辑";
            return;
        }

        var selection = preserveSelection ? CaptureTimelineSelectionState() : null;
        _undoSkillSnapshots.Push(CreateTimelineEditSnapshot());
        RestoreTimelineEditSnapshot(_redoSkillSnapshots.Pop());
        if (selection is not null)
        {
            RestoreTimelineSelectionState(selection);
        }
        OperationStatus = "已重做时间轴编辑";
    }

    public void ReplaceStudents(IReadOnlyList<StudentSnapshot> students)
    {
        if (_plan.Students.SequenceEqual(students))
        {
            return;
        }

        CaptureSkillSnapshotForUndo();
        var selectedIds = students.Select(student => student.Id).ToHashSet(StringComparer.Ordinal);
        _plan.Students.Clear();
        _plan.Students.AddRange(students);
        _plan.SkillCasts.RemoveAll(skill => !selectedIds.Contains(skill.StudentId));
        for (var index = 0; index < _plan.SkillCasts.Count; index++)
        {
            var skill = _plan.SkillCasts[index];
            var target = skill.Target.Kind == UnitKind.Student && !selectedIds.Contains(skill.Target.Id)
                ? UnitRef.MainEnemy(_plan.MainEnemy?.Id ?? "main-enemy")
                : skill.Target;
            var effectTargets = MapEffectTargets(skill.EffectTargets, effectTarget =>
                effectTarget.Kind == UnitKind.Student && !selectedIds.Contains(effectTarget.Id)
                    ? UnitRef.MainEnemy(_plan.MainEnemy?.Id ?? "main-enemy")
                    : effectTarget);
            if (target != skill.Target || !ReferenceEquals(effectTargets, skill.EffectTargets))
            {
                _plan.SkillCasts[index] = skill with
                {
                    Target = target,
                    EffectTargets = effectTargets
                };
            }
        }
        _plan.CompactStudentIds.RemoveWhere(studentId => !selectedIds.Contains(studentId));

        if (!selectedIds.Contains(_selectedStudentId))
        {
            _selectedStudentId = students.FirstOrDefault()?.Id ?? string.Empty;
        }

        SkillExCost = SelectedStudent?.ExCost ?? 0;
        RebuildStudentSkillChoices();
        AutoConfigureInitialCardOrder(captureUndo: false, refresh: false, updateStatus: false);
        RebuildTargetOptions();
        ResetRecoveryFormula();
        OperationStatus = $"学生列表已更新：{students.Count} 人";
        RefreshComputedViews();
        OnPropertyChanged(nameof(SelectedStudentId));
        OnPropertyChanged(nameof(SelectedStudent));
        OnPropertyChanged(nameof(SelectedStudentSummary));
    }

    public bool ReplaceStudent(string oldStudentId, StudentSnapshot replacement)
    {
        var index = _plan.Students.FindIndex(student => student.Id == oldStudentId);
        if (index < 0 ||
            _plan.Students.Any(student => student.Id == replacement.Id && student.Id != oldStudentId))
        {
            return false;
        }

        var oldStudent = _plan.Students[index];
        CaptureSkillSnapshotForUndo();
        _plan.Students[index] = replacement;

        for (var skillIndex = 0; skillIndex < _plan.SkillCasts.Count; skillIndex++)
        {
            var skill = _plan.SkillCasts[skillIndex];
            var newStudentId = skill.StudentId == oldStudentId ? replacement.Id : skill.StudentId;
            var newCostOverride = skill.CostOverride;
            if (skill.StudentId == oldStudentId &&
                skill.Kind == SkillKind.Ex &&
                !skill.IsCostManualOverride)
            {
                newCostOverride = ResolveSkillTemplateCost(replacement, skill.ExOptionId);
            }
            var newTarget = skill.Target.Kind == UnitKind.Student && skill.Target.Id == oldStudentId
                ? UnitRef.Student(replacement.Id)
                : skill.Target;
            var newEffectTargets = MapEffectTargets(skill.EffectTargets, target =>
                target.Kind == UnitKind.Student && target.Id == oldStudentId
                    ? UnitRef.Student(replacement.Id)
                    : target);
            if (newStudentId != skill.StudentId || newTarget != skill.Target || newCostOverride != skill.CostOverride ||
                !ReferenceEquals(newEffectTargets, skill.EffectTargets))
            {
                _plan.SkillCasts[skillIndex] = skill with
                {
                    StudentId = newStudentId,
                    Target = newTarget,
                    EffectTargets = newEffectTargets,
                    CostOverride = newCostOverride
                };
            }
        }

        if (_plan.CompactStudentIds.Remove(oldStudentId))
        {
            _plan.CompactStudentIds.Add(replacement.Id);
        }
        if (_selectedStudentId == oldStudentId)
        {
            _selectedStudentId = replacement.Id;
        }

        SkillExCost = SelectedStudent?.ExCost ?? 0;
        RebuildStudentSkillChoices();
        AutoConfigureInitialCardOrder(captureUndo: false, refresh: false, updateStatus: false);
        RebuildTargetOptions();
        ClearTimelineSelection();
        RefreshComputedViews();
        OnPropertyChanged(nameof(SelectedStudentId));
        OnPropertyChanged(nameof(SelectedStudent));
        OnPropertyChanged(nameof(SelectedStudentSummary));
        OperationStatus = $"已将 {oldStudent.DisplayName} 替换为 {replacement.DisplayName}；技能和目标引用已迁移，可撤销。";
        return true;
    }

    public IReadOnlyList<string> GetStudentExportConflicts(string? directory = null) =>
        Students
            .Select(student => Path.Combine(
                directory ?? GetDefaultStudentExportDirectory(),
                (string.IsNullOrWhiteSpace(student.FileName) ? student.DisplayName : student.FileName) + ".json"))
            .Where(File.Exists)
            .ToArray();

    public int ExportStudents(string? directory = null)
    {
        if (Students.Count == 0)
        {
            OperationStatus = "没有可导出的学生";
            return 0;
        }

        try
        {
            directory ??= GetDefaultStudentExportDirectory();
            var writer = new BatLJsonFileCodec();
            foreach (var student in Students)
            {
                writer.SaveStudent(student, directory);
            }
            OperationStatus = $"已导出 {Students.Count} 个学生至 {directory}";
            return Students.Count;
        }
        catch (Exception ex)
        {
            OperationStatus = $"导出失败：{ex.Message}";
            return 0;
        }
    }

    public void AddOtherUnit()
    {
        var displayName = NewOtherUnitName.Trim();
        if (string.IsNullOrWhiteSpace(displayName))
        {
            OperationStatus = "添加失败：其他单位名称不能为空";
            return;
        }
        if (_plan.OtherUnits.Any(unit => string.Equals(unit.DisplayName, displayName, StringComparison.Ordinal)))
        {
            OperationStatus = $"添加失败：已存在其他单位 {displayName}";
            return;
        }

        CaptureSkillSnapshotForUndo();
        _plan.OtherUnits.Add(new EnemySnapshot($"other-{Guid.NewGuid():N}", displayName));
        NewOtherUnitName = string.Empty;
        RebuildTargetOptions(selectDefault: true);
        RefreshComputedViews();
        OperationStatus = $"已添加其他单位 {displayName}";
    }

    public void DeleteOtherUnit(string unitId)
    {
        var index = _plan.OtherUnits.FindIndex(unit => unit.Id == unitId);
        if (index < 0)
        {
            return;
        }

        CaptureSkillSnapshotForUndo();
        var removed = _plan.OtherUnits[index];
        _plan.OtherUnits.RemoveAt(index);
        RetargetRemovedOtherUnits(new HashSet<string>([unitId], StringComparer.Ordinal));
        RebuildTargetOptions(selectDefault: true);
        RefreshComputedViews();
        OperationStatus = $"已删除其他单位 {removed.DisplayName}";
    }

    public void ClearOtherUnits()
    {
        if (_plan.OtherUnits.Count == 0)
        {
            return;
        }

        CaptureSkillSnapshotForUndo();
        var removedIds = _plan.OtherUnits.Select(unit => unit.Id).ToHashSet(StringComparer.Ordinal);
        _plan.OtherUnits.Clear();
        RetargetRemovedOtherUnits(removedIds);
        RebuildTargetOptions(selectDefault: true);
        RefreshComputedViews();
        OperationStatus = "已清空其他单位";
    }

    private void RetargetRemovedOtherUnits(IReadOnlySet<string> removedIds)
    {
        for (var index = 0; index < _plan.SkillCasts.Count; index++)
        {
            var skill = _plan.SkillCasts[index];
            if (skill.Target.Kind == UnitKind.OtherUnit && removedIds.Contains(skill.Target.Id))
            {
                _plan.SkillCasts[index] = skill with
                {
                    Target = UnitRef.MainEnemy(_plan.MainEnemy?.Id ?? "main-enemy"),
                    EffectTargets = MapEffectTargets(skill.EffectTargets, target =>
                        target.Kind == UnitKind.OtherUnit && removedIds.Contains(target.Id)
                            ? UnitRef.MainEnemy(_plan.MainEnemy?.Id ?? "main-enemy")
                            : target)
                };
            }
            else if (skill.EffectTargets?.Any(target => target.Kind == UnitKind.OtherUnit && removedIds.Contains(target.Id)) == true)
            {
                _plan.SkillCasts[index] = skill with
                {
                    EffectTargets = MapEffectTargets(skill.EffectTargets, target =>
                        target.Kind == UnitKind.OtherUnit && removedIds.Contains(target.Id)
                            ? UnitRef.MainEnemy(_plan.MainEnemy?.Id ?? "main-enemy")
                            : target)
                };
            }
        }
    }

    private static IReadOnlyList<UnitRef>? MapEffectTargets(
        IReadOnlyList<UnitRef>? targets,
        Func<UnitRef, UnitRef> map)
    {
        if (targets is not { Count: > 0 })
        {
            return targets;
        }
        var mapped = targets.Select(map).ToArray();
        return mapped.SequenceEqual(targets) ? targets : mapped;
    }

    private static CardOrderSimulationStateViewModel BuildCardOrderState(
        IReadOnlyList<CardOrderSimulationCardState?> hand,
        IReadOnlyList<CardOrderSimulationCardState> deck,
        IReadOnlyDictionary<string, StudentSnapshot> studentsById,
        CardOrderSimulationCardState? nextCard,
        double currentSeconds,
        IReadOnlyDictionary<string, double> unavailableUntilByStudentId)
    {
        var handCards = hand
            .Where(card => card is not null && studentsById.ContainsKey(card.StudentId))
            .Select(card => new CardOrderSimulationCardViewModel(
                studentsById[card!.StudentId],
                ReferenceEquals(card, nextCard),
                card.Kind == CardOrderCardKind.Copied,
                card.IsCopyTransformPending,
                card.IsCopyTransformPending ||
                card.UnavailableUntilSeconds > currentSeconds ||
                unavailableUntilByStudentId.GetValueOrDefault(card.StudentId) > currentSeconds,
                WorkspacePaths.Root))
            .ToArray();
        var deckCards = deck
            .Where(card => studentsById.ContainsKey(card.StudentId))
            .Select(card => new CardOrderSimulationCardViewModel(
                studentsById[card.StudentId],
                ReferenceEquals(card, nextCard),
                false,
                false,
                false,
                WorkspacePaths.Root))
            .ToArray();
        return new CardOrderSimulationStateViewModel(handCards, deckCards);
    }

    private sealed class CardOrderSimulationCardState(
        string studentId,
        CardOrderCardKind kind = CardOrderCardKind.Regular,
        CopiedCard? copiedCard = null)
    {
        public string StudentId { get; private set; } = studentId;

        public CardOrderCardKind Kind { get; private set; } = kind;

        public CopiedCard? CopiedCard { get; private set; } = copiedCard;

        public bool IsCopyTransformPending { get; private set; }

        public double UnavailableUntilSeconds { get; private set; }

        public void MarkUnavailableUntil(double seconds) =>
            UnavailableUntilSeconds = Math.Max(UnavailableUntilSeconds, seconds);

        public void BeginCopyTransform() => IsCopyTransformPending = true;

        public void CompleteCopyTransform(CopiedCard copiedCard)
        {
            StudentId = copiedCard.TargetStudentId;
            Kind = CardOrderCardKind.Copied;
            CopiedCard = copiedCard;
            IsCopyTransformPending = false;
        }
    }

    private sealed record PendingCopiedCard(
        double ReadySeconds,
        CardOrderSimulationCardState Card,
        CopiedCard CopiedCard);

    private static void DrawCardOrderDeckTop(
        IList<CardOrderSimulationCardState?> hand,
        IList<CardOrderSimulationCardState> deck,
        int handIndex)
    {
        if (deck.Count == 0)
        {
            hand[handIndex] = null;
            return;
        }

        hand[handIndex] = deck[0];
        deck.RemoveAt(0);
    }

    private static string AppendCardOrderMessage(string current, string next) =>
        string.IsNullOrWhiteSpace(current) ? next : $"{current} {next}";

    private static string PrependCardOrderMessage(string current, string next) =>
        string.IsNullOrWhiteSpace(current) ? next : $"{next}{current}";

    private static string FormatCardActionExLabel(SkillCast skill, StudentSnapshot student)
    {
        var options = StudentSkillEffectResolver.GetExOptions(student);
        if (options.Count <= 1)
        {
            return "EX";
        }

        var option = StudentSkillEffectResolver.ResolveExOption(student, skill.ExOptionId);
        if (option is null)
        {
            return "EX ?";
        }

        var roman = ExOptionRomanLabel(option.OptionId);
        return string.IsNullOrWhiteSpace(option.Label) ||
               string.Equals(option.Label, roman, StringComparison.OrdinalIgnoreCase) ||
               string.Equals(option.Label, "EX", StringComparison.OrdinalIgnoreCase)
            ? roman
            : $"{roman} {option.Label}";
    }

    private static string ExOptionRomanLabel(string optionId)
    {
        var digits = new string(optionId.Where(char.IsDigit).ToArray());
        return int.TryParse(digits, out var number) ? number switch
        {
            1 => "EX I",
            2 => "EX II",
            3 => "EX III",
            4 => "EX IV",
            _ => $"EX {number}"
        } : "EX";
    }

    public void SetStudentCompact(string studentId, bool isCompact)
    {
        if (isCompact)
        {
            _plan.CompactStudentIds.Add(studentId);
        }
        else
        {
            _plan.CompactStudentIds.Remove(studentId);
        }

        OperationStatus = isCompact ? "已切换为简要显示" : "已恢复完整显示";
        RefreshComputedViews();
    }

    public void MoveStudent(string studentId, int insertionIndex)
    {
        var sourceIndex = _plan.Students.FindIndex(student => student.Id == studentId);
        if (sourceIndex < 0)
        {
            return;
        }

        var student = _plan.Students[sourceIndex];
        var targetIndex = Math.Clamp(insertionIndex, 0, _plan.Students.Count);
        if (sourceIndex < targetIndex)
        {
            targetIndex--;
        }
        targetIndex = Math.Clamp(targetIndex, 0, _plan.Students.Count - 1);
        if (targetIndex == sourceIndex)
        {
            return;
        }

        CaptureSkillSnapshotForUndo();
        _plan.Students.RemoveAt(sourceIndex);
        _plan.Students.Insert(targetIndex, student);

        RebuildStudentSkillChoices();
        AutoConfigureInitialCardOrder(captureUndo: false, refresh: false, updateStatus: false);
        RebuildTargetOptions();
        OperationStatus = $"已移动 {student.DisplayName} 至第 {targetIndex + 1} 位";
        RefreshComputedViews();
    }

    public void AutoConfigureInitialCardOrder(
        bool captureUndo = true,
        bool refresh = true,
        bool updateStatus = true)
    {
        if (captureUndo)
        {
            CaptureSkillSnapshotForUndo();
        }

        _plan.InitialCardOrderStudentIds.Clear();
        _plan.InitialCardOrderStudentIds.AddRange(BuildInitialCardOrderFromSkillOrder());
        RebuildInitialCardOrderStudents();
        if (updateStatus)
        {
            OperationStatus = _plan.InitialCardOrderStudentIds.Count == 0
                ? "初始牌序已清空：当前没有上场学生"
                : "已根据技能顺序自动配置初始牌序";
        }
        if (refresh)
        {
            RefreshComputedViews();
        }
    }

    public void MoveInitialCardOrderStudent(string studentId, int insertionIndex)
    {
        EnsureInitialCardOrder(autoConfigureIfEmpty: true);
        var sourceIndex = _plan.InitialCardOrderStudentIds.FindIndex(id => id == studentId);
        if (sourceIndex < 0)
        {
            return;
        }

        var targetIndex = Math.Clamp(insertionIndex, 0, _plan.InitialCardOrderStudentIds.Count);
        if (sourceIndex < targetIndex)
        {
            targetIndex--;
        }
        targetIndex = Math.Clamp(targetIndex, 0, _plan.InitialCardOrderStudentIds.Count - 1);
        if (targetIndex == sourceIndex)
        {
            return;
        }

        CaptureSkillSnapshotForUndo();
        _plan.InitialCardOrderStudentIds.RemoveAt(sourceIndex);
        _plan.InitialCardOrderStudentIds.Insert(targetIndex, studentId);
        RebuildInitialCardOrderStudents();
        OperationStatus = "已调整初始牌序";
        RefreshComputedViews();
    }

    public CardOrderSimulationViewModel BuildOrdinaryCardOrderSimulation()
    {
        EnsureInitialCardOrder(autoConfigureIfEmpty: true);

        var studentsById = _plan.Students.ToDictionary(student => student.Id, StringComparer.Ordinal);
        var initialOrder = _plan.InitialCardOrderStudentIds
            .Where(id => studentsById.ContainsKey(id))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        foreach (var student in _plan.Students)
        {
            if (!initialOrder.Contains(student.Id, StringComparer.Ordinal))
            {
                initialOrder.Add(student.Id);
            }
        }

        var handSize = Math.Min(_plan.IsUnrestrictedBattle ? 5 : 3, initialOrder.Count);
        var hand = initialOrder.Take(handSize)
            .Select(id => (CardOrderSimulationCardState?)new CardOrderSimulationCardState(id))
            .ToList();
        var deck = initialOrder.Skip(handSize)
            .Select(id => new CardOrderSimulationCardState(id))
            .ToList();
        var pendingCopiedCards = new List<PendingCopiedCard>();
        var unavailableUntilByStudentId = new Dictionary<string, double>(StringComparer.Ordinal);
        var rows = new List<CardOrderSimulationRowViewModel>();
        ICardOrderExStateHintProvider exStateHintProvider = new DefaultCardOrderExStateHintProvider();
        var exSkills = _plan.SkillCasts
            .Where(skill => skill.Kind == SkillKind.Ex && studentsById.ContainsKey(skill.StudentId))
            .OrderBy(skill => skill.CastTime.Value)
            .ToList();

        for (var index = 0; index < exSkills.Count; index++)
        {
            var skill = exSkills[index];
            var student = studentsById[skill.StudentId];
            for (var pendingIndex = pendingCopiedCards.Count - 1; pendingIndex >= 0; pendingIndex--)
            {
                var pending = pendingCopiedCards[pendingIndex];
                if (pending.ReadySeconds > skill.CastTime.TotalSeconds)
                {
                    continue;
                }

                if (hand.Any(card => ReferenceEquals(card, pending.Card)))
                {
                    pending.Card.CompleteCopyTransform(pending.CopiedCard);
                }
                pendingCopiedCards.RemoveAt(pendingIndex);
            }

            var copiedHandIndex = hand.FindIndex(card =>
                card?.Kind == CardOrderCardKind.Copied &&
                string.Equals(card.StudentId, skill.StudentId, StringComparison.Ordinal));
            var regularHandIndex = hand.FindIndex(card =>
                card?.Kind == CardOrderCardKind.Regular &&
                !card.IsCopyTransformPending &&
                string.Equals(card.StudentId, skill.StudentId, StringComparison.Ordinal));
            var handIndex = skill.IsCopiedCard switch
            {
                true => copiedHandIndex,
                false => regularHandIndex,
                _ => copiedHandIndex >= 0 ? copiedHandIndex : regularHandIndex
            };
            var selectedCard = handIndex >= 0 ? hand[handIndex] : null;
            var selectedCardIsUnavailable = selectedCard is not null &&
                                            (selectedCard.IsCopyTransformPending ||
                                             selectedCard.UnavailableUntilSeconds > skill.CastTime.TotalSeconds ||
                                             unavailableUntilByStudentId.GetValueOrDefault(selectedCard.StudentId) >
                                             skill.CastTime.TotalSeconds);
            var state = BuildCardOrderState(
                hand,
                deck,
                studentsById,
                selectedCard,
                skill.CastTime.TotalSeconds,
                unavailableUntilByStudentId);
            var isInHand = handIndex >= 0;
            var canRelease = isInHand && !selectedCardIsUnavailable;
            var message = skill.IsCopiedCard is null && copiedHandIndex >= 0 && regularHandIndex >= 0
                ? "原牌与复制牌同时在手，默认使用复制牌"
                : string.Empty;
            if (selectedCardIsUnavailable)
            {
                message = AppendCardOrderMessage(message, "该 EX 仍处于技能动画中，当前不可释放。");
            }
            var context = new CardOrderExStateContext(
                _plan,
                skill,
                student,
                index + 1,
                selectedCard?.Kind ?? CardOrderCardKind.Regular,
                selectedCard?.CopiedCard,
                regularHandIndex >= 0,
                deck.Any(card => string.Equals(card.StudentId, skill.StudentId, StringComparison.Ordinal)));
            var stateHint = exStateHintProvider.BeforeEx(context);
            var selectedOptionForLock = StudentSkillEffectResolver.ResolveExOption(student, skill.ExOptionId);
            var animationReadySeconds = skill.CastTime.TotalSeconds +
                                        Math.Max(0, selectedOptionForLock?.RecoverySeconds ?? 0);
            var actionHintText = stateHint.Text;
            var actionHintIsWarning = stateHint.IsWarning;
            var resolution = new CardOrderExResolution();
            if (canRelease)
            {
                var usedCard = hand[handIndex]!;
                if (stateHint.CardFlowBehavior == CardOrderCardFlowBehavior.TransformToCopiedCardAfterPreCast &&
                    usedCard.Kind == CardOrderCardKind.Regular &&
                    !string.IsNullOrWhiteSpace(stateHint.CopiedTargetStudentId))
                {
                    usedCard.BeginCopyTransform();
                    usedCard.MarkUnavailableUntil(animationReadySeconds);
                    var option = StudentSkillEffectResolver.ResolveExOption(student, skill.ExOptionId);
                    var readySeconds = skill.CastTime.TotalSeconds +
                                       Math.Max(0, option?.PreCastSeconds ?? student.ExPreCast.TotalSeconds);
                    var copiedCard = new CopiedCard(student.Id, stateHint.CopiedTargetStudentId);
                    if (readySeconds <= skill.CastTime.TotalSeconds)
                    {
                        usedCard.CompleteCopyTransform(copiedCard);
                    }
                    else
                    {
                        pendingCopiedCards.Add(new PendingCopiedCard(readySeconds, usedCard, copiedCard));
                    }
                }
                else if (usedCard.Kind == CardOrderCardKind.Copied)
                {
                    var returnRequested = !string.IsNullOrWhiteSpace(stateHint.RequestedReturnStudentId);
                    var returnSucceeded = false;
                    if (returnRequested)
                    {
                        var returnedCardIndex = deck.FindIndex(card =>
                            card.Kind == CardOrderCardKind.Regular &&
                            string.Equals(
                                card.StudentId,
                                stateHint.RequestedReturnStudentId,
                                StringComparison.Ordinal));
                        if (returnedCardIndex >= 0)
                        {
                            hand[handIndex] = deck[returnedCardIndex];
                            deck.RemoveAt(returnedCardIndex);
                            returnSucceeded = true;
                        }
                    }

                    if (!returnSucceeded)
                    {
                        DrawCardOrderDeckTop(hand, deck, handIndex);
                        if (returnRequested)
                        {
                            actionHintText = PrependCardOrderMessage(
                                actionHintText,
                                context.IsOriginalCardInHand
                                    ? "目标原牌已在手中，回手失败。"
                                    : "目标原牌不在牌堆中，回手失败。");
                            actionHintIsWarning = true;
                        }
                    }

                    if (usedCard.CopiedCard is { } copiedCard)
                    {
                        deck.Add(new CardOrderSimulationCardState(copiedCard.CreatedByStudentId));
                    }
                    resolution = new CardOrderExResolution(returnRequested, returnSucceeded);
                }
                else if (stateHint.CardFlowBehavior == CardOrderCardFlowBehavior.ReturnToSameHandSlot)
                {
                    usedCard.MarkUnavailableUntil(animationReadySeconds);
                    resolution = new CardOrderExResolution(true, true);
                }
                else if (deck.Count > 0)
                {
                    hand[handIndex] = deck[0];
                    deck.RemoveAt(0);
                    deck.Add(usedCard);
                }
                else
                {
                    message = AppendCardOrderMessage(message, "牌堆为空，手牌不变。");
                }

                unavailableUntilByStudentId[student.Id] = Math.Max(
                    unavailableUntilByStudentId.GetValueOrDefault(student.Id),
                    animationReadySeconds);
            }
            else if (!isInHand)
            {
                message = "该 EX 释放时不在当前手牌中；普通牌序下不可实现。";
                var deckIndex = deck.FindIndex(card =>
                    string.Equals(card.StudentId, skill.StudentId, StringComparison.Ordinal));
                if (deckIndex >= 0)
                {
                    var usedCard = deck[deckIndex];
                    deck.RemoveAt(deckIndex);
                    deck.Add(usedCard);
                }
            }

            var action = new CardOrderSimulationActionViewModel(
                index + 1,
                FormatCountdown(skill.CastTime.TotalSeconds),
                student,
                FormatCardActionExLabel(skill, student) +
                (selectedCard?.Kind == CardOrderCardKind.Copied ? "（复制牌）" : string.Empty),
                actionHintText,
                actionHintIsWarning,
                WorkspacePaths.Root);
            rows.Add(new CardOrderSimulationRowViewModel(action, state, message));
            if (!isInHand || canRelease)
            {
                exStateHintProvider.AfterEx(context, resolution);
            }
        }
        if (rows.Count == 0)
        {
            rows.Add(new CardOrderSimulationRowViewModel(
                null,
                BuildCardOrderState(
                    hand,
                    deck,
                    studentsById,
                    null,
                    0,
                    unavailableUntilByStudentId)));
        }

        var note = initialOrder.Count == 0
            ? "当前没有上场学生，无法模拟牌序。"
            : "普通牌序模拟：已处理普通循环、部分连发与莉音复制牌机制；送人退场等其余特殊牌序机制暂只提示，不会改变作战计划。";
        return new CardOrderSimulationViewModel(rows, handSize, note);
    }

    public bool SaveMission()
    {
        if (string.IsNullOrWhiteSpace(MissionFileName))
        {
            OperationStatus = "保存失败：保存文件名不能为空";
            return false;
        }

        try
        {
            var path = new BatLJsonFileCodec().SaveMission(_plan, SaveDirectory);
            SourcePath = path;
            OperationStatus = $"保存成功：{path}";
            return true;
        }
        catch (Exception ex)
        {
            OperationStatus = $"保存失败：{ex.Message}";
            return false;
        }
    }

    public void ResetMission()
    {
        _plan = CreateDefaultPlan();
        EnsureTimelineObjectIds();
        SourcePath = string.Empty;
        _selectedStudentId = string.Empty;
        _skillExCost = 0;
        RebuildStudentSkillChoices();
        EnsureInitialCardOrder(autoConfigureIfEmpty: true);
        RebuildTargetOptions(selectDefault: true);
        RebuildStageMechanicChoices();
        InitializeCountdownInputs();
        ResetRecoveryFormula();
        OperationStatus = "已重置作战计划";
        RefreshComputedViews();
        NotifyEditableProperties();
    }

    public static MissionPageViewModel CreateDefault() => new(CreateDefaultPlan());

    private void RefreshComputedViews()
    {
        using var operation = DiagnosticLog.Begin(
            "RefreshComputedViews",
            $"duration={_plan.Duration.TotalSeconds:0.###}; students={_plan.Students.Count}; " +
            $"skills={_plan.SkillCasts.Count}; events={_plan.Events.Count}; " +
            $"stageChanges={_plan.StageMechanicChanges.Count}");
        DiagnosticLog.Write("RefreshComputedViews: StageMechanicRuntime.Synchronize");
        StageMechanicRuntime.Synchronize(_plan);
        RebuildStudentMechanicTriggerChoices();
        DiagnosticLog.Write("RefreshComputedViews: CostTimelineCalculator.Calculate");
        var result = new CostTimelineCalculator().Calculate(_plan);
        DiagnosticLog.Write($"RefreshComputedViews: cost calculated | points={result.Points.Count}");
        var exCount = _plan.SkillCasts.Count(skill => skill.Kind == SkillKind.Ex);
        var normalCount = _plan.SkillCasts.Count(skill => skill.Kind == SkillKind.Normal);

        Status = $"Core ready | {_plan.Students.Count} students | max cost {_plan.MaxCost:0.0}";
        Summary = $"{_plan.Title}\nEnemy: {_plan.MainEnemy?.DisplayName ?? "none"}\nEX: {exCount} | NS: {normalCount} | Events: {_plan.Events.Count}";
        CostPreview = $"剩余 {TimeDisplayFormatter.Format(_plan.Duration.TotalSeconds)} {result.AtOrBefore(0).Cost:0.##}  " +
                      $"剩余 {TimeDisplayFormatter.Format(Math.Max(0, _plan.Duration.TotalSeconds - 60))} {result.AtOrBefore(60).Cost:0.##}  " +
                      $"剩余 {TimeDisplayFormatter.Format(0)} {result.AtOrBefore(_plan.Duration.TotalSeconds).Cost:0.##}";
        DiagnosticLog.Write("RefreshComputedViews: TimelineViewModelFactory.FromMission");
        var timeline = TimelineViewModelFactory.FromMission(_plan, !HideOtherUnits);
        DiagnosticLog.Write("RefreshComputedViews: timeline model built; assigning Timeline property");
        Timeline = timeline;
        DiagnosticLog.Write("RefreshComputedViews: Timeline property assigned");
        OnPropertyChanged(nameof(Students));
        OnPropertyChanged(nameof(OtherUnits));
        OnPropertyChanged(nameof(SelectedStudent));
        OnPropertyChanged(nameof(SelectedStudentSummary));
    }

    private void ResetDefaultCostTimeline()
    {
        _plan.CostCheckpoints.Clear();
        if (_plan.InitialCostDelay.Value > 0)
        {
            _plan.CostCheckpoints.Add(new CostCheckpoint(
                TimeTick.Zero,
                0,
                Guid.NewGuid().ToString("N"),
                "初始回费延迟"));
            _plan.CostCheckpoints.Add(new CostCheckpoint(
                _plan.InitialCostDelay,
                0.42,
                Guid.NewGuid().ToString("N"),
                $"{_plan.Students.Count}个学生基础回费"));
        }
        else
        {
            _plan.CostCheckpoints.Add(new CostCheckpoint(
                TimeTick.Zero,
                0.42,
                Guid.NewGuid().ToString("N"),
                $"{_plan.Students.Count}个学生基础回费"));
        }
    }

    private void NotifyEditableProperties()
    {
        OnPropertyChanged(nameof(MissionFileName));
        OnPropertyChanged(nameof(MissionDurationSeconds));
        OnPropertyChanged(nameof(InitialCostDelaySeconds));
        OnPropertyChanged(nameof(EnemyName));
        OnPropertyChanged(nameof(IsUnrestrictedBattle));
        OnPropertyChanged(nameof(MissionMaxCost));
        OnPropertyChanged(nameof(MissionNote));
        OnPropertyChanged(nameof(SkillTimeSeconds));
        OnPropertyChanged(nameof(EventStartSeconds));
        OnPropertyChanged(nameof(EventEndSeconds));
        OnPropertyChanged(nameof(StageMechanicChoices));
        OnPropertyChanged(nameof(HasStageMechanicChoices));
        OnPropertyChanged(nameof(SelectedStageMechanicChoice));
        OnPropertyChanged(nameof(IsStageMechanicPointSelected));
        OnPropertyChanged(nameof(IsStageMechanicIntervalSelected));
        OnPropertyChanged(nameof(StageMechanicPointTimeSeconds));
        OnPropertyChanged(nameof(StageMechanicPointTimeDisplay));
        OnPropertyChanged(nameof(StageMechanicIntervalStartSeconds));
        OnPropertyChanged(nameof(StageMechanicIntervalStartDisplay));
        OnPropertyChanged(nameof(StageMechanicIntervalEndSeconds));
        OnPropertyChanged(nameof(StageMechanicIntervalEndDisplay));
        OnPropertyChanged(nameof(StudentMechanicTriggerChoices));
        OnPropertyChanged(nameof(HasStudentMechanicTriggerChoices));
        OnPropertyChanged(nameof(SelectedStudentMechanicTriggerChoice));
        OnPropertyChanged(nameof(StudentMechanicTriggerTimeSeconds));
        OnPropertyChanged(nameof(StudentMechanicTriggerTimeDisplay));
        OnPropertyChanged(nameof(RecoveryNodeTimeSeconds));
        OnPropertyChanged(nameof(RecoveryPerSecond));
        OnPropertyChanged(nameof(RecoveryUnitCount));
        OnPropertyChanged(nameof(RecoveryFlatAmount));
        OnPropertyChanged(nameof(RecoveryPercent));
        OnPropertyChanged(nameof(RecoveryResult));
        OnPropertyChanged(nameof(DirectChangeTimeSeconds));
        OnPropertyChanged(nameof(DirectChangeAmount));
        OnPropertyChanged(nameof(SkillExCost));
        OnPropertyChanged(nameof(SelectedStudentId));
        OnPropertyChanged(nameof(SelectedStudent));
    }

    private UnitRef ResolveTarget(StudentSnapshot student, SkillKind kind) =>
        SelectedTargetOption?.Target ?? ResolveDefaultTarget(student, kind);

    private void LoadTextAxisImportResult(TextAxisImportResult result)
    {
        _textAxisImportPreviewItems.Clear();
        var items = result.Actions
            .Select(action => new TextAxisImportPreviewItemViewModel(action, _plan))
            .Concat(result.Events.Select(parsedEvent => new TextAxisImportPreviewItemViewModel(parsedEvent, _plan)))
            .OrderBy(item => item.LineNumber)
            .ThenBy(item => item.OperationIndex)
            .ThenBy(item => item.Sequence)
            .ToArray();
        foreach (var item in items)
        {
            _textAxisImportPreviewItems.Add(item);
        }

        TextAxisImportSummary =
            $"技能候选：{result.Actions.Count}（可直接导入 {result.ImportableSkillCount}）\n" +
            $"事件候选：{result.Events.Count}\n" +
            string.Join("\n", result.Diagnostics.Take(8));
        TextAxisImportStatus = $"解析完成：{result.Actions.Count} 技能，{result.Events.Count} 事件";
        OnPropertyChanged(nameof(TextAxisImportPreviewItems));
    }

    private bool TryCreateSkillCastFromTextAxisAction(
        TextAxisParsedAction action,
        int repeatIndex,
        MissionPlan simulationPlan,
        UnitRef? targetOverride,
        ref double lastElapsed,
        out SkillCast cast)
    {
        cast = default!;
        if (_plan.Students.FirstOrDefault(student => student.Id == action.StudentId) is not { } student)
        {
            return false;
        }

        var exOption = action.SkillKind == SkillKind.Ex
            ? FindStudentExOption(student, action.ExOptionId)
            : null;
        var cost = action.SkillKind == SkillKind.Ex
            ? Math.Clamp(exOption?.Cost ?? student.ExCost, 0, 10)
            : 0;
        var target = targetOverride ?? ResolveTextAxisTarget(student, action, exOption);
        if (!TryResolveTextAxisActionTime(action, repeatIndex, simulationPlan, student, target, cost, ref lastElapsed, out var elapsed))
        {
            return false;
        }

        cast = new SkillCast(
            student.Id,
            action.SkillKind,
            TimeTick.FromSeconds(elapsed),
            target,
            CostOverride: action.SkillKind == SkillKind.Ex ? cost : null,
            EffectKind: action.SkillKind == SkillKind.Ex ? exOption?.EffectKind ?? student.ExType : student.NormalType,
            Note: string.IsNullOrWhiteSpace(action.Note) ? action.SourceLine : action.Note,
            Id: Guid.NewGuid().ToString("N"),
            ExOptionId: exOption?.OptionId ?? string.Empty,
            EffectTargets: BuildDefaultExEffectTargets(student, exOption, target),
            IsCopiedCard: action.IsCopiedCard);
        lastElapsed = Math.Max(lastElapsed, elapsed);
        return true;
    }

    private IReadOnlyList<UnitRef>? BuildDefaultExEffectTargets(
        StudentSnapshot student,
        StudentExOption? option,
        UnitRef primaryTarget)
    {
        if (option is not { Effects.Count: > 1 })
        {
            return null;
        }

        var targets = option.Effects
            .Select(effect => ResolveDefaultTarget(
                student,
                effect.DefaultTarget ?? option.DefaultTarget))
            .ToArray();
        targets[0] = primaryTarget;
        return targets;
    }

    private bool TryCreateEventFromTextAxisEvent(
        TextAxisParsedEvent parsedEvent,
        MissionPlan simulationPlan,
        ref double lastElapsed,
        out MissionEvent missionEvent)
    {
        missionEvent = default!;
        double elapsed;
        if (parsedEvent.Trigger.Kind == TextAxisTriggerKind.CountdownTime && parsedEvent.Trigger.Value is { } countdown)
        {
            elapsed = CountdownToElapsed(countdown);
        }
        else if (parsedEvent.Trigger.Kind == TextAxisTriggerKind.AfterPrevious)
        {
            elapsed = NormalizeElapsedTime(lastElapsed + Math.Clamp(parsedEvent.Trigger.Value ?? 1.0, 0, 60));
        }
        else if (parsedEvent.Trigger.Kind == TextAxisTriggerKind.Cost && parsedEvent.Trigger.Value is { } cost)
        {
            elapsed = FindFirstCostAtLeast(simulationPlan, Math.Clamp(cost, -5, simulationPlan.MaxCost), lastElapsed)
                ?? NormalizeElapsedTime(lastElapsed);
        }
        else
        {
            elapsed = NormalizeElapsedTime(lastElapsed);
        }

        lastElapsed = Math.Max(lastElapsed, elapsed);
        var end = Math.Min(_plan.Duration.TotalSeconds, elapsed + 1);
        missionEvent = new MissionEvent(
            TimeTick.FromSeconds(elapsed),
            TimeTick.FromSeconds(end),
            string.IsNullOrWhiteSpace(parsedEvent.Text) ? parsedEvent.SourceLine : parsedEvent.Text,
            Guid.NewGuid().ToString("N"));
        return true;
    }

    private bool TryResolveTextAxisActionTime(
        TextAxisParsedAction action,
        int repeatIndex,
        MissionPlan simulationPlan,
        StudentSnapshot student,
        UnitRef target,
        int skillCost,
        ref double lastElapsed,
        out double elapsed)
    {
        elapsed = 0;
        if (action.Trigger.Kind == TextAxisTriggerKind.CountdownTime && action.Trigger.Value is { } countdown)
        {
            elapsed = CountdownToElapsed(countdown);
            lastElapsed = Math.Max(lastElapsed, elapsed);
            return true;
        }

        if (action.Trigger.Kind == TextAxisTriggerKind.AfterPrevious)
        {
            var delay = Math.Clamp(action.Trigger.Value ?? 1.0, 0, 60);
            elapsed = NormalizeElapsedTime(lastElapsed + delay);
            lastElapsed = Math.Max(lastElapsed, elapsed);
            return true;
        }

        if (action.Trigger.Kind == TextAxisTriggerKind.Cost &&
            action.Trigger.Value is { } costTrigger &&
            repeatIndex == 0)
        {
            var threshold = Math.Clamp(costTrigger, -5, simulationPlan.MaxCost);
            if (FindFirstCostAtLeast(simulationPlan, threshold, lastElapsed) is { } found)
            {
                elapsed = found;
                lastElapsed = Math.Max(lastElapsed, elapsed);
                return true;
            }

            return false;
        }

        if (FindFirstAffordableSkillTime(simulationPlan, student, target, skillCost, lastElapsed) is { } affordable)
        {
            elapsed = affordable;
            lastElapsed = Math.Max(lastElapsed, elapsed);
            return true;
        }

        return false;
    }

    private static StudentExOption? FindStudentExOption(StudentSnapshot student, string optionId)
    {
        if (string.IsNullOrWhiteSpace(optionId))
        {
            return null;
        }

        return StudentSkillEffectResolver.GetExOptions(student)
            .FirstOrDefault(option => option.OptionId == optionId);
    }

    private UnitRef ResolveTextAxisTarget(StudentSnapshot student, TextAxisParsedAction action, StudentExOption? exOption)
    {
        return action.Target.Kind switch
        {
            TextAxisTargetKind.Student when !string.IsNullOrWhiteSpace(action.Target.StudentId) => UnitRef.Student(action.Target.StudentId),
            TextAxisTargetKind.Self => UnitRef.Student(student.Id),
            TextAxisTargetKind.MainEnemy => UnitRef.MainEnemy(_plan.MainEnemy?.Id ?? "main-enemy"),
            TextAxisTargetKind.AllAllies => UnitRef.AllAllies(),
            TextAxisTargetKind.AllAlliesExceptSelf => UnitRef.AllAlliesExceptSelf(),
            _ => ResolveDefaultTargetForImport(student, action.SkillKind, exOption)
        };
    }

    private UnitRef ResolveDefaultTargetForImport(StudentSnapshot student, SkillKind kind, StudentExOption? exOption)
    {
        var defaultTarget = kind == SkillKind.Ex
            ? exOption?.DefaultTarget ?? student.ExDefaultTarget
            : student.NormalDefaultTarget;
        return defaultTarget switch
        {
            SkillDefaultTargetKind.AllAllies => UnitRef.AllAllies(),
            SkillDefaultTargetKind.AllAlliesExceptSelf => UnitRef.AllAlliesExceptSelf(),
            SkillDefaultTargetKind.AllFrontAllies => UnitRef.AllFrontAllies(),
            SkillDefaultTargetKind.AllBackAllies => UnitRef.AllBackAllies(),
            SkillDefaultTargetKind.MainC => UnitRef.Student(ResolveMainCStudentId(student)),
            SkillDefaultTargetKind.MainEnemy => UnitRef.MainEnemy(_plan.MainEnemy?.Id ?? "main-enemy"),
            _ => UnitRef.Student(student.Id)
        };
    }

    private static double? FindFirstCostAtLeast(MissionPlan simulationPlan, double threshold, double minElapsed)
    {
        var result = CalculateTextAxisImportCostTimeline(simulationPlan);
        var startTick = TimeTick.FromSeconds(minElapsed).Value;
        return result.Points
            .FirstOrDefault(point => point.Time.Value >= startTick && point.Cost + 0.000001 >= threshold)
            ?.Time.TotalSeconds;
    }

    private static double? FindFirstAffordableSkillTime(
        MissionPlan simulationPlan,
        StudentSnapshot student,
        UnitRef target,
        int skillCost,
        double minElapsed)
    {
        if (skillCost <= 0)
        {
            return NormalizeImportSearchStart(simulationPlan, minElapsed);
        }

        var result = CalculateTextAxisImportCostTimeline(simulationPlan);
        var startTick = TimeTick.FromSeconds(minElapsed).Value;
        foreach (var point in result.Points.Where(point => point.Time.Value >= startTick))
        {
            var overload = GetCostOverloadLimit(simulationPlan, student, target, point.Time.Value);
            if (point.Cost + overload + 0.000001 >= skillCost)
            {
                return point.Time.TotalSeconds;
            }
        }

        return null;
    }

    private static CostTimelineResult CalculateTextAxisImportCostTimeline(MissionPlan simulationPlan)
    {
        if (!ShouldUseAutomaticCostTimelineForImport(simulationPlan))
        {
            return new CostTimelineCalculator().Calculate(simulationPlan);
        }

        var generated = new AutomaticCostTimelineBuilder().Build(simulationPlan);
        var evaluationPlan = new MissionPlan
        {
            Title = simulationPlan.Title,
            Duration = simulationPlan.Duration,
            InitialCostDelay = simulationPlan.InitialCostDelay,
            MaxCost = simulationPlan.MaxCost,
            Note = simulationPlan.Note,
            StageMechanicsJson = simulationPlan.StageMechanicsJson,
            MainEnemy = simulationPlan.MainEnemy
        };
        evaluationPlan.Students.AddRange(simulationPlan.Students);
        evaluationPlan.OtherUnits.AddRange(simulationPlan.OtherUnits);
        evaluationPlan.SkillCasts.AddRange(simulationPlan.SkillCasts);
        evaluationPlan.Events.AddRange(simulationPlan.Events);
        evaluationPlan.CostCheckpoints.AddRange(generated.CostCheckpoints);
        evaluationPlan.DirectCostChanges.AddRange(simulationPlan.DirectCostChanges.Where(change => !IsAutomaticCostChange(change)));
        evaluationPlan.DirectCostChanges.AddRange(generated.DirectCostChanges);
        evaluationPlan.StageMechanicChanges.AddRange(simulationPlan.StageMechanicChanges);
        evaluationPlan.StudentMechanicTriggers.AddRange(simulationPlan.StudentMechanicTriggers);
        foreach (var id in simulationPlan.SuppressedAutomaticStageMechanicIds)
        {
            evaluationPlan.SuppressedAutomaticStageMechanicIds.Add(id);
        }
        foreach (var compactStudentId in simulationPlan.CompactStudentIds)
        {
            evaluationPlan.CompactStudentIds.Add(compactStudentId);
        }

        return new CostTimelineCalculator().Calculate(evaluationPlan);
    }

    private static bool ShouldUseAutomaticCostTimelineForImport(MissionPlan simulationPlan)
    {
        if (simulationPlan.CostCheckpoints.Count == 0)
        {
            return true;
        }

        return simulationPlan.Students.Any(student =>
        {
            var recognition = StudentCostMechanicInterpreter.Recognize(student.MechanicsJson);
            return string.IsNullOrWhiteSpace(recognition.Error) && recognition.Effects.Count > 0;
        });
    }

    private static bool IsAutomaticCostChange(DirectCostChange change) =>
        change.Note.StartsWith("自动计算", StringComparison.Ordinal);

    private static double NormalizeImportSearchStart(MissionPlan simulationPlan, double minElapsed)
    {
        var clamped = Math.Clamp(minElapsed, 0, simulationPlan.Duration.TotalSeconds);
        return TimeTick.FromSeconds(clamped).TotalSeconds;
    }

    private static double GetCostOverloadLimit(MissionPlan simulationPlan, StudentSnapshot student, UnitRef target, int tick)
    {
        if (student.Position != StudentPositionKind.Striker)
        {
            return 0;
        }

        var maxLimit = 0d;
        foreach (var source in simulationPlan.Students)
        {
            if (!HasExCostMechanic(source, StudentSpecialMechanics.NagisaSwimsuit))
            {
                continue;
            }

            foreach (var cast in simulationPlan.SkillCasts.Where(cast =>
                         cast.StudentId == source.Id &&
                         cast.Kind == SkillKind.Ex))
            {
                if (GetSimulationExEffectIntervals(simulationPlan, source, cast).Any(interval =>
                        interval.EffectKind == SkillEffectKind.Buff &&
                        DoesTargetStudent(interval.Target, cast.StudentId, student) &&
                        interval.Start <= tick && tick < interval.End))
                {
                    maxLimit = Math.Max(maxLimit, 5);
                }
            }
        }

        return maxLimit;
    }

    private static bool HasExCostMechanic(StudentSnapshot student, string character)
    {
        var routed = StudentMechanicRuleRouter.Route(student.MechanicsJson);
        return string.IsNullOrWhiteSpace(routed.Error) &&
               routed.ExCostCharacters.Any(item =>
                   string.Equals(item, character, StringComparison.OrdinalIgnoreCase) ||
                   SameMechanicCharacter(item, character) ||
                   character == StudentSpecialMechanics.NagisaSwimsuit && SameMechanicCharacter(item, "水渚"));
    }

    private static bool SameMechanicCharacter(string left, string right) =>
        TextAxisTextNormalizer.SimplifyName(left) == TextAxisTextNormalizer.SimplifyName(right);

    private static bool DoesTargetStudent(UnitRef target, string sourceStudentId, StudentSnapshot student) =>
        target.Kind switch
        {
            UnitKind.Student => target.Id == student.Id,
            UnitKind.AllAllies => true,
            UnitKind.AllAlliesExceptSelf => sourceStudentId != student.Id,
            UnitKind.AllFrontAllies => student.Position == StudentPositionKind.Striker,
            UnitKind.AllBackAllies => student.Position == StudentPositionKind.Special,
            UnitKind.AllFrontAlliesExceptSelf => sourceStudentId != student.Id && student.Position == StudentPositionKind.Striker,
            _ => false
        };

    private static IEnumerable<(int Start, int End, SkillEffectKind EffectKind, UnitRef Target)> GetSimulationExEffectIntervals(
        MissionPlan plan,
        StudentSnapshot student,
        SkillCast cast)
    {
        foreach (var (effect, index) in StudentSkillEffectResolver.Resolve(student, cast)
                     .Select((effect, index) => (effect, index)))
        {
            var start = cast.CastTime.Value + effect.PreCast.Value;
            var end = Math.Min(plan.Duration.Value, start + effect.Duration.Value);
            var target = cast.EffectTargets is { Count: > 0 } targets && index < targets.Count
                ? targets[index]
                : cast.Target;
            yield return (start, end, effect.EffectKind, target);
        }
    }

    private MissionPlan CreateSimulationPlan()
    {
        var plan = new MissionPlan
        {
            Title = _plan.Title,
            Duration = _plan.Duration,
            InitialCostDelay = _plan.InitialCostDelay,
            MaxCost = _plan.MaxCost,
            Note = _plan.Note,
            StageMechanicsJson = _plan.StageMechanicsJson,
            MainEnemy = _plan.MainEnemy
        };
        plan.Students.AddRange(_plan.Students);
        plan.OtherUnits.AddRange(_plan.OtherUnits);
        plan.SkillCasts.AddRange(_plan.SkillCasts);
        plan.Events.AddRange(_plan.Events);
        plan.CostCheckpoints.AddRange(_plan.CostCheckpoints);
        plan.DirectCostChanges.AddRange(_plan.DirectCostChanges);
        plan.StageMechanicChanges.AddRange(_plan.StageMechanicChanges);
        plan.StudentMechanicTriggers.AddRange(_plan.StudentMechanicTriggers);
        foreach (var id in _plan.SuppressedAutomaticStageMechanicIds)
        {
            plan.SuppressedAutomaticStageMechanicIds.Add(id);
        }
        foreach (var compactStudentId in _plan.CompactStudentIds)
        {
            plan.CompactStudentIds.Add(compactStudentId);
        }

        return plan;
    }

    private TargetOptionViewModel? FindDefaultTargetOption(SkillKind kind)
    {
        if (SelectedStudent is not { } student)
        {
            return _targetOptions.FirstOrDefault();
        }

        var target = ResolveDefaultTarget(student, kind);
        return _targetOptions.FirstOrDefault(option => option.Target == target);
    }

    private void SelectDefaultTargetForSelectedStudent(SkillKind kind)
    {
        if (_targetOptions.Count == 0)
        {
            return;
        }

        SetSelectedTargetOptionAsDefault(FindDefaultTargetOption(kind) ?? _targetOptions.FirstOrDefault());
    }

    private void EnsureAutomaticDefaultTargetForKind(SkillKind kind)
    {
        if (_selectedTargetIsAutomaticDefault)
        {
            SelectDefaultTargetForSelectedStudent(kind);
        }
    }

    private void SetSelectedTargetOptionAsDefault(TargetOptionViewModel? option)
    {
        _isSettingDefaultTargetOption = true;
        try
        {
            SelectedTargetOption = option;
            _selectedTargetIsAutomaticDefault = true;
        }
        finally
        {
            _isSettingDefaultTargetOption = false;
        }
    }

    private UnitRef ResolveDefaultTarget(StudentSnapshot student, SkillKind kind)
    {
        var defaultTarget = kind == SkillKind.Ex
            ? SelectedExEffect?.DefaultTarget ?? SelectedExOption?.DefaultTarget ?? student.ExDefaultTarget
            : student.NormalDefaultTarget;
        return ResolveDefaultTarget(student, defaultTarget);
    }

    private UnitRef ResolveDefaultTarget(StudentSnapshot student, SkillDefaultTargetKind defaultTarget)
    {
        return defaultTarget switch
        {
            SkillDefaultTargetKind.AllAllies => UnitRef.AllAllies(),
            SkillDefaultTargetKind.AllAlliesExceptSelf => UnitRef.AllAlliesExceptSelf(),
            SkillDefaultTargetKind.AllFrontAllies => UnitRef.AllFrontAllies(),
            SkillDefaultTargetKind.AllBackAllies => UnitRef.AllBackAllies(),
            SkillDefaultTargetKind.MainC => UnitRef.Student(ResolveMainCStudentId(student)),
            SkillDefaultTargetKind.MainEnemy => UnitRef.MainEnemy(_plan.MainEnemy?.Id ?? "main-enemy"),
            _ => UnitRef.Student(student.Id)
        };
    }

    private string ResolveMainCStudentId(StudentSnapshot fallback) =>
        _plan.Students.FirstOrDefault(student => student.Role == StudentRoleKind.MainC)?.Id ?? fallback.Id;

    private double SnapTime(double seconds)
    {
        var snap = SnapSeconds <= 0 ? 1.0 : SnapSeconds;
        var snapped = Math.Round(seconds / snap, MidpointRounding.AwayFromZero) * snap;
        return Clamp(snapped, 0, _plan.Duration.TotalSeconds);
    }

    public double ElapsedToCountdown(double elapsedSeconds) =>
        NormalizeFrameTime(_plan.Duration.TotalSeconds - NormalizeElapsedTime(elapsedSeconds));

    public double CountdownToElapsed(double countdownSeconds) =>
        NormalizeElapsedTime(_plan.Duration.TotalSeconds - NormalizeFrameTime(countdownSeconds));

    private double NormalizeFrameTime(double seconds) =>
        Math.Round(
            ClampFinite(seconds, 0, _plan.Duration.TotalSeconds) * TimeTick.TicksPerSecond,
            MidpointRounding.AwayFromZero) / TimeTick.TicksPerSecond;

    private double NormalizeElapsedTime(double seconds) => NormalizeFrameTime(seconds);

    private string FormatCountdown(double elapsedSeconds) => TimeDisplayFormatter.Format(ElapsedToCountdown(elapsedSeconds));

    private void InitializeCountdownInputs()
    {
        var duration = _plan.Duration.TotalSeconds;
        _skillTimeSeconds = duration;
        _eventStartSeconds = duration;
        _eventEndSeconds = Math.Max(0, duration - 1);
        _stageMechanicPointTimeSeconds = duration;
        _stageMechanicIntervalStartSeconds = duration;
        _stageMechanicIntervalEndSeconds = Math.Max(0, duration - 1);
        _studentMechanicTriggerTimeSeconds = duration;
        _recoveryNodeTimeSeconds = duration;
        _directChangeTimeSeconds = duration;
    }

    private void RebuildStudentSkillChoices()
    {
        _studentSkillChoices.Clear();
        foreach (var student in _plan.Students)
        {
            _studentSkillChoices.Add(new MissionStudentChoiceViewModel(student, WorkspacePaths.Root));
        }
        UpdateSelectedStudentChoice();
        RebuildExOptionChoices();
        RebuildStageMechanicTargetOptions();
        RebuildStudentMechanicTriggerChoices();
        OnPropertyChanged(nameof(StudentSkillChoices));
        OnPropertyChanged(nameof(HasCopyCardMechanicStudent));
    }

    private static bool HasCopyCardMechanic(StudentSnapshot student) =>
        StudentMechanicRuleRouter.Route(student.MechanicsJson)
            .ExCardOrderCharacters
            .Any(character => string.Equals(character, "rio", StringComparison.OrdinalIgnoreCase));

    private void EnsureInitialCardOrder(bool autoConfigureIfEmpty)
    {
        if (_plan.Students.Count == 0)
        {
            if (_plan.InitialCardOrderStudentIds.Count > 0)
            {
                _plan.InitialCardOrderStudentIds.Clear();
            }
            RebuildInitialCardOrderStudents();
            return;
        }

        if (autoConfigureIfEmpty && _plan.InitialCardOrderStudentIds.Count == 0)
        {
            _plan.InitialCardOrderStudentIds.AddRange(BuildInitialCardOrderFromSkillOrder());
            RebuildInitialCardOrderStudents();
            return;
        }

        var validIds = _plan.Students.Select(student => student.Id).ToHashSet(StringComparer.Ordinal);
        var sanitized = new List<string>();
        foreach (var id in _plan.InitialCardOrderStudentIds)
        {
            if (validIds.Contains(id) && !sanitized.Contains(id, StringComparer.Ordinal))
            {
                sanitized.Add(id);
            }
        }

        foreach (var student in _plan.Students)
        {
            if (!sanitized.Contains(student.Id, StringComparer.Ordinal))
            {
                sanitized.Add(student.Id);
            }
        }

        if (!sanitized.SequenceEqual(_plan.InitialCardOrderStudentIds, StringComparer.Ordinal))
        {
            _plan.InitialCardOrderStudentIds.Clear();
            _plan.InitialCardOrderStudentIds.AddRange(sanitized);
        }
        RebuildInitialCardOrderStudents();
    }

    private List<string> BuildInitialCardOrderFromSkillOrder()
    {
        var validIds = _plan.Students.Select(student => student.Id).ToHashSet(StringComparer.Ordinal);
        var result = new List<string>();

        foreach (var studentId in _plan.SkillCasts
                     .Where(skill => skill.Kind == SkillKind.Ex && validIds.Contains(skill.StudentId))
                     .OrderBy(skill => skill.CastTime.Value)
                     .Select(skill => skill.StudentId))
        {
            if (!result.Contains(studentId, StringComparer.Ordinal))
            {
                result.Add(studentId);
            }
        }

        foreach (var student in _plan.Students)
        {
            if (!result.Contains(student.Id, StringComparer.Ordinal))
            {
                result.Add(student.Id);
            }
        }

        return result;
    }

    private void RebuildInitialCardOrderStudents()
    {
        _initialCardOrderStudents.Clear();
        var studentsById = _plan.Students.ToDictionary(student => student.Id, StringComparer.Ordinal);
        foreach (var studentId in _plan.InitialCardOrderStudentIds)
        {
            if (studentsById.TryGetValue(studentId, out var student))
            {
                _initialCardOrderStudents.Add(new InitialCardOrderStudentViewModel(student, WorkspacePaths.Root));
            }
        }
        OnPropertyChanged(nameof(InitialCardOrderStudents));
    }

    private void RebuildStageMechanicChoices()
    {
        var previousId = SelectedStageMechanicChoice?.MechanismId;
        _stageMechanicChoices.Clear();
        _stageMechanicChoices.Add(StageMechanicChoiceViewModel.BuiltInPoint(
            StageMechanicsCodec.SendOff,
            "送人",
            StageMechanicTargetScope.Students));
        if (StageMechanicsCodec.TryParse(_plan.StageMechanicsJson, out var profile, out _))
        {
            foreach (var rule in profile.Rules.Where(rule => !string.IsNullOrWhiteSpace(rule.MechanismId)))
            {
                _stageMechanicChoices.Add(new StageMechanicChoiceViewModel(rule));
            }
        }

        SelectedStageMechanicChoice =
            _stageMechanicChoices.FirstOrDefault(choice => choice.MechanismId == previousId) ??
            _stageMechanicChoices.FirstOrDefault();
        OnPropertyChanged(nameof(StageMechanicChoices));
        OnPropertyChanged(nameof(HasStageMechanicChoices));
        RebuildStageMechanicTargetOptions();
    }

    private void RebuildStageMechanicTargetOptions()
    {
        var previous = SelectedStageMechanicTargetOption?.Target;
        _stageMechanicTargetOptions.Clear();
        if (SelectedStageMechanicChoice?.TargetScope == StageMechanicTargetScope.Students)
        {
            foreach (var student in _plan.Students)
            {
                _stageMechanicTargetOptions.Add(new TargetOptionViewModel(student.DisplayName, UnitRef.Student(student.Id)));
            }
        }

        SelectedStageMechanicTargetOption =
            _stageMechanicTargetOptions.FirstOrDefault(option => previous is not null && option.Target == previous) ??
            _stageMechanicTargetOptions.FirstOrDefault();
        OnPropertyChanged(nameof(StageMechanicTargetOptions));
        OnPropertyChanged(nameof(IsStageMechanicTargetSelectionEnabled));
    }

    private void RebuildStudentMechanicTriggerChoices()
    {
        var previousKey = SelectedStudentMechanicTriggerChoice?.Key;
        _studentMechanicTriggerChoices.Clear();
        foreach (var definition in ExCostChangeRuntime.GetManualTriggerDefinitions(_plan))
        {
            _studentMechanicTriggerChoices.Add(new StudentMechanicTriggerChoiceViewModel(definition));
        }

        SelectedStudentMechanicTriggerChoice =
            _studentMechanicTriggerChoices.FirstOrDefault(choice => choice.Key == previousKey) ??
            _studentMechanicTriggerChoices.FirstOrDefault();
        OnPropertyChanged(nameof(StudentMechanicTriggerChoices));
        OnPropertyChanged(nameof(HasStudentMechanicTriggerChoices));
        OnPropertyChanged(nameof(SelectedStudentMechanicTriggerChoice));
    }

    private void RebuildExOptionChoices()
    {
        var previousId = SelectedExOption?.Id;
        _exOptionChoices.Clear();
        if (SelectedStudent is { } student &&
            StudentSkillEffectResolver.GetExOptions(student) is { Count: > 1 } options)
        {
            foreach (var option in options)
            {
                _exOptionChoices.Add(new ExOptionChoiceViewModel(
                    option.OptionId,
                    string.IsNullOrWhiteSpace(option.Label) ? option.OptionId : option.Label,
                    Math.Clamp(option.Cost, 0, 10),
                    option.EffectKind,
                    option.DefaultTarget,
                    Math.Max(0, option.PreCastSeconds),
                    Math.Max(0, option.DurationSeconds)));
            }
        }

        SelectedExOption = _exOptionChoices.FirstOrDefault(option => option.Id == previousId)
            ?? _exOptionChoices.FirstOrDefault();
        RebuildExEffectChoices();
        OnPropertyChanged(nameof(ExOptionChoices));
        OnPropertyChanged(nameof(HasMultipleEx));
        OnPropertyChanged(nameof(SelectedTimelineHasExOption));
    }

    private void RebuildExEffectChoices()
    {
        var previousIndex = SelectedExEffect?.Index ?? 0;
        _exEffectChoices.Clear();
        _exEffectTargets.Clear();
        if (SelectedStudent is not { } student)
        {
            SelectedExEffect = null;
            OnPropertyChanged(nameof(ExEffectChoices));
            OnPropertyChanged(nameof(HasMultipleExEffects));
            return;
        }

        var option = StudentSkillEffectResolver.ResolveExOption(student, SelectedExOption?.Id);
        var effects = option is { Effects.Count: > 0 }
            ? option.Effects
            : [];
        if (effects.Count > 1)
        {
            for (var index = 0; index < effects.Count; index++)
            {
                var effect = effects[index];
                var defaultTarget = effect.DefaultTarget ?? option?.DefaultTarget ?? student.ExDefaultTarget;
                _exEffectChoices.Add(new ExEffectChoiceViewModel(index, effect.EffectKind, defaultTarget));
                _exEffectTargets.Add(ResolveDefaultTarget(student, defaultTarget));
            }
        }

        SelectedExEffect = _exEffectChoices.FirstOrDefault(effect => effect.Index == previousIndex)
            ?? _exEffectChoices.FirstOrDefault();
        OnPropertyChanged(nameof(ExEffectChoices));
        OnPropertyChanged(nameof(HasMultipleExEffects));
    }

    private void SelectTargetForSelectedExEffect()
    {
        if (SelectedExEffect is not { } effect || effect.Index >= _exEffectTargets.Count)
        {
            return;
        }
        var option = _targetOptions.FirstOrDefault(item => item.Target == _exEffectTargets[effect.Index]);
        SelectedTargetOption = option ?? _targetOptions.FirstOrDefault();
    }

    private void UpdateSelectedStudentChoice()
    {
        foreach (var choice in _studentSkillChoices)
        {
            choice.IsSelected = choice.Id == SelectedStudentId;
        }
    }

    private void RebuildTargetOptions(bool selectDefault = false)
    {
        var previousTarget = selectDefault ? null : SelectedTargetOption?.Target;
        var previousWasAutomaticDefault = _selectedTargetIsAutomaticDefault;
        _targetOptions.Clear();
        if (SelectedStudent is { } selectedStudent)
        {
            _targetOptions.Add(new TargetOptionViewModel("自身", UnitRef.Student(selectedStudent.Id)));
            _targetOptions.Add(new TargetOptionViewModel("全体我方", UnitRef.AllAllies()));
            _targetOptions.Add(new TargetOptionViewModel("除自身外全体我方", UnitRef.AllAlliesExceptSelf()));
            _targetOptions.Add(new TargetOptionViewModel("全体我方前排", UnitRef.AllFrontAllies()));
            _targetOptions.Add(new TargetOptionViewModel("全体我方后排", UnitRef.AllBackAllies()));
        }

        var mainEnemy = _plan.MainEnemy ?? EnemySnapshot.Main(string.Empty);
        _targetOptions.Add(new TargetOptionViewModel(
            string.IsNullOrWhiteSpace(mainEnemy.DisplayName) ? "主敌人" : $"主敌人 / {mainEnemy.DisplayName}",
            UnitRef.MainEnemy(mainEnemy.Id)));

        foreach (var student in _plan.Students.Where(student => student.Id != SelectedStudentId))
        {
            _targetOptions.Add(new TargetOptionViewModel($"学生 / {student.DisplayName}", UnitRef.Student(student.Id)));
        }
        foreach (var unit in _plan.OtherUnits)
        {
            _targetOptions.Add(new TargetOptionViewModel($"其他单位 / {unit.DisplayName}", UnitRef.OtherUnit(unit.Id)));
        }

        OnPropertyChanged(nameof(TargetOptions));
        if (previousTarget is not null)
        {
            var option = _targetOptions.FirstOrDefault(option => option.Target == previousTarget) ?? _targetOptions.FirstOrDefault();
            if (previousWasAutomaticDefault)
            {
                SetSelectedTargetOptionAsDefault(option);
            }
            else
            {
                SelectedTargetOption = option;
            }
        }
        else
        {
            SetSelectedTargetOptionAsDefault(FindDefaultTargetOption(SkillKind.Ex) ?? _targetOptions.FirstOrDefault());
        }

        if (HasSelectedTimelineObject && !string.IsNullOrWhiteSpace(_selectedTimelineSkillId))
        {
            var skill = _plan.SkillCasts.FirstOrDefault(item => item.Id == _selectedTimelineSkillId);
            RebuildSelectedTimelineTargetOptions(skill);
        }
    }

    private void RebuildSelectedTimelineTargetOptions(SkillCast? skill)
    {
        _selectedTimelineTargetOptions.Clear();
        if (skill is null)
        {
            SelectedTimelineTargetOption = null;
            OnPropertyChanged(nameof(SelectedTimelineTargetOptions));
            return;
        }

        _selectedTimelineTargetOptions.Add(new TargetOptionViewModel("自身", UnitRef.Student(skill.StudentId)));
        _selectedTimelineTargetOptions.Add(new TargetOptionViewModel("全体我方", UnitRef.AllAllies()));
        _selectedTimelineTargetOptions.Add(new TargetOptionViewModel("除自身外全体我方", UnitRef.AllAlliesExceptSelf()));
        _selectedTimelineTargetOptions.Add(new TargetOptionViewModel("全体我方前排", UnitRef.AllFrontAllies()));
        _selectedTimelineTargetOptions.Add(new TargetOptionViewModel("全体我方后排", UnitRef.AllBackAllies()));

        var mainEnemy = _plan.MainEnemy ?? EnemySnapshot.Main(string.Empty);
        _selectedTimelineTargetOptions.Add(new TargetOptionViewModel(
            string.IsNullOrWhiteSpace(mainEnemy.DisplayName) ? "主敌人" : mainEnemy.DisplayName,
            UnitRef.MainEnemy(mainEnemy.Id)));

        foreach (var student in _plan.Students.Where(student => student.Id != skill.StudentId))
        {
            _selectedTimelineTargetOptions.Add(new TargetOptionViewModel(student.DisplayName, UnitRef.Student(student.Id)));
        }
        foreach (var unit in _plan.OtherUnits)
        {
            _selectedTimelineTargetOptions.Add(new TargetOptionViewModel(unit.DisplayName, UnitRef.OtherUnit(unit.Id)));
        }

        SelectedTimelineTargetOption = _selectedTimelineTargetOptions.FirstOrDefault(option => option.Target == skill.Target)
            ?? _selectedTimelineTargetOptions.FirstOrDefault();
        OnPropertyChanged(nameof(SelectedTimelineTargetOptions));
    }

    private void LoadSelectedTimelineEditor()
    {
        _isLoadingSelectedTimelineEditor = true;
        try
        {
            LoadSelectedTimelineEditorCore();
        }
        finally
        {
            _isLoadingSelectedTimelineEditor = false;
        }
    }

    private void LoadSelectedTimelineEditorCore()
    {
        _selectedTimelineKind = TimelineSelectionKind.None;
        SelectedTimelineTitle = string.Empty;
        SelectedTimelineTimeText = string.Empty;
        SelectedTimelineEndTimeText = string.Empty;
        SelectedTimelineValueText = string.Empty;
        SelectedTimelineTargetOption = null;
        SelectedTimelineExOption = null;
        SelectedTimelineNote = string.Empty;
        SelectedTimelineUseCopiedCard = false;
        SelectedTimelineHasCostManualOverride = false;

        if (!string.IsNullOrWhiteSpace(_selectedTimelineSkillId) &&
            _plan.SkillCasts.FirstOrDefault(item => item.Id == _selectedTimelineSkillId) is { } skill)
        {
            var student = _plan.Students.FirstOrDefault(item => item.Id == skill.StudentId);
            _selectedTimelineKind = skill.Kind == SkillKind.Ex ? TimelineSelectionKind.Ex : TimelineSelectionKind.Normal;
            SelectedTimelineTitle = $"{student?.DisplayName ?? skill.StudentId} {(skill.Kind == SkillKind.Ex ? "EX" : "NS")}";
            SelectedTimelineTimeText = TimeDisplayFormatter.Format(ElapsedToCountdown(skill.CastTime.TotalSeconds));
            SelectedTimelineValueText = skill.Kind == SkillKind.Ex
                ? (ResolveDisplayedSkillCost(skill, student) ??
                   (student is null ? 0 : ResolveSkillTemplateCost(student, skill.ExOptionId))).ToString(CultureInfo.InvariantCulture)
                : string.Empty;
            RebuildSelectedTimelineTargetOptions(skill);
            SelectedTimelineExOption = _exOptionChoices.FirstOrDefault(option => option.Id == skill.ExOptionId)
                ?? _exOptionChoices.FirstOrDefault();
            SelectedTimelineNote = skill.Note;
            SelectedTimelineUseCopiedCard = skill.IsCopiedCard == true;
            SelectedTimelineHasCostManualOverride = skill.Kind == SkillKind.Ex && skill.IsCostManualOverride;
        }
        else if (!string.IsNullOrWhiteSpace(_selectedTimelineEventId) &&
                 _plan.Events.FirstOrDefault(item => item.Id == _selectedTimelineEventId) is { } missionEvent)
        {
            _selectedTimelineKind = TimelineSelectionKind.Event;
            SelectedTimelineTitle = "关卡事件";
            SelectedTimelineTimeText = TimeDisplayFormatter.Format(ElapsedToCountdown(missionEvent.StartTime.TotalSeconds));
            SelectedTimelineEndTimeText = TimeDisplayFormatter.Format(ElapsedToCountdown(missionEvent.EndTime.TotalSeconds));
            SelectedTimelineNote = missionEvent.Note;
        }
        else if (!string.IsNullOrWhiteSpace(_selectedStageMechanicChangeId) &&
                 _plan.StageMechanicChanges.FirstOrDefault(item => item.Id == _selectedStageMechanicChangeId) is { } stageChange)
        {
            _selectedTimelineKind = TimelineSelectionKind.StageMechanic;
            var choice = _stageMechanicChoices.FirstOrDefault(item => item.MechanismId == stageChange.MechanismId);
            SelectedTimelineTitle = $"关卡机制：{choice?.DisplayName ?? stageChange.MechanismId}";
            SelectedTimelineTimeText = TimeDisplayFormatter.Format(ElapsedToCountdown(stageChange.StartTime.TotalSeconds));
            SelectedTimelineEndTimeText = TimeDisplayFormatter.Format(
                ElapsedToCountdown(stageChange.EndTime?.TotalSeconds ?? stageChange.StartTime.TotalSeconds));
            if (stageChange.EndTime is { } stageEnd && stageEnd.Value > _plan.Duration.Value)
            {
                SelectedTimelineEndTimeText = TimeDisplayFormatter.FormatSigned(
                    _plan.Duration.TotalSeconds - stageEnd.TotalSeconds);
            }
            SelectedTimelineNote = stageChange.Note;
        }
        else if (!string.IsNullOrWhiteSpace(_selectedStudentMechanicTriggerId) &&
                 _plan.StudentMechanicTriggers.FirstOrDefault(item => item.Id == _selectedStudentMechanicTriggerId) is { } studentTrigger)
        {
            _selectedTimelineKind = TimelineSelectionKind.StudentMechanic;
            var choice = _studentMechanicTriggerChoices.FirstOrDefault(item =>
                item.StudentId == studentTrigger.StudentId &&
                item.RuleId == studentTrigger.RuleId);
            SelectedTimelineTitle = $"\u5B66\u751F\u673A\u5236\uFF1A{choice?.DisplayName ?? studentTrigger.RuleId}";
            SelectedTimelineTimeText = TimeDisplayFormatter.Format(ElapsedToCountdown(studentTrigger.Time.TotalSeconds));
            SelectedTimelineNote = studentTrigger.Note;
        }
        else if (!string.IsNullOrWhiteSpace(_selectedCostCheckpointId) &&
                 _plan.CostCheckpoints.FirstOrDefault(item => item.Id == _selectedCostCheckpointId) is { } checkpoint)
        {
            _selectedTimelineKind = TimelineSelectionKind.RecoveryRate;
            SelectedTimelineTitle = "回费速度节点";
            SelectedTimelineTimeText = TimeDisplayFormatter.Format(ElapsedToCountdown(checkpoint.Time.TotalSeconds));
            SelectedTimelineValueText = Math.Round(checkpoint.RecoveryPerSecond * 10000, MidpointRounding.AwayFromZero)
                .ToString(CultureInfo.InvariantCulture);
        }
        else if (!string.IsNullOrWhiteSpace(_selectedDirectCostChangeId) &&
                 _plan.DirectCostChanges.FirstOrDefault(item => item.Id == _selectedDirectCostChangeId) is { } directChange)
        {
            _selectedTimelineKind = TimelineSelectionKind.DirectCostChange;
            SelectedTimelineTitle = "费用直接增减";
            SelectedTimelineTimeText = TimeDisplayFormatter.Format(ElapsedToCountdown(directChange.Time.TotalSeconds));
            SelectedTimelineValueText = directChange.Amount.ToString("0.####", CultureInfo.InvariantCulture);
            SelectedTimelineNote = directChange.Note;
        }

        NotifySelectedTimelineEditorProperties();
    }

    private int? ResolveDisplayedSkillCost(SkillCast skill, StudentSnapshot? student)
    {
        if (skill.Kind != SkillKind.Ex || student is null)
        {
            return null;
        }

        if (skill.IsCostManualOverride && skill.CostOverride is { } manualCost)
        {
            return Math.Max(0, manualCost);
        }

        try
        {
            return new CostTimelineCalculator().Calculate(_plan).ResolvedCostFor(skill.Id) ??
                   skill.CostOverride ??
                   ResolveSkillTemplateCost(student, skill.ExOptionId);
        }
        catch
        {
            return skill.CostOverride ?? ResolveSkillTemplateCost(student, skill.ExOptionId);
        }
    }

    private void NotifySelectedTimelineEditorProperties()
    {
        OnPropertyChanged(nameof(HasSelectedTimelineObject));
        OnPropertyChanged(nameof(SelectedTimelineHasEnd));
        OnPropertyChanged(nameof(SelectedTimelineHasValue));
        OnPropertyChanged(nameof(SelectedTimelineHasTarget));
        OnPropertyChanged(nameof(SelectedTimelineHasExOption));
        OnPropertyChanged(nameof(SelectedTimelineHasValueWithExOption));
        OnPropertyChanged(nameof(SelectedTimelineHasValueWithoutExOption));
        OnPropertyChanged(nameof(SelectedTimelineUsesStandaloneTimeRow));
        OnPropertyChanged(nameof(SelectedTimelineCanUseCopiedCard));
        OnPropertyChanged(nameof(SelectedTimelineHasNote));
        OnPropertyChanged(nameof(SelectedTimelineValueLabel));
        OnPropertyChanged(nameof(SelectedTimelineShowsCostOverrideBadge));
        OnPropertyChanged(nameof(SelectedTimelineCostOverrideIcon));
        OnPropertyChanged(nameof(SelectedTimelineCostOverrideForeground));
    }

    private static double ParseDoubleOrFallback(string? text, double fallback) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : fallback;

    private static double ParseClockOrFallback(string? text, double fallback) =>
        TimeDisplayFormatter.TryParseUserInput(text, out var value)
            ? value
            : ParseDoubleOrFallback(text, fallback);

    private static double ParseSignedClockOrFallback(string? text, double fallback) =>
        TimeDisplayFormatter.TryParseSignedUserInput(text, out var value)
            ? value
            : fallback;

    private static double NormalizeUnboundedElapsedTime(double seconds) =>
        Math.Round(
            Math.Max(0, double.IsFinite(seconds) ? seconds : 0) * TimeTick.TicksPerSecond,
            MidpointRounding.AwayFromZero) / TimeTick.TicksPerSecond;

    private static int ResolveSkillTemplateCost(StudentSnapshot student, string? exOptionId)
    {
        var option = StudentSkillEffectResolver.ResolveExOption(student, exOptionId);
        return option?.Cost ?? student.ExCost;
    }

    private static int ParseIntOrFallback(string? text, int fallback) =>
        int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : fallback;

    private void ResetRecoveryFormula()
    {
        _recoveryUnitCount = Math.Clamp(Students.Count, 0, Math.Max(10, Students.Count));
        _recoveryFlatAmount = 0;
        _recoveryPercent = 0;
        OnPropertyChanged(nameof(RecoveryUnitCount));
        OnPropertyChanged(nameof(RecoveryFlatAmount));
        OnPropertyChanged(nameof(RecoveryPercent));
        UpdateRecoveryResultFromFormula();
    }

    private void UpdateRecoveryResultFromFormula()
    {
        var rawResult = (_recoveryUnitCount * 700d + _recoveryFlatAmount) * (1 + _recoveryPercent / 100d);
        var rounded = (int)Math.Round(rawResult, MidpointRounding.AwayFromZero);
        RecoveryResult = rounded;
    }

    private static double Clamp(double value, double min, double max) => Math.Min(Math.Max(value, min), max);

    private static double ClampFinite(double value, double min, double max) =>
        double.IsFinite(value) ? Clamp(value, min, max) : min;

    private void EnsureTimelineObjectIds()
    {
        for (var index = 0; index < _plan.SkillCasts.Count; index++)
        {
            if (string.IsNullOrWhiteSpace(_plan.SkillCasts[index].Id))
            {
                _plan.SkillCasts[index] = _plan.SkillCasts[index] with { Id = Guid.NewGuid().ToString("N") };
            }
        }

        for (var index = 0; index < _plan.Events.Count; index++)
        {
            if (string.IsNullOrWhiteSpace(_plan.Events[index].Id))
            {
                _plan.Events[index] = _plan.Events[index] with { Id = Guid.NewGuid().ToString("N") };
            }
        }

        for (var index = 0; index < _plan.CostCheckpoints.Count; index++)
        {
            if (string.IsNullOrWhiteSpace(_plan.CostCheckpoints[index].Id))
            {
                _plan.CostCheckpoints[index] = _plan.CostCheckpoints[index] with { Id = Guid.NewGuid().ToString("N") };
            }
        }

        for (var index = 0; index < _plan.DirectCostChanges.Count; index++)
        {
            if (string.IsNullOrWhiteSpace(_plan.DirectCostChanges[index].Id))
            {
                _plan.DirectCostChanges[index] = _plan.DirectCostChanges[index] with { Id = Guid.NewGuid().ToString("N") };
            }
        }

        for (var index = 0; index < _plan.StageMechanicChanges.Count; index++)
        {
            if (string.IsNullOrWhiteSpace(_plan.StageMechanicChanges[index].Id))
            {
                _plan.StageMechanicChanges[index] = _plan.StageMechanicChanges[index] with
                {
                    Id = Guid.NewGuid().ToString("N")
                };
            }
        }

        for (var index = 0; index < _plan.StudentMechanicTriggers.Count; index++)
        {
            if (string.IsNullOrWhiteSpace(_plan.StudentMechanicTriggers[index].Id))
            {
                _plan.StudentMechanicTriggers[index] = _plan.StudentMechanicTriggers[index] with
                {
                    Id = Guid.NewGuid().ToString("N")
                };
            }
        }
    }

    private void CaptureSkillSnapshotForUndo()
    {
        _dragStartSnapshot = null;
        _undoSkillSnapshots.Push(CreateTimelineEditSnapshot());
        _redoSkillSnapshots.Clear();
    }

    private TimelineEditSnapshot CreateTimelineEditSnapshot() =>
        new(
            _plan.SkillCasts.ToList(),
            _plan.Events.ToList(),
            _plan.Students.ToList(),
            _plan.OtherUnits.ToList(),
            _plan.CostCheckpoints.ToList(),
            _plan.DirectCostChanges.ToList(),
            _plan.StageMechanicChanges.ToList(),
            _plan.StudentMechanicTriggers.ToList(),
            _plan.SuppressedAutomaticStageMechanicIds.ToHashSet(StringComparer.Ordinal),
            _plan.MaxCost,
            _plan.CompactStudentIds.ToHashSet(StringComparer.Ordinal),
            _plan.InitialCardOrderStudentIds.ToList());

    private TimelineSelectionState CaptureTimelineSelectionState() =>
        new(
            _selectedTimelineSkillId,
            _selectedTimelineEventId,
            _selectedStageMechanicChangeId,
            _selectedStudentMechanicTriggerId,
            _selectedCostCheckpointId,
            _selectedDirectCostChangeId);

    private void RestoreTimelineSelectionState(TimelineSelectionState selection)
    {
        _selectedTimelineSkillId = !string.IsNullOrWhiteSpace(selection.SkillId) &&
                                   _plan.SkillCasts.Any(item => item.Id == selection.SkillId)
            ? selection.SkillId
            : null;
        _selectedTimelineEventId = !string.IsNullOrWhiteSpace(selection.EventId) &&
                                   _plan.Events.Any(item => item.Id == selection.EventId)
            ? selection.EventId
            : null;
        _selectedStageMechanicChangeId = !string.IsNullOrWhiteSpace(selection.StageMechanicChangeId) &&
                                         _plan.StageMechanicChanges.Any(item => item.Id == selection.StageMechanicChangeId)
            ? selection.StageMechanicChangeId
            : null;
        _selectedStudentMechanicTriggerId = !string.IsNullOrWhiteSpace(selection.StudentMechanicTriggerId) &&
                                            _plan.StudentMechanicTriggers.Any(item => item.Id == selection.StudentMechanicTriggerId)
            ? selection.StudentMechanicTriggerId
            : null;
        _selectedCostCheckpointId = !string.IsNullOrWhiteSpace(selection.CostCheckpointId) &&
                                    _plan.CostCheckpoints.Any(item => item.Id == selection.CostCheckpointId)
            ? selection.CostCheckpointId
            : null;
        _selectedDirectCostChangeId = !string.IsNullOrWhiteSpace(selection.DirectCostChangeId) &&
                                      _plan.DirectCostChanges.Any(item => item.Id == selection.DirectCostChangeId)
            ? selection.DirectCostChangeId
            : null;

        if (_selectedTimelineSkillId is null &&
            _selectedTimelineEventId is null &&
            _selectedStageMechanicChangeId is null &&
            _selectedStudentMechanicTriggerId is null &&
            _selectedCostCheckpointId is null &&
            _selectedDirectCostChangeId is null)
        {
            ClearTimelineSelection();
            return;
        }

        if (!string.IsNullOrWhiteSpace(_selectedTimelineSkillId) &&
            _plan.SkillCasts.FirstOrDefault(item => item.Id == _selectedTimelineSkillId) is { } selectedSkill)
        {
            SelectedStudentId = selectedSkill.StudentId;
        }
        LoadSelectedTimelineEditor();
        OnPropertyChanged(nameof(CanDeleteSelectedTimelineObject));
    }

    private bool SnapshotMatchesCurrentPlan(TimelineEditSnapshot snapshot) =>
        SkillCastListsEqual(snapshot.SkillCasts, _plan.SkillCasts) &&
        snapshot.Events.SequenceEqual(_plan.Events) &&
        snapshot.Students.SequenceEqual(_plan.Students) &&
        snapshot.OtherUnits.SequenceEqual(_plan.OtherUnits) &&
        snapshot.CostCheckpoints.SequenceEqual(_plan.CostCheckpoints) &&
        snapshot.DirectCostChanges.SequenceEqual(_plan.DirectCostChanges) &&
        snapshot.StageMechanicChanges.SequenceEqual(_plan.StageMechanicChanges) &&
        snapshot.StudentMechanicTriggers.SequenceEqual(_plan.StudentMechanicTriggers) &&
        snapshot.SuppressedAutomaticStageMechanicIds.SetEquals(_plan.SuppressedAutomaticStageMechanicIds) &&
        Math.Abs(snapshot.MaxCost - _plan.MaxCost) < 0.0001 &&
        snapshot.CompactStudentIds.SetEquals(_plan.CompactStudentIds) &&
        snapshot.InitialCardOrderStudentIds.SequenceEqual(_plan.InitialCardOrderStudentIds);

    private static bool SkillCastListsEqual(IReadOnlyList<SkillCast> left, IReadOnlyList<SkillCast> right)
    {
        if (left.Count != right.Count)
        {
            return false;
        }

        for (var index = 0; index < left.Count; index++)
        {
            if (!SkillCastEquals(left[index], right[index]))
            {
                return false;
            }
        }

        return true;
    }

    private static bool SkillCastEquals(SkillCast left, SkillCast right) =>
        left.StudentId == right.StudentId &&
        left.Kind == right.Kind &&
        left.CastTime == right.CastTime &&
        left.Target == right.Target &&
        left.CostOverride == right.CostOverride &&
        left.EffectKind == right.EffectKind &&
        left.Note == right.Note &&
        left.Id == right.Id &&
        left.ExOptionId == right.ExOptionId &&
        left.IsCopiedCard == right.IsCopiedCard &&
        left.IsCostManualOverride == right.IsCostManualOverride &&
        UnitRefListsEqual(left.EffectTargets, right.EffectTargets);

    private static bool UnitRefListsEqual(IReadOnlyList<UnitRef>? left, IReadOnlyList<UnitRef>? right)
    {
        if (left is null || right is null)
        {
            return left is null && right is null;
        }

        if (left.Count != right.Count)
        {
            return false;
        }

        for (var index = 0; index < left.Count; index++)
        {
            if (left[index] != right[index])
            {
                return false;
            }
        }

        return true;
    }

    private void RestoreTimelineEditSnapshot(TimelineEditSnapshot snapshot)
    {
        var studentListChanged = !snapshot.Students.SequenceEqual(_plan.Students);
        _plan.SkillCasts.Clear();
        _plan.SkillCasts.AddRange(snapshot.SkillCasts);
        _plan.Events.Clear();
        _plan.Events.AddRange(snapshot.Events);
        _plan.Students.Clear();
        _plan.Students.AddRange(snapshot.Students);
        _plan.OtherUnits.Clear();
        _plan.OtherUnits.AddRange(snapshot.OtherUnits);
        _plan.CostCheckpoints.Clear();
        _plan.CostCheckpoints.AddRange(snapshot.CostCheckpoints);
        _plan.DirectCostChanges.Clear();
        _plan.DirectCostChanges.AddRange(snapshot.DirectCostChanges);
        _plan.StageMechanicChanges.Clear();
        _plan.StageMechanicChanges.AddRange(snapshot.StageMechanicChanges);
        _plan.StudentMechanicTriggers.Clear();
        _plan.StudentMechanicTriggers.AddRange(snapshot.StudentMechanicTriggers);
        _plan.SuppressedAutomaticStageMechanicIds.Clear();
        foreach (var id in snapshot.SuppressedAutomaticStageMechanicIds)
        {
            _plan.SuppressedAutomaticStageMechanicIds.Add(id);
        }
        _plan.MaxCost = snapshot.MaxCost;
        _plan.CompactStudentIds.Clear();
        foreach (var studentId in snapshot.CompactStudentIds)
        {
            _plan.CompactStudentIds.Add(studentId);
        }
        _plan.InitialCardOrderStudentIds.Clear();
        _plan.InitialCardOrderStudentIds.AddRange(snapshot.InitialCardOrderStudentIds);
        EnsureInitialCardOrder(autoConfigureIfEmpty: true);
        if (_plan.Students.All(student => student.Id != _selectedStudentId))
        {
            _selectedStudentId = _plan.Students.FirstOrDefault()?.Id ?? string.Empty;
        }
        SkillExCost = SelectedStudent?.ExCost ?? 0;
        RebuildStudentSkillChoices();
        RebuildInitialCardOrderStudents();
        RebuildTargetOptions(selectDefault: studentListChanged);
        RebuildStageMechanicChoices();
        RebuildStudentMechanicTriggerChoices();
        ClearTimelineSelection();
        RefreshComputedViews();
        OnPropertyChanged(nameof(IsUnrestrictedBattle));
        OnPropertyChanged(nameof(MissionMaxCost));
        OnPropertyChanged(nameof(SelectedStudentId));
        OnPropertyChanged(nameof(SelectedStudent));
        OnPropertyChanged(nameof(SelectedStudentSummary));
    }

    private static double SnapMaxCost(double value, bool isUnrestrictedBattle) =>
        (isUnrestrictedBattle ? UnrestrictedBattleMaxCosts : NormalBattleMaxCosts)
            .OrderBy(candidate => Math.Abs(candidate - value))
            .ThenBy(candidate => candidate)
            .First();

    private static MissionPlan CreateDefaultPlan()
    {
        var plan = new MissionPlan
        {
            Title = string.Empty,
            Duration = TimeTick.FromSeconds(240),
            InitialCostDelay = TimeTick.FromSeconds(2),
            IsUnrestrictedBattle = false,
            MainEnemy = EnemySnapshot.Main(string.Empty)
        };
        plan.CostCheckpoints.Add(new CostCheckpoint(TimeTick.Zero, 0, Source: "初始回费延迟"));
        plan.CostCheckpoints.Add(new CostCheckpoint(TimeTick.FromSeconds(2), 0.42, Source: "默认基础回费"));
        return plan;
    }

    private sealed record TimelineEditSnapshot(
        List<SkillCast> SkillCasts,
        List<MissionEvent> Events,
        List<StudentSnapshot> Students,
        List<EnemySnapshot> OtherUnits,
        List<CostCheckpoint> CostCheckpoints,
        List<DirectCostChange> DirectCostChanges,
        List<StageMechanicChangePoint> StageMechanicChanges,
        List<StudentMechanicTriggerPoint> StudentMechanicTriggers,
        HashSet<string> SuppressedAutomaticStageMechanicIds,
        double MaxCost,
        HashSet<string> CompactStudentIds,
        List<string> InitialCardOrderStudentIds);

    private sealed record TimelineSelectionState(
        string? SkillId,
        string? EventId,
        string? StageMechanicChangeId,
        string? StudentMechanicTriggerId,
        string? CostCheckpointId,
        string? DirectCostChangeId);
}

public enum TimelineSelectionKind
{
    None,
    Ex,
    Normal,
    Event,
    StageMechanic,
    StudentMechanic,
    RecoveryRate,
    DirectCostChange
}

public sealed class StageMechanicChoiceViewModel
{
    public StageMechanicChoiceViewModel(StageMechanicRule rule)
    {
        MechanismId = rule.MechanismId;
        DisplayName = string.IsNullOrWhiteSpace(rule.DisplayName) ? rule.MechanismId : rule.DisplayName;
        RuleType = rule.Type;
        TimingMode = rule.Timing.Mode;
        TargetScope = StageMechanicTargetScope.None;
    }

    private StageMechanicChoiceViewModel(
        string mechanismId,
        string displayName,
        string ruleType,
        string timingMode,
        StageMechanicTargetScope targetScope)
    {
        MechanismId = mechanismId;
        DisplayName = displayName;
        RuleType = ruleType;
        TimingMode = timingMode;
        TargetScope = targetScope;
    }

    public static StageMechanicChoiceViewModel BuiltInPoint(
        string mechanismId,
        string displayName,
        StageMechanicTargetScope targetScope) =>
        new(mechanismId, displayName, "built_in", StageMechanicTimingModes.ManualPoint, targetScope);

    public string MechanismId { get; }

    public string DisplayName { get; }

    public string RuleType { get; }

    public string TimingMode { get; }

    public StageMechanicTargetScope TargetScope { get; }

    public bool RequiresTarget => TargetScope != StageMechanicTargetScope.None;

    public bool IsPointMechanism => TimingMode is
        StageMechanicTimingModes.ManualPoint or
        StageMechanicTimingModes.FixedPoint or
        StageMechanicTimingModes.TriggeredStateMachine;

    public bool IsIntervalMechanism => !IsPointMechanism;

    public override string ToString() => DisplayName;
}

public enum StageMechanicTargetScope
{
    None,
    Students
}

public sealed class StudentMechanicTriggerChoiceViewModel
{
    public StudentMechanicTriggerChoiceViewModel(ExCostManualTriggerDefinition definition)
    {
        StudentId = definition.StudentId;
        StudentName = definition.StudentName;
        RuleId = definition.RuleId;
        MechanismName = definition.DisplayName;
    }

    public string StudentId { get; }

    public string StudentName { get; }

    public string RuleId { get; }

    public string MechanismName { get; }

    public string Key => $"{StudentId}:{RuleId}";

    public string DisplayName => $"{StudentName}-{MechanismName}";

    public override string ToString() => DisplayName;
}

public sealed record TextAxisImportSettings(string ApiKey, string AppVersion = "");
