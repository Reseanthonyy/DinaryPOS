using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace DinaryPOS.Desktop.Navigation;

public sealed partial class NavigationItem : ObservableObject
{
    public required string ModuleKey { get; init; }

    public required string Label { get; init; }

    public required string Group { get; init; }

    public required string IconData { get; init; }

    public required Type TargetViewModelType { get; init; }

    public required Action<NavigationItem> OnSelected { get; init; }

    [ObservableProperty]
    private bool _isSelected;

    [RelayCommand]
    private void Select() => OnSelected(this);
}

public sealed record NavigationGroup(
    string Name,
    IReadOnlyList<NavigationItem> Items,
    bool ShowDividerWhenCollapsed);
