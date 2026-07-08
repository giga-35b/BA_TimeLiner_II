using BATL2.Core.Domain;

namespace BATL2.Desktop.ViewModels;

public sealed class ExEffectChoiceViewModel : ViewModelBase
{
    private bool _isSelected;

    public ExEffectChoiceViewModel(int index, SkillEffectKind effectKind, SkillDefaultTargetKind defaultTarget)
    {
        Index = index;
        EffectKind = effectKind;
        DefaultTarget = defaultTarget;
        Label = $"效果{index + 1} {EffectKindLabel(effectKind)}";
    }

    public int Index { get; }

    public SkillEffectKind EffectKind { get; }

    public SkillDefaultTargetKind DefaultTarget { get; }

    public string Label { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    private static string EffectKindLabel(SkillEffectKind kind) => kind switch
    {
        SkillEffectKind.Damage => "伤害",
        SkillEffectKind.Buff => "buff",
        _ => "常规"
    };
}
