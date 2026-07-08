using BATL2.Core.Domain;

namespace BATL2.Desktop.ViewModels;

public sealed record TargetOptionViewModel(string Label, UnitRef Target)
{
    public override string ToString() => Label;
}
