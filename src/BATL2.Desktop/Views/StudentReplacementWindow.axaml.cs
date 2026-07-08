using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Styling;
using BATL2.Desktop.ViewModels;

namespace BATL2.Desktop.Views;

public partial class StudentReplacementWindow : Window
{
    private Button? _selectedCurrentButton;
    private Button? _selectedReplacementButton;
    public StudentReplacementWindow()
    {
        InitializeComponent();
        Classes.Set("light", Application.Current?.RequestedThemeVariant == ThemeVariant.Light);
    }

    private void OnCurrentStudentClick(object? sender, RoutedEventArgs args)
    {
        if (DataContext is StudentReplacementViewModel viewModel && sender is Button { Tag: StudentSelectionItemViewModel item })
        {
            viewModel.SelectedCurrentStudent = item;
            _selectedCurrentButton?.Classes.Remove("selected");
            _selectedCurrentButton = (Button)sender;
            _selectedCurrentButton.Classes.Add("selected");
        }
    }

    private void OnReplacementStudentClick(object? sender, RoutedEventArgs args)
    {
        if (DataContext is StudentReplacementViewModel viewModel && sender is Button { Tag: StudentSelectionItemViewModel item })
        {
            viewModel.SelectedReplacementStudent = item;
            _selectedReplacementButton?.Classes.Remove("selected");
            _selectedReplacementButton = (Button)sender;
            _selectedReplacementButton.Classes.Add("selected");
        }
    }

    private void OnCancelClick(object? sender, RoutedEventArgs args) => Close(false);

    private void OnApplyClick(object? sender, RoutedEventArgs args)
    {
        if (DataContext is StudentReplacementViewModel { CanApply: true })
        {
            Close(true);
        }
    }
}
