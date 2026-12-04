using CommunityToolkit.Mvvm.ComponentModel;

namespace DinaryPOS.Desktop.Features.Inventory;

public sealed partial class SalesGroupSelectionItem : ObservableObject
{
    public required Guid Id { get; init; }

    public required string Name { get; init; }

    public string? ColorHex { get; init; }

    public bool IsSystem { get; init; }

    [ObservableProperty]
    private bool _isSelected;
}
