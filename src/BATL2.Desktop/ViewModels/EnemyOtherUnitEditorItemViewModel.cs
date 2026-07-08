using System;
using BATL2.Core.Domain;
using CommunityToolkit.Mvvm.Input;

namespace BATL2.Desktop.ViewModels;

public sealed class EnemyOtherUnitEditorItemViewModel : ViewModelBase
{
    private readonly Action<EnemyOtherUnitEditorItemViewModel> _remove;
    private string _name;
    private string _kindLabel;

    public EnemyOtherUnitEditorItemViewModel(
        string name,
        StageOtherUnitKind kind,
        Action<EnemyOtherUnitEditorItemViewModel> remove,
        bool isTemplateGenerated = false,
        string id = "")
    {
        Id = string.IsNullOrWhiteSpace(id) ? $"stage-unit-{Guid.NewGuid():N}" : id;
        _name = name;
        _kindLabel = EnemyEditorViewModel.ToOtherUnitKindLabel(kind);
        _remove = remove;
        IsTemplateGenerated = isTemplateGenerated;
        RemoveCommand = new RelayCommand(() => _remove(this));
    }

    public string Name
    {
        get => _name;
        set => SetProperty(ref _name, value ?? string.Empty);
    }

    public string KindLabel
    {
        get => _kindLabel;
        set => SetProperty(ref _kindLabel, value ?? string.Empty);
    }

    public IRelayCommand RemoveCommand { get; }

    public string Id { get; }

    public bool IsTemplateGenerated { get; }

    public StageOtherUnitProfile ToProfile() => new()
    {
        Id = Id,
        Name = Name.Trim(),
        Kind = EnemyEditorViewModel.FromOtherUnitKindLabel(KindLabel),
        IsTemplateGenerated = IsTemplateGenerated
    };
}
