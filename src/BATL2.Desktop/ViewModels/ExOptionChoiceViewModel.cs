using BATL2.Core.Domain;

namespace BATL2.Desktop.ViewModels;

public sealed class ExOptionChoiceViewModel : ViewModelBase
{
    private bool _isSelected;

    public ExOptionChoiceViewModel(
        string id,
        string label,
        int cost,
        SkillEffectKind effectKind,
        SkillDefaultTargetKind defaultTarget,
        double preCastSeconds,
        double durationSeconds)
    {
        Id = id;
        Label = label;
        Cost = cost;
        EffectKind = effectKind;
        DefaultTarget = defaultTarget;
        PreCastSeconds = preCastSeconds;
        DurationSeconds = durationSeconds;
    }

    public string Id { get; }
    public string Label { get; }
    public int Cost { get; }
    public SkillEffectKind EffectKind { get; }
    public SkillDefaultTargetKind DefaultTarget { get; }
    public double PreCastSeconds { get; }
    public double DurationSeconds { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }
}
