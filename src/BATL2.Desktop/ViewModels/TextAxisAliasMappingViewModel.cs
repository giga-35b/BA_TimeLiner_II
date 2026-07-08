using System.Collections.Generic;
using System.Linq;

namespace BATL2.Desktop.ViewModels;

public enum TextAxisAliasMappingKind
{
    Ex,
    NonEx,
    SegmentationError,
    Custom
}

public sealed record TextAxisAliasOption(
    TextAxisAliasMappingKind Kind,
    string Label,
    string StudentId = "",
    string ExOptionId = "")
{
    public override string ToString() => Label;
}

public sealed record TextAxisAliasHint(
    string Term,
    string Meaning,
    string StudentId,
    string ExOption,
    string Label,
    string CustomText,
    int Count,
    IReadOnlyList<string> Examples);

public sealed class TextAxisAliasMappingViewModel : ViewModelBase
{
    private string _term;
    private TextAxisAliasOption _selectedOption;
    private string _customText = string.Empty;

    public TextAxisAliasMappingViewModel(
        string term,
        int count,
        IReadOnlyList<string> examples,
        IReadOnlyList<TextAxisAliasOption> options,
        TextAxisAliasOption? defaultOption)
    {
        _term = term;
        Count = count;
        Examples = examples;
        Options = options;
        _selectedOption = defaultOption ?? options.First();
    }

    public string Term
    {
        get => _term;
        set
        {
            if (SetProperty(ref _term, value ?? string.Empty))
            {
                OnPropertyChanged(nameof(Summary));
            }
        }
    }

    public int Count { get; }

    public IReadOnlyList<string> Examples { get; }

    public string ExamplesText => string.Join(" / ", Examples.Take(3));

    public bool HasExamples => Examples.Count > 0;

    public string CountLabel => Count > 0 ? $"出现 {Count} 次" : "手动添加";

    public IReadOnlyList<TextAxisAliasOption> Options { get; }

    public TextAxisAliasOption SelectedOption
    {
        get => _selectedOption;
        set
        {
            if (SetProperty(ref _selectedOption, value))
            {
                OnPropertyChanged(nameof(Summary));
                OnPropertyChanged(nameof(IsCustomSelected));
            }
        }
    }

    public string CustomText
    {
        get => _customText;
        set
        {
            if (SetProperty(ref _customText, value ?? string.Empty))
            {
                OnPropertyChanged(nameof(Summary));
            }
        }
    }

    public bool IsCustomSelected => SelectedOption.Kind == TextAxisAliasMappingKind.Custom;

    public string Summary => IsCustomSelected
        ? $"{Term} → 自定义：{(string.IsNullOrWhiteSpace(CustomText) ? "（未填写）" : CustomText)}"
        : $"{Term} → {SelectedOption.Label}";

    public TextAxisAliasHint ToHint()
    {
        var meaning = SelectedOption.Kind switch
        {
            TextAxisAliasMappingKind.Ex => "ex",
            TextAxisAliasMappingKind.NonEx => "non_ex",
            TextAxisAliasMappingKind.SegmentationError => "segmentation_error",
            TextAxisAliasMappingKind.Custom => "custom",
            _ => "unknown"
        };

        return new TextAxisAliasHint(
            Term,
            meaning,
            SelectedOption.StudentId,
            SelectedOption.ExOptionId,
            IsCustomSelected ? CustomText : SelectedOption.Label,
            CustomText,
            Count,
            Examples);
    }
}
