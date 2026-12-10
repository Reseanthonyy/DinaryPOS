using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Desktop.Common;

namespace DinaryPOS.Desktop.Navigation;

public sealed partial class NavigationItem : ObservableObject
{
    public required string ModuleKey { get; init; }

    public required string Label { get; init; }

    public string? IconData { get; init; }

    public Type? TargetViewModelType { get; init; }

    public required Action<NavigationItem> OnSelected { get; init; }

    public IReadOnlyList<NavigationItem> Children { get; init; } = [];

    public bool RequiresAdministrator { get; init; }

    public NavigationItem? Parent { get; internal set; }

    public int Level { get; internal set; }

    [ObservableProperty]
    private bool _isVisible = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowCompactIndicator))]
    private bool _isSelected;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ChevronIconData))]
    [NotifyPropertyChangedFor(nameof(ShowGroupBar))]
    [NotifyPropertyChangedFor(nameof(ShowCompactIndicator))]
    private bool _isExpanded;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowCompactIndicator))]
    private bool _hasSelectedDescendant;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowCompactIndicator))]
    private bool _isSuppressedByExpandedSibling;

    public bool HasChildren => Children.Count > 0;

    public bool HasIcon => !string.IsNullOrWhiteSpace(IconData);

    /// <summary>
    /// Full-height accent bar along the left edge of an expanded parent module (header + all children).
    /// </summary>
    public bool ShowGroupBar => HasChildren && IsExpanded;

    /// <summary>
    /// Short WinUI 3 accent pill shown on leaf top-level items (when no other section is expanded)
    /// or on a collapsed parent that contains the active page.
    /// </summary>
    public bool ShowCompactIndicator =>
        (!HasChildren && IsSelected && !IsSuppressedByExpandedSibling) ||
        (HasChildren && !IsExpanded && HasSelectedDescendant && !IsSuppressedByExpandedSibling);

    public string ChevronIconData => IsExpanded ? AppIcons.ChevronDown : AppIcons.ChevronRight;

    public string BreadcrumbPath
    {
        get
        {
            var segments = new Stack<string>();
            for (var current = this; current is not null; current = current.Parent)
            {
                segments.Push(current.Label);
            }

            return string.Join("  /  ", segments);
        }
    }

    public void AttachHierarchy(NavigationItem? parent = null, int level = 0)
    {
        Parent = parent;
        Level = level;
        foreach (var child in Children)
        {
            child.AttachHierarchy(this, level + 1);
        }
    }

    public IEnumerable<NavigationItem> Flatten()
    {
        yield return this;
        foreach (var child in Children)
        {
            foreach (var descendant in child.Flatten())
            {
                yield return descendant;
            }
        }
    }

    [RelayCommand]
    private void Select() => OnSelected(this);
}
