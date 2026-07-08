using Avalonia.Interactivity;
using Avalonia.Controls;
using BATL2.Desktop.ViewModels;

namespace BATL2.Desktop.Views;

public partial class TextAxisAliasMappingWindow : Window
{
    public TextAxisAliasMappingWindow()
    {
        InitializeComponent();
    }

    private void OnConfirmClick(object? sender, RoutedEventArgs args) => Close(true);

    private void OnCancelClick(object? sender, RoutedEventArgs args) => Close(false);

    private void OnAddMappingClick(object? sender, RoutedEventArgs args)
    {
        if (DataContext is MissionPageViewModel mission)
        {
            mission.AddTextAxisAliasMapping();
        }
    }

    private void OnDeleteMappingClick(object? sender, RoutedEventArgs args)
    {
        if (DataContext is MissionPageViewModel mission &&
            sender is Button { DataContext: TextAxisAliasMappingViewModel mapping })
        {
            mission.RemoveTextAxisAliasMapping(mapping);
        }
    }
}
