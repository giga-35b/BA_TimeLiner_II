using System;
using System.Collections.Generic;
using System.Globalization;
using BATL2.Core.Domain;

namespace BATL2.Desktop.ViewModels;

public sealed class SkillEffectEditorItemViewModel : ViewModelBase
{
    private string _type;
    private int _cost;
    private double _cooldownSeconds;
    private double _preCastSeconds;
    private double _durationSeconds;
    private string _defaultTarget;
    private int _index;

    public SkillEffectEditorItemViewModel(
        int index,
        string type,
        int cost,
        double cooldownSeconds,
        double preCastSeconds,
        double durationSeconds,
        string defaultTarget = "自身")
    {
        _index = index;
        _type = NormalizeSkillType(type);
        _cost = Math.Clamp(cost, 0, 10);
        _cooldownSeconds = NormalizeFrame(cooldownSeconds, 300);
        _preCastSeconds = NormalizeFrame(preCastSeconds, 10);
        _durationSeconds = NormalizeFrame(durationSeconds, 300);
        _defaultTarget = NormalizeDefaultTarget(defaultTarget);
    }

    public IReadOnlyList<string> SkillTypeOptions { get; } = ["常规", "伤害", "buff"];

    public IReadOnlyList<string> DefaultTargetOptions { get; } =
    [
        "自身", "全体我方", "除自身外全体我方", "全体我方前排", "全体我方后排", "主c", "主敌人"
    ];

    public string EffectLabel => $"效果 {_index + 1}";

    public bool IsPrimaryEffect => _index == 0;

    public bool IsAdditionalEffect => !IsPrimaryEffect;

    public string Type
    {
        get => _type;
        set => SetProperty(ref _type, NormalizeSkillType(value));
    }

    public int Cost
    {
        get => _cost;
        set => SetProperty(ref _cost, Math.Clamp(value, 0, 10));
    }

    public double CooldownSeconds
    {
        get => _cooldownSeconds;
        set
        {
            if (SetProperty(ref _cooldownSeconds, NormalizeFrame(value, 300)))
            {
                OnPropertyChanged(nameof(CooldownDisplay));
            }
        }
    }

    public string CooldownDisplay => FormatSeconds(CooldownSeconds);

    public double PreCastSeconds
    {
        get => _preCastSeconds;
        set
        {
            if (SetProperty(ref _preCastSeconds, NormalizeFrame(value, 10)))
            {
                OnPropertyChanged(nameof(PreCastDisplay));
            }
        }
    }

    public string PreCastDisplay => FormatSeconds(PreCastSeconds);

    public double DurationSeconds
    {
        get => _durationSeconds;
        set
        {
            if (SetProperty(ref _durationSeconds, NormalizeFrame(value, 300)))
            {
                OnPropertyChanged(nameof(DurationDisplay));
            }
        }
    }

    public string DurationDisplay => FormatSeconds(DurationSeconds);

    public string DefaultTarget
    {
        get => _defaultTarget;
        set => SetProperty(ref _defaultTarget, NormalizeDefaultTarget(value));
    }

    public void UpdateIndex(int index)
    {
        _index = index;
        OnPropertyChanged(nameof(EffectLabel));
        OnPropertyChanged(nameof(IsPrimaryEffect));
        OnPropertyChanged(nameof(IsAdditionalEffect));
    }

    public StudentSkillEffect ToDomain() => new()
    {
        EffectKind = StudentEditorViewModel.ParseSkillTypeLabel(Type),
        PreCastSeconds = PreCastSeconds,
        DurationSeconds = DurationSeconds,
        DefaultTarget = StudentMetadataLabels.ParseDefaultTarget(DefaultTarget)
    };

    private static double NormalizeFrame(double value, double maximum) =>
        Math.Round(Math.Clamp(double.IsFinite(value) ? value : 0, 0, maximum) * TimeTick.TicksPerSecond,
            MidpointRounding.AwayFromZero) / TimeTick.TicksPerSecond;

    private static string FormatSeconds(double value) =>
        value.ToString("0.0##", CultureInfo.InvariantCulture);

    private static string NormalizeSkillType(string? value) =>
        value switch
        {
            "Damage" or "伤害" => "伤害",
            "Buff" or "buff" => "buff",
            _ => "常规"
        };

    private static string NormalizeDefaultTarget(string? value) =>
        StudentMetadataLabels.ToLabel(StudentMetadataLabels.ParseDefaultTarget(value));
}
