using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Application.Features.Sales.GetPosCatalog;
using DinaryPOS.Application.Features.Sales.PosCustomers;
using DinaryPOS.Domain.Sales;

namespace DinaryPOS.Desktop.Features.Pos;

public sealed partial class PosCartLine : ObservableObject
{
    private readonly Action<PosCartLine> _onChanged;
    private readonly Action<PosCartLine> _onRemove;
    private readonly Action<PosCartLine> _onEditQuantity;
    private readonly Action<PosCartLine> _onEditPrice;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(QuantityText))]
    [NotifyPropertyChangedFor(nameof(EffectiveUnitPrice))]
    [NotifyPropertyChangedFor(nameof(AppliedWholesale))]
    [NotifyPropertyChangedFor(nameof(UnitPriceText))]
    [NotifyPropertyChangedFor(nameof(DiscountAmount))]
    [NotifyPropertyChangedFor(nameof(Subtotal))]
    [NotifyPropertyChangedFor(nameof(TaxAmount))]
    [NotifyPropertyChangedFor(nameof(HasTax))]
    [NotifyPropertyChangedFor(nameof(TaxDetailText))]
    [NotifyPropertyChangedFor(nameof(LineTotal))]
    [NotifyPropertyChangedFor(nameof(LineTotalText))]
    private decimal _quantity;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCustomPrice))]
    [NotifyPropertyChangedFor(nameof(EffectiveUnitPrice))]
    [NotifyPropertyChangedFor(nameof(AppliedWholesale))]
    [NotifyPropertyChangedFor(nameof(UnitPriceText))]
    [NotifyPropertyChangedFor(nameof(DiscountAmount))]
    [NotifyPropertyChangedFor(nameof(Subtotal))]
    [NotifyPropertyChangedFor(nameof(TaxAmount))]
    [NotifyPropertyChangedFor(nameof(TaxDetailText))]
    [NotifyPropertyChangedFor(nameof(LineTotal))]
    [NotifyPropertyChangedFor(nameof(LineTotalText))]
    private decimal? _customUnitPrice;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLineDiscount))]
    [NotifyPropertyChangedFor(nameof(LineDiscountBadgeText))]
    [NotifyPropertyChangedFor(nameof(DiscountAmount))]
    [NotifyPropertyChangedFor(nameof(Subtotal))]
    [NotifyPropertyChangedFor(nameof(TaxAmount))]
    [NotifyPropertyChangedFor(nameof(TaxDetailText))]
    [NotifyPropertyChangedFor(nameof(LineTotal))]
    [NotifyPropertyChangedFor(nameof(LineTotalText))]
    private decimal? _discountPercent;

    public PosCartLine(
        PosProductDto product,
        decimal quantity,
        Action<PosCartLine> onChanged,
        Action<PosCartLine> onRemove,
        Action<PosCartLine> onEditQuantity,
        Action<PosCartLine> onEditPrice)
    {
        Product = product;
        _quantity = Math.Round(quantity, 4, MidpointRounding.AwayFromZero);
        _onChanged = onChanged;
        _onRemove = onRemove;
        _onEditQuantity = onEditQuantity;
        _onEditPrice = onEditPrice;
    }

    public PosProductDto Product { get; }

    public Guid ProductId => Product.Id;

    public string Name => Product.Name;

    public string UnitSymbol => Product.UnitSymbol;

    public bool IsBulkUnit => Product.IsBulkUnit;

    public bool HasCustomPrice => CustomUnitPrice.HasValue;

    public bool HasLineDiscount => DiscountPercent is > 0m;

    public string? LineDiscountBadgeText => DiscountPercent is > 0m
        ? $"-{DiscountPercent.Value.ToString("0.##", CultureInfo.InvariantCulture)}%"
        : null;

    public string QuantityText => $"{Quantity.ToString("0.####", CultureInfo.InvariantCulture)} {UnitSymbol}";

    public bool AppliedWholesale =>
        !CustomUnitPrice.HasValue &&
        Product.WholesaleMinQuantity is > 0m &&
        Product.WholesalePrice.HasValue &&
        Quantity >= Product.WholesaleMinQuantity.Value;

    public decimal EffectiveUnitPrice => CustomUnitPrice
        ?? (AppliedWholesale ? Product.WholesalePrice!.Value : Product.SalePrice);

    public string UnitPriceText => $"${EffectiveUnitPrice.ToString("N2", CultureInfo.InvariantCulture)}";

    private SaleLineAmounts Amounts => SalePricingCalculator.CalculateLine(
        Quantity,
        EffectiveUnitPrice,
        DiscountPercent,
        Product.TaxRate);

    public decimal GrossSubtotal => Amounts.GrossSubtotal;

    public decimal DiscountAmount => Amounts.DiscountAmount;

    public decimal Subtotal => Amounts.Subtotal;

    public decimal TaxAmount => Amounts.TaxAmount;

    public bool HasTax => TaxAmount > 0m;

    public string TaxDetailText => $"IVA ${TaxAmount.ToString("N2", CultureInfo.InvariantCulture)}";

    public decimal LineTotal => Amounts.LineTotal;

    public string LineTotalText => $"${LineTotal.ToString("N2", CultureInfo.InvariantCulture)}";

    partial void OnQuantityChanged(decimal value) => _onChanged(this);

    partial void OnCustomUnitPriceChanged(decimal? value) => _onChanged(this);

    partial void OnDiscountPercentChanged(decimal? value) => _onChanged(this);

    public void SetQuantity(decimal newQuantity)
    {
        if (newQuantity <= 0m)
        {
            _onRemove(this);
            return;
        }

        Quantity = Math.Round(newQuantity, 4, MidpointRounding.AwayFromZero);
    }

    public void SetPriceAdjustment(decimal? customUnitPrice, decimal? discountPercent)
    {
        CustomUnitPrice = customUnitPrice.HasValue ? RoundCurrency(customUnitPrice.Value) : null;
        DiscountPercent = discountPercent is > 0m
            ? Math.Round(discountPercent.Value, 2, MidpointRounding.AwayFromZero)
            : null;
    }

    [RelayCommand]
    private void Increment()
    {
        var step = IsBulkUnit ? 0.5m : 1m;
        SetQuantity(Quantity + step);
    }

    [RelayCommand]
    private void Decrement()
    {
        var step = IsBulkUnit ? 0.5m : 1m;
        var next = Quantity - step;
        if (next <= 0m)
        {
            _onRemove(this);
            return;
        }

        SetQuantity(next);
    }

    [RelayCommand]
    private void EditQuantity() => _onEditQuantity(this);

    [RelayCommand]
    private void EditPrice() => _onEditPrice(this);

    [RelayCommand]
    private void Remove() => _onRemove(this);

    private static decimal RoundCurrency(decimal value)
        => Math.Round(value, 2, MidpointRounding.AwayFromZero);
}

public sealed partial class PosTicketTab : ObservableObject
{
    private readonly Action<PosTicketTab> _onSelect;
    private readonly Action<PosTicketTab> _onClose;
    private readonly Action<PosCartLine> _onEditLineQuantity;
    private readonly Action<PosCartLine> _onEditLinePrice;
    private readonly List<PosCartLine> _recencyHistory = [];

    [ObservableProperty]
    private bool _isActive;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCustomer))]
    [NotifyPropertyChangedFor(nameof(CustomerDisplay))]
    private CustomerLookupDto? _assignedCustomer;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotes))]
    private string? _notes;

    [ObservableProperty]
    private string _receivedCashText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEditingQuotation))]
    [NotifyPropertyChangedFor(nameof(Title))]
    [NotifyPropertyChangedFor(nameof(SaveQuotationButtonText))]
    [NotifyPropertyChangedFor(nameof(EditingQuotationBannerText))]
    private Guid? _quotationId;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title))]
    [NotifyPropertyChangedFor(nameof(EditingQuotationBannerText))]
    private string? _quotationFolioDisplay;

    public PosTicketTab(
        int number,
        Action<PosTicketTab> onSelect,
        Action<PosTicketTab> onClose,
        Action<PosCartLine> onEditLineQuantity,
        Action<PosCartLine> onEditLinePrice)
    {
        Number = number;
        _onSelect = onSelect;
        _onClose = onClose;
        _onEditLineQuantity = onEditLineQuantity;
        _onEditLinePrice = onEditLinePrice;
    }

    public int Number { get; }

    public bool IsEditingQuotation => QuotationId.HasValue;

    public string Title => IsEditingQuotation && !string.IsNullOrWhiteSpace(QuotationFolioDisplay)
        ? $"Cot. {QuotationFolioDisplay}"
        : $"Ticket {Number}";

    public string SaveQuotationButtonText => IsEditingQuotation ? "Guardar cotización" : "Cotizar";

    public string EditingQuotationBannerText => IsEditingQuotation
        ? $"Editando cotización {QuotationFolioDisplay}"
        : string.Empty;

    public ObservableCollection<PosCartLine> Lines { get; } = [];

    public bool HasLines => Lines.Count > 0;

    public bool IsEmpty => Lines.Count == 0;

    public string ItemsCountText => Lines.Count == 1
        ? "1 artículo"
        : $"{Lines.Count} artículos";

    public bool HasCustomer => AssignedCustomer is not null;

    public string CustomerDisplay => AssignedCustomer is null
        ? "Público en general"
        : AssignedCustomer.Name;

    public bool HasNotes => !string.IsNullOrWhiteSpace(Notes);

    public decimal Subtotal => RoundCurrency(Lines.Sum(l => l.Subtotal));

    public decimal TaxTotal => RoundCurrency(Lines.Sum(l => l.TaxAmount));

    public decimal DiscountTotal => RoundCurrency(Lines.Sum(l => l.DiscountAmount));

    public decimal Total => RoundCurrency(Subtotal + TaxTotal);

    public string SubtotalText => $"${Subtotal.ToString("N2", CultureInfo.InvariantCulture)}";

    public string TaxTotalText => $"${TaxTotal.ToString("N2", CultureInfo.InvariantCulture)}";

    public string DiscountTotalText => DiscountTotal > 0m
        ? $"-${DiscountTotal.ToString("N2", CultureInfo.InvariantCulture)}"
        : "$0.00";

    public string TotalText => $"${Total.ToString("N2", CultureInfo.InvariantCulture)}";

    public string TabBadgeText => HasLines ? TotalText : "Vacío";

    public bool HasReceivedCashInput => !string.IsNullOrWhiteSpace(ReceivedCashText);

    public decimal? ParsedReceivedCash => HasReceivedCashInput && TryParseNonNegativeCash(ReceivedCashText, out var parsed)
        ? parsed
        : null;

    public bool ShowLiveChangeBadge => HasLines && ParsedReceivedCash.HasValue && ParsedReceivedCash.Value >= Total;

    public bool ShowLiveMissingBadge => HasLines && ParsedReceivedCash.HasValue && ParsedReceivedCash.Value < Total;

    public bool ShowLiveNeutralChange => !ShowLiveChangeBadge && !ShowLiveMissingBadge;

    public decimal LiveChangeAmount => ShowLiveChangeBadge ? RoundCurrency(ParsedReceivedCash!.Value - Total) : 0m;

    public decimal LiveMissingAmount => ShowLiveMissingBadge ? RoundCurrency(Total - ParsedReceivedCash!.Value) : 0m;

    public string LiveChangeText => $"Cambio: ${LiveChangeAmount.ToString("N2", CultureInfo.InvariantCulture)}";

    public string LiveMissingText => $"Faltan: ${LiveMissingAmount.ToString("N2", CultureInfo.InvariantCulture)}";

    public PosCartLine? LastAddedLine => _recencyHistory.Count > 0 ? _recencyHistory[^1] : null;

    public bool HasLastAddedLine => LastAddedLine is not null;

    public void AddOrIncrement(PosProductDto product, decimal quantity)
    {
        var existing = Lines.FirstOrDefault(l => l.ProductId == product.Id);
        if (existing is not null)
        {
            existing.SetQuantity(existing.Quantity + quantity);
            MarkAsMostRecent(existing);
            NotifyTotalsChanged();
            return;
        }

        var newLine = new PosCartLine(
            product,
            quantity,
            onChanged: _ => NotifyTotalsChanged(),
            onRemove: RemoveLine,
            onEditQuantity: _onEditLineQuantity,
            onEditPrice: _onEditLinePrice);

        Lines.Add(newLine);
        MarkAsMostRecent(newLine);
        NotifyTotalsChanged();
    }

    public void RemoveLine(PosCartLine line)
    {
        if (Lines.Remove(line))
        {
            _recencyHistory.Remove(line);
            if (Lines.Count == 0)
            {
                ReceivedCashText = string.Empty;
            }

            NotifyTotalsChanged();
        }
    }

    public void Clear()
    {
        Lines.Clear();
        _recencyHistory.Clear();
        AssignedCustomer = null;
        Notes = null;
        ReceivedCashText = string.Empty;
        ClearQuotationLink();
        NotifyTotalsChanged();
    }

    public void AttachQuotation(Guid quotationId, string folioDisplay)
    {
        QuotationId = quotationId;
        QuotationFolioDisplay = folioDisplay;
    }

    public void ClearQuotationLink()
    {
        QuotationId = null;
        QuotationFolioDisplay = null;
    }

    public void LoadQuotationLine(
        PosProductDto product,
        decimal quantity,
        decimal? customUnitPrice,
        decimal? discountPercent)
    {
        var line = new PosCartLine(
            product,
            quantity,
            onChanged: _ => NotifyTotalsChanged(),
            onRemove: RemoveLine,
            onEditQuantity: _onEditLineQuantity,
            onEditPrice: _onEditLinePrice);

        line.SetPriceAdjustment(customUnitPrice, discountPercent);
        Lines.Add(line);
        MarkAsMostRecent(line);
        NotifyTotalsChanged();
    }

    public bool IncrementLastAddedLine()
    {
        if (LastAddedLine is null)
        {
            return false;
        }

        LastAddedLine.IncrementCommand.Execute(null);
        return true;
    }

    public bool DecrementLastAddedLine()
    {
        if (LastAddedLine is null)
        {
            return false;
        }

        LastAddedLine.DecrementCommand.Execute(null);
        return true;
    }

    private void MarkAsMostRecent(PosCartLine line)
    {
        _recencyHistory.Remove(line);
        _recencyHistory.Add(line);
    }

    public void NotifyTotalsChanged()
    {
        OnPropertyChanged(nameof(HasLines));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(ItemsCountText));
        OnPropertyChanged(nameof(Subtotal));
        OnPropertyChanged(nameof(TaxTotal));
        OnPropertyChanged(nameof(DiscountTotal));
        OnPropertyChanged(nameof(Total));
        OnPropertyChanged(nameof(SubtotalText));
        OnPropertyChanged(nameof(TaxTotalText));
        OnPropertyChanged(nameof(DiscountTotalText));
        OnPropertyChanged(nameof(TotalText));
        OnPropertyChanged(nameof(TabBadgeText));
        NotifyReceivedCashChanged();
    }

    partial void OnReceivedCashTextChanged(string value) => NotifyReceivedCashChanged();

    private void NotifyReceivedCashChanged()
    {
        OnPropertyChanged(nameof(HasReceivedCashInput));
        OnPropertyChanged(nameof(ParsedReceivedCash));
        OnPropertyChanged(nameof(ShowLiveChangeBadge));
        OnPropertyChanged(nameof(ShowLiveMissingBadge));
        OnPropertyChanged(nameof(ShowLiveNeutralChange));
        OnPropertyChanged(nameof(LiveChangeAmount));
        OnPropertyChanged(nameof(LiveMissingAmount));
        OnPropertyChanged(nameof(LiveChangeText));
        OnPropertyChanged(nameof(LiveMissingText));
    }

    private static bool TryParseNonNegativeCash(string? raw, out decimal value)
    {
        var trimmed = (raw ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            value = 0m;
            return false;
        }

        if ((decimal.TryParse(trimmed, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed) ||
             decimal.TryParse(trimmed, NumberStyles.Number, CultureInfo.CurrentCulture, out parsed)) &&
            parsed >= 0m)
        {
            value = RoundCurrency(parsed);
            return true;
        }

        value = 0m;
        return false;
    }

    [RelayCommand]
    private void Select() => _onSelect(this);

    [RelayCommand]
    private void Close() => _onClose(this);

    private static decimal RoundCurrency(decimal value)
        => Math.Round(value, 2, MidpointRounding.AwayFromZero);
}

public sealed class PosSessionState
{
    private int _nextTicketNumber = 1;

    public ObservableCollection<PosTicketTab> Tickets { get; } = [];

    public PosTicketTab? ActiveTicket { get; set; }

    public int TakeNextTicketNumber() => _nextTicketNumber++;
}

public sealed partial class PosProductCardViewModel : ObservableObject
{
    [ObservableProperty]
    private bool _isHighlighted;

    public PosProductCardViewModel(PosProductDto product, Action<PosProductDto> onTap)
    {
        Product = product;
        TapCommand = new RelayCommand(() => onTap(Product));
    }

    public PosProductDto Product { get; }

    public string Name => Product.Name;

    public string? Barcode => Product.Barcode;

    public bool HasBarcode => !string.IsNullOrWhiteSpace(Product.Barcode);

    public string Initial => string.IsNullOrWhiteSpace(Product.Name)
        ? "?"
        : Product.Name.Trim()[0].ToString().ToUpperInvariant();

    public string? ImageAbsolutePath => Product.ImageAbsolutePath;

    public bool HasImage => !string.IsNullOrWhiteSpace(Product.ImageAbsolutePath);

    public bool ShowFallbackInitial => !HasImage;

    public string PriceText => $"${Product.SalePrice.ToString("N2", CultureInfo.InvariantCulture)}";

    public string UnitBadgeText => Product.IsBulkUnit ? $"/{Product.UnitSymbol}" : Product.UnitSymbol;

    public IRelayCommand TapCommand { get; }
}

public sealed partial class PosGroupFilterChip : ObservableObject
{
    private readonly Action<PosGroupFilterChip> _onSelect;

    [ObservableProperty]
    private bool _isSelected;

    public PosGroupFilterChip(Guid groupId, string name, Action<PosGroupFilterChip> onSelect)
    {
        GroupId = groupId;
        Name = name;
        _onSelect = onSelect;
    }

    public Guid GroupId { get; }

    public string Name { get; }

    [RelayCommand]
    private void Select() => _onSelect(this);
}

public sealed class PosCustomerOptionViewModel
{
    public PosCustomerOptionViewModel(CustomerLookupDto dto, bool isAssigned, Action<CustomerLookupDto> onSelect)
    {
        Dto = dto;
        IsAssigned = isAssigned;
        SelectCommand = new RelayCommand(() => onSelect(Dto));
    }

    public CustomerLookupDto Dto { get; }

    public string Name => Dto.Name;

    public string SecondaryText => Dto.SecondaryText;

    public bool HasSecondaryText => Dto.HasSecondaryText;

    public bool IsAssigned { get; }

    public IRelayCommand SelectCommand { get; }
}
