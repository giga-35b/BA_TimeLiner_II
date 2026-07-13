using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using BATL2.Core.Domain;

namespace BATL2.Desktop.ViewModels;

public sealed class ExSkillEditorItemViewModel : ViewModelBase
{
    private string _type;
    private int _cost;
    private double _preCastSeconds;
    private double _durationSeconds;
    private double _projectileSeconds;
    private double _recoverySeconds;
    private bool _isAdvanced;
    private string _defaultTarget;
    private string _commonName;
    private int _index;
    private int _totalCount;
    private int _effectCount = 1;
    private bool _isSyncingEffects;
    private readonly List<SkillEffectEditorItemViewModel> _cachedEffects = [];

    public ExSkillEditorItemViewModel(
        string id,
        int index,
        int totalCount,
        string type,
        int cost,
        double preCastSeconds,
        double durationSeconds,
        double projectileSeconds,
        double recoverySeconds,
        string defaultTarget,
        string commonName,
        IReadOnlyList<StudentSkillEffect>? effects = null)
    {
        Id = id;
        _index = index;
        _totalCount = totalCount;
        _type = NormalizeSkillType(type);
        _cost = cost;
        _preCastSeconds = preCastSeconds;
        _durationSeconds = durationSeconds;
        _projectileSeconds = NormalizeFrame(projectileSeconds, 9.967);
        _recoverySeconds = NormalizeFrame(recoverySeconds, 9.967);
        _isAdvanced = _projectileSeconds > 0 || _recoverySeconds > 0;
        _defaultTarget = NormalizeDefaultTarget(defaultTarget);
        _commonName = commonName;
        LoadEffects(effects);
    }

    public string Id { get; }

    public IReadOnlyList<string> SkillTypeOptions { get; } = ["常规", "伤害", "buff"];

    public IReadOnlyList<string> DefaultTargetOptions { get; } =
    [
        "自身", "全体我方", "除自身外全体我方", "全体我方前排", "全体我方后排", "主c", "主敌人"
    ];

    public string DisplayLabel => _totalCount == 1 ? "EX" : $"EX {ToRoman(_index + 1)}";

    public bool ShowCommonName => _totalCount > 1;

    public ObservableCollection<SkillEffectEditorItemViewModel> Effects { get; } = [];

    public int EffectCount
    {
        get => _effectCount;
        set
        {
            var clamped = Math.Clamp(value, 1, 5);
            if (SetProperty(ref _effectCount, clamped))
            {
                ResizeEffects(clamped);
            }
        }
    }

    public string Type
    {
        get => _type;
        set
        {
            var normalized = NormalizeSkillType(value);
            if (SetProperty(ref _type, normalized) && !_isSyncingEffects && Effects.FirstOrDefault() is { } first)
            {
                first.Type = normalized;
            }
        }
    }

    public int Cost
    {
        get => _cost;
        set
        {
            if (SetProperty(ref _cost, Math.Clamp(value, 0, 10)) && !_isSyncingEffects)
            {
                SynchronizeEffectCosts();
            }
        }
    }

    public double PreCastSeconds
    {
        get => _preCastSeconds;
        set
        {
            if (SetProperty(ref _preCastSeconds, NormalizeFrame(value, 10)))
            {
                OnPropertyChanged(nameof(PreCastDisplay));
                if (!_isSyncingEffects && Effects.FirstOrDefault() is { } first)
                {
                    first.PreCastSeconds = _preCastSeconds;
                }
            }
        }
    }

    public string PreCastDisplay => TimeDisplayFormatter.Format(PreCastSeconds);

    public double DurationSeconds
    {
        get => _durationSeconds;
        set
        {
            if (SetProperty(ref _durationSeconds, NormalizeFrame(value, 300)))
            {
                OnPropertyChanged(nameof(DurationDisplay));
                if (!_isSyncingEffects && Effects.FirstOrDefault() is { } first)
                {
                    first.DurationSeconds = _durationSeconds;
                }
            }
        }
    }

    public string DurationDisplay => TimeDisplayFormatter.Format(DurationSeconds);

    public double ProjectileSeconds
    {
        get => _projectileSeconds;
        set
        {
            if (SetProperty(ref _projectileSeconds, NormalizeFrame(value, 9.967)))
            {
                OnPropertyChanged(nameof(ProjectileDisplay));
            }
        }
    }

    public string ProjectileDisplay => TimeDisplayFormatter.FormatSeconds(ProjectileSeconds);

    public double RecoverySeconds
    {
        get => _recoverySeconds;
        set
        {
            if (SetProperty(ref _recoverySeconds, NormalizeFrame(value, 9.967)))
            {
                OnPropertyChanged(nameof(RecoveryDisplay));
            }
        }
    }

    public string RecoveryDisplay => TimeDisplayFormatter.FormatSeconds(RecoverySeconds);

    public bool IsAdvanced
    {
        get => _isAdvanced;
        set => SetProperty(ref _isAdvanced, value);
    }

    public string DefaultTarget
    {
        get => _defaultTarget;
        set
        {
            var normalized = NormalizeDefaultTarget(value);
            if (SetProperty(ref _defaultTarget, normalized) && !_isSyncingEffects && Effects.FirstOrDefault() is { } first)
            {
                first.DefaultTarget = normalized;
            }
        }
    }

    public string CommonName
    {
        get => _commonName;
        set => SetProperty(ref _commonName, value ?? string.Empty);
    }

    public void UpdatePosition(int index, int totalCount)
    {
        var previousDefaultName = DefaultCommonName(_index, _totalCount);
        _index = index;
        _totalCount = totalCount;
        var nextDefaultName = DefaultCommonName(_index, _totalCount);
        if (string.IsNullOrWhiteSpace(_commonName) || _commonName == previousDefaultName)
        {
            _commonName = nextDefaultName;
            OnPropertyChanged(nameof(CommonName));
        }
        OnPropertyChanged(nameof(DisplayLabel));
        OnPropertyChanged(nameof(ShowCommonName));
    }

    private void LoadEffects(IReadOnlyList<StudentSkillEffect>? effects)
    {
        var source = effects is { Count: > 0 }
            ? effects.Take(5).ToArray()
            : [new StudentSkillEffect
            {
                EffectKind = StudentEditorViewModel.ParseSkillTypeLabel(_type),
                PreCastSeconds = _preCastSeconds,
                DurationSeconds = _durationSeconds
            }];
        foreach (var effect in source)
        {
            CacheEffect(new SkillEffectEditorItemViewModel(
                _cachedEffects.Count,
                ToSkillTypeLabel(effect.EffectKind),
                _cost,
                0,
                effect.PreCastSeconds,
                effect.DurationSeconds,
                StudentMetadataLabels.ToLabel(effect.DefaultTarget ?? StudentMetadataLabels.ParseDefaultTarget(_defaultTarget))));
        }

        _effectCount = _cachedEffects.Count;
        foreach (var effect in _cachedEffects)
        {
            Effects.Add(effect);
        }
        SyncPrimaryFromEffect();
    }

    private void ResizeEffects(int count)
    {
        while (_cachedEffects.Count < count)
        {
            var source = _cachedEffects[0];
            CacheEffect(new SkillEffectEditorItemViewModel(
                _cachedEffects.Count,
                source.Type,
                _cost,
                0,
                source.PreCastSeconds,
                source.DurationSeconds,
                source.DefaultTarget));
        }

        Effects.Clear();
        for (var index = 0; index < count; index++)
        {
            _cachedEffects[index].UpdateIndex(index);
            Effects.Add(_cachedEffects[index]);
        }
        SynchronizeEffectCosts();
    }

    private void CacheEffect(SkillEffectEditorItemViewModel effect)
    {
        effect.PropertyChanged += OnEffectPropertyChanged;
        _cachedEffects.Add(effect);
    }

    private void OnEffectPropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (_isSyncingEffects || sender is not SkillEffectEditorItemViewModel effect)
        {
            return;
        }

        if (args.PropertyName == nameof(SkillEffectEditorItemViewModel.Cost) && effect.IsPrimaryEffect)
        {
            Cost = effect.Cost;
            return;
        }
        if (effect.IsPrimaryEffect)
        {
            SyncPrimaryFromEffect();
        }
    }

    private void SyncPrimaryFromEffect()
    {
        if (Effects.FirstOrDefault() is not { } first)
        {
            return;
        }
        _isSyncingEffects = true;
        Type = first.Type;
        Cost = first.Cost;
        PreCastSeconds = first.PreCastSeconds;
        DurationSeconds = first.DurationSeconds;
        DefaultTarget = first.DefaultTarget;
        _isSyncingEffects = false;
        SynchronizeEffectCosts();
    }

    private void SynchronizeEffectCosts()
    {
        _isSyncingEffects = true;
        foreach (var effect in _cachedEffects)
        {
            effect.Cost = _cost;
        }
        _isSyncingEffects = false;
    }

    private static string ToSkillTypeLabel(SkillEffectKind kind) => kind switch
    {
        SkillEffectKind.Damage => "伤害",
        SkillEffectKind.Buff => "buff",
        _ => "常规"
    };

    private static double NormalizeFrame(double value, double maximum) =>
        Math.Round(Math.Clamp(double.IsFinite(value) ? value : 0, 0, maximum) * TimeTick.TicksPerSecond,
            MidpointRounding.AwayFromZero) / TimeTick.TicksPerSecond;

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

    private static string DefaultCommonName(int index, int totalCount) =>
        totalCount == 1 ? "EX" : $"EX {ToRoman(index + 1)}";

    private static string NormalizeDefaultTarget(string? value) =>
        StudentMetadataLabels.ToLabel(StudentMetadataLabels.ParseDefaultTarget(value));

    private static string ToRoman(int value) => value switch
    {
        1 => "I",
        2 => "II",
        3 => "III",
        4 => "IV",
        _ => value.ToString()
    };
}
