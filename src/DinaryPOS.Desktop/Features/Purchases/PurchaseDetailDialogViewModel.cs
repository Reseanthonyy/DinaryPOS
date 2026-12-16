using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Application.Features.Purchases.GetPurchaseDetail;
using DinaryPOS.Desktop.Services;

namespace DinaryPOS.Desktop.Features.Purchases;

/// <summary>
/// Reusable purchase detail modal state for Completed Purchases, Purchase Drafts, and Cash Register Cuts.
/// </summary>
public sealed partial class PurchaseDetailDialogViewModel : ObservableObject
{
    private readonly GetPurchaseDetailHandler? _getPurchaseDetail;
    private readonly IToastService? _toast;
    private readonly Action<Guid>? _onEditDraft;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDetailOpen))]
    [NotifyPropertyChangedFor(nameof(CanEditDraft))]
    private PurchaseDetailModalViewModel? _selectedDetail;

    public PurchaseDetailDialogViewModel(
        GetPurchaseDetailHandler? getPurchaseDetail,
        IToastService? toast = null,
        Action<Guid>? onEditDraft = null)
    {
        _getPurchaseDetail = getPurchaseDetail;
        _toast = toast;
        _onEditDraft = onEditDraft;
    }

    public bool IsDetailOpen => SelectedDetail is not null;

    public bool CanEditDraft => _onEditDraft is not null && SelectedDetail?.IsDraft == true;

    public async Task OpenAsync(Guid purchaseId)
    {
        if (_getPurchaseDetail is null)
        {
            _toast?.ShowError("No se encontró el detalle de la compra seleccionada.");
            return;
        }

        var detail = await _getPurchaseDetail.HandleAsync(purchaseId);
        if (detail is null)
        {
            _toast?.ShowError("No se encontró el detalle de la compra seleccionada.");
            return;
        }

        SelectedDetail = new PurchaseDetailModalViewModel(detail);
    }

    [RelayCommand]
    public void CloseDetail() => SelectedDetail = null;

    [RelayCommand]
    private void EditDraft()
    {
        if (SelectedDetail is null || !CanEditDraft)
        {
            return;
        }

        var id = SelectedDetail.Dto.Id;
        SelectedDetail = null;
        _onEditDraft?.Invoke(id);
    }
}
