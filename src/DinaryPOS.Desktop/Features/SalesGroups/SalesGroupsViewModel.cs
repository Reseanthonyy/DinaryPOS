using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Application.Features.SalesGroups.DeleteSalesGroup;
using DinaryPOS.Application.Features.SalesGroups.GetSalesGroups;
using DinaryPOS.Application.Features.SalesGroups.SaveSalesGroup;
using DinaryPOS.Desktop.Common;
using DinaryPOS.Desktop.Services;

namespace DinaryPOS.Desktop.Features.SalesGroups;

public sealed partial class SalesGroupsViewModel : PageViewModelBase
{
    private readonly GetSalesGroupsHandler _getSalesGroups;
    private readonly SaveSalesGroupHandler _saveSalesGroup;
    private readonly DeleteSalesGroupHandler _deleteSalesGroup;
    private readonly IToastService _toast;

    private bool _suppressAutoRefresh;
    private int _loadVersion;
    private CancellationTokenSource? _loadCts;
    private Guid? _editingGroupId;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private bool _isSaving;

    [ObservableProperty]
    private bool _isEditorOpen;

    [ObservableProperty]
    private string _editorTitle = "Nuevo grupo de venta";

    [ObservableProperty]
    private string _editorName = string.Empty;

    [ObservableProperty]
    private string _editorColorHex = "#0EA5E9";

    [ObservableProperty]
    private string _editorDisplayOrderText = "1";

    [ObservableProperty]
    private string? _editorError;

    [ObservableProperty]
    private SalesGroupRowViewModel? _pendingDelete;

    public SalesGroupsViewModel(
        GetSalesGroupsHandler getSalesGroups,
        SaveSalesGroupHandler saveSalesGroup,
        DeleteSalesGroupHandler deleteSalesGroup,
        IToastService toast)
    {
        _getSalesGroups = getSalesGroups;
        _saveSalesGroup = saveSalesGroup;
        _deleteSalesGroup = deleteSalesGroup;
        _toast = toast;
    }

    public override string ModuleKey => "sales-groups";

    public override string Title => "Grupos de Venta";

    public override string Subtitle => string.Empty;

    public override string IconData => AppIcons.SalesGroups;

    public override string StatusLabel => "Activo";

    public ObservableCollection<SalesGroupRowViewModel> SalesGroups { get; } = [];

    public IReadOnlyList<ColorPresetOption> ColorPresets { get; } =
    [
        new("#0EA5E9", "Azul"),
        new("#10B981", "Verde"),
        new("#14B8A6", "Turquesa"),
        new("#F59E0B", "Ámbar"),
        new("#EF4444", "Rojo"),
        new("#8B5CF6", "Morado"),
        new("#EC4899", "Rosa"),
        new("#64748B", "Gris"),
    ];

    public bool HasSalesGroups => SalesGroups.Count > 0;

    public bool IsEmpty => !IsLoading && SalesGroups.Count == 0;

    public string CountSummary => SalesGroups.Count == 1
        ? "1 grupo"
        : $"{SalesGroups.Count} grupos";

    public bool HasEditorError => !string.IsNullOrWhiteSpace(EditorError);

    public bool IsDeleteConfirmOpen => PendingDelete is not null;

    public string DeleteConfirmTitle => PendingDelete is null
        ? string.Empty
        : $"¿Eliminar \"{PendingDelete.Name}\"?";

    public string DeleteConfirmMessage => PendingDelete switch
    {
        null => string.Empty,
        { ProductCount: > 0 } item =>
            $"Este grupo tiene {item.ProductCountText.ToLowerInvariant()} asignados. Los productos no se eliminarán, solo dejarán de aparecer en este grupo en Punto de Venta.",
        _ => "Esta acción eliminará el grupo de venta permanentemente.",
    };

    public override void OnNavigatedTo()
    {
        _ = LoadAsync();
    }

    partial void OnSearchTextChanged(string value)
    {
        if (!_suppressAutoRefresh)
        {
            _ = DebouncedLoadAsync();
        }
    }

    partial void OnIsLoadingChanged(bool value) => OnPropertyChanged(nameof(IsEmpty));

    partial void OnEditorErrorChanged(string? value) => OnPropertyChanged(nameof(HasEditorError));

    partial void OnPendingDeleteChanged(SalesGroupRowViewModel? value)
    {
        OnPropertyChanged(nameof(IsDeleteConfirmOpen));
        OnPropertyChanged(nameof(DeleteConfirmTitle));
        OnPropertyChanged(nameof(DeleteConfirmMessage));
    }

    [RelayCommand]
    private void ClearSearch()
    {
        _suppressAutoRefresh = true;
        SearchText = string.Empty;
        _suppressAutoRefresh = false;
        _ = LoadAsync();
    }

    [RelayCommand]
    private void SelectColor(string hex)
    {
        EditorColorHex = hex;
    }

    [RelayCommand]
    private void NewGroup()
    {
        _editingGroupId = null;
        EditorTitle = "Nuevo grupo de venta";
        EditorName = string.Empty;
        EditorColorHex = "#0EA5E9";
        var nextOrder = SalesGroups.Count == 0 ? 1 : SalesGroups.Max(g => g.DisplayOrder) + 1;
        EditorDisplayOrderText = nextOrder.ToString(CultureInfo.InvariantCulture);
        EditorError = null;
        IsEditorOpen = true;
    }

    private void BeginEdit(SalesGroupRowViewModel row)
    {
        _editingGroupId = row.Id;
        EditorTitle = "Editar grupo de venta";
        EditorName = row.Name;
        EditorColorHex = string.IsNullOrWhiteSpace(row.ColorHex) ? "#0EA5E9" : row.ColorHex;
        EditorDisplayOrderText = row.DisplayOrder.ToString(CultureInfo.InvariantCulture);
        EditorError = null;
        IsEditorOpen = true;
    }

    [RelayCommand]
    private void CancelEditor()
    {
        IsEditorOpen = false;
        EditorError = null;
    }

    [RelayCommand]
    private async Task SaveGroupAsync()
    {
        if (IsSaving)
        {
            return;
        }

        if (!int.TryParse(EditorDisplayOrderText.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var displayOrder) || displayOrder < 0)
        {
            EditorError = "El orden debe ser un número entero mayor o igual a 0.";
            return;
        }

        IsSaving = true;
        EditorError = null;

        try
        {
            var request = new SaveSalesGroupRequest(
                Name: EditorName,
                ColorHex: string.IsNullOrWhiteSpace(EditorColorHex) ? null : EditorColorHex.Trim(),
                DisplayOrder: displayOrder);

            if (_editingGroupId is null)
            {
                var result = await _saveSalesGroup.CreateAsync(request);
                if (result.IsFailure)
                {
                    EditorError = result.Error.Message;
                    return;
                }

                IsEditorOpen = false;
                SetFeedback($"Grupo \"{EditorName.Trim()}\" creado.", isError: false);
            }
            else
            {
                var result = await _saveSalesGroup.UpdateAsync(_editingGroupId.Value, request);
                if (result.IsFailure)
                {
                    EditorError = result.Error.Message;
                    return;
                }

                IsEditorOpen = false;
                SetFeedback($"Grupo \"{EditorName.Trim()}\" actualizado.", isError: false);
            }

            await LoadAsync();
        }
        finally
        {
            IsSaving = false;
        }
    }

    private void RequestDelete(SalesGroupRowViewModel row)
    {
        if (row.IsSystem)
        {
            return;
        }

        PendingDelete = row;
    }

    [RelayCommand]
    private void CancelDelete()
    {
        PendingDelete = null;
    }

    [RelayCommand]
    private async Task ConfirmDeleteAsync()
    {
        var target = PendingDelete;
        if (target is null)
        {
            return;
        }

        PendingDelete = null;

        var result = await _deleteSalesGroup.HandleAsync(target.Id);
        if (result.IsFailure)
        {
            SetFeedback(result.Error.Message, isError: true);
            return;
        }

        SetFeedback($"Grupo \"{target.Name}\" eliminado.", isError: false);
        await LoadAsync();
    }

    private async Task DebouncedLoadAsync()
    {
        var version = ++_loadVersion;
        var token = ReplaceCts(ref _loadCts);
        try
        {
            await Task.Delay(180, token);
            if (version != _loadVersion || token.IsCancellationRequested)
            {
                return;
            }

            await LoadCoreAsync(version, token);
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task LoadAsync()
    {
        var version = ++_loadVersion;
        var token = ReplaceCts(ref _loadCts);
        try
        {
            await LoadCoreAsync(version, token);
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task LoadCoreAsync(int version, CancellationToken cancellationToken)
    {
        IsLoading = true;
        try
        {
            var items = await _getSalesGroups.HandleAsync(new SalesGroupFilter(SearchText), cancellationToken);
            if (version != _loadVersion || cancellationToken.IsCancellationRequested)
            {
                return;
            }

            SalesGroups.Clear();
            foreach (var item in items)
            {
                SalesGroups.Add(new SalesGroupRowViewModel(
                    item,
                    onEdit: BeginEdit,
                    onDelete: RequestDelete));
            }

            OnPropertyChanged(nameof(HasSalesGroups));
            OnPropertyChanged(nameof(IsEmpty));
            OnPropertyChanged(nameof(CountSummary));
        }
        finally
        {
            if (version == _loadVersion)
            {
                IsLoading = false;
            }
        }
    }

    private static CancellationToken ReplaceCts(ref CancellationTokenSource? slot)
    {
        slot?.Cancel();
        slot?.Dispose();
        var next = new CancellationTokenSource();
        slot = next;
        return next.Token;
    }

    private void SetFeedback(string message, bool isError)
    {
        if (isError)
        {
            _toast.ShowError(message);
        }
        else
        {
            _toast.ShowSuccess(message);
        }
    }
}

public sealed class ColorPresetOption
{
    public ColorPresetOption(string hex, string label)
    {
        Hex = hex;
        Label = label;
        Brush = SolidColorBrush.Parse(hex);
    }

    public string Hex { get; }

    public string Label { get; }

    public IBrush Brush { get; }
}

public sealed class SalesGroupRowViewModel
{
    public SalesGroupRowViewModel(
        SalesGroupListItemDto dto,
        Action<SalesGroupRowViewModel> onEdit,
        Action<SalesGroupRowViewModel> onDelete)
    {
        Id = dto.Id;
        Name = dto.Name;
        ColorHex = dto.ColorHex;
        DisplayOrder = dto.DisplayOrder;
        IsSystem = dto.IsSystem;
        ProductCount = dto.ProductCount;
        ColorBrush = ParseBrush(dto.ColorHex);

        EditCommand = new RelayCommand(() => onEdit(this));
        DeleteCommand = new RelayCommand(() => onDelete(this));
    }

    public Guid Id { get; }

    public string Name { get; }

    public string? ColorHex { get; }

    public IBrush ColorBrush { get; }

    public int DisplayOrder { get; }

    public string DisplayOrderText => $"#{DisplayOrder}";

    public bool IsSystem { get; }

    public bool CanDelete => !IsSystem;

    public int ProductCount { get; }

    public string ProductCountText => ProductCount == 1
        ? "1 producto"
        : $"{ProductCount} productos";

    public IRelayCommand EditCommand { get; }

    public IRelayCommand DeleteCommand { get; }

    private static SolidColorBrush ParseBrush(string? hex)
    {
        if (!string.IsNullOrWhiteSpace(hex) && Color.TryParse(hex.Trim(), out var parsed))
        {
            return new SolidColorBrush(parsed);
        }

        return SolidColorBrush.Parse("#0EA5E9");
    }
}
