using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Application.Features.Sales.GetPosCatalog;
using DinaryPOS.Application.Features.Sales.PosCustomers;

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

    public decimal GrossSubtotal => RoundCurrency(Quantity * EffectiveUnitPrice);

    public decimal DiscountAmount => DiscountPercent is > 0m
        ? RoundCurrency(GrossSubtotal * (DiscountPercent.Value / 100m))
        : 0m;

    public decimal Subtotal => RoundCurrency(Math.Max(0m, GrossSubtotal - DiscountAmount));

    public decimal TaxAmount => Product.TaxRate is > 0m
        ? RoundCurrency(Subtotal * (Product.TaxRate.Value / 100m))
        : 0m;

    public bool HasTax => TaxAmount > 0m;

    public string TaxDetailText => $"IVA ${TaxAmount.ToString("N2", CultureInfo.InvariantCulture)}";

    public decimal LineTotal => RoundCurrency(Subtotal + TaxAmount);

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

    [ObservableProperty]
    private bool _isActive;

    [ObservableProperty]
    private decimal _ticketDiscountValue;

    [ObservableProperty]
    private bool _isTicketDiscountPercent;

    [ObservableProperty]
    private decimal _tipAmount;

    [ObservableProperty]
    private decimal _bankCommissionValue;

    [ObservableProperty]
    private bool _isBankCommissionPercent;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCustomer))]
    [NotifyPropertyChangedFor(nameof(CustomerDisplay))]
    private CustomerLookupDto? _assignedCustomer;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotes))]
    private string? _notes;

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

    public string Title => $"Ticket {Number}";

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

    public decimal LinesDiscountTotal => RoundCurrency(Lines.Sum(l => l.DiscountAmount));

    public decimal LinesTotal => RoundCurrency(Subtotal + TaxTotal);

    public decimal TicketDiscountAmount
    {
        get
        {
            if (TicketDiscountValue <= 0m || LinesTotal <= 0m)
            {
                return 0m;
            }

            var raw = IsTicketDiscountPercent
                ? RoundCurrency(LinesTotal * (TicketDiscountValue / 100m))
                : RoundCurrency(TicketDiscountValue);

            return Math.Min(raw, LinesTotal);
        }
    }

    public decimal DiscountTotal => RoundCurrency(LinesDiscountTotal + TicketDiscountAmount);

    public decimal BankCommissionAmount
    {
        get
        {
            if (BankCommissionValue <= 0m)
            {
                return 0m;
            }

            var baseAmount = Math.Max(0m, LinesTotal - TicketDiscountAmount);
            return IsBankCommissionPercent
                ? RoundCurrency(baseAmount * (BankCommissionValue / 100m))
                : RoundCurrency(BankCommissionValue);
        }
    }

    public bool HasTip => TipAmount > 0m;

    public decimal Total => RoundCurrency(Math.Max(0m, LinesTotal - TicketDiscountAmount + TipAmount + BankCommissionAmount));

    public string SubtotalText => $"${Subtotal.ToString("N2", CultureInfo.InvariantCulture)}";

    public string TaxTotalText => $"${TaxTotal.ToString("N2", CultureInfo.InvariantCulture)}";

    public string DiscountTotalText => DiscountTotal > 0m
        ? $"-${DiscountTotal.ToString("N2", CultureInfo.InvariantCulture)}"
        : "$0.00";

    public string TipAmountText => $"${TipAmount.ToString("N2", CultureInfo.InvariantCulture)}";

    public string BankCommissionText => $"${BankCommissionAmount.ToString("N2", CultureInfo.InvariantCulture)}";

    public string TotalText => $"${Total.ToString("N2", CultureInfo.InvariantCulture)}";

    public string TabBadgeText => HasLines ? TotalText : "Vacío";

    partial void OnTicketDiscountValueChanged(decimal value) => NotifyTotalsChanged();

    partial void OnIsTicketDiscountPercentChanged(bool value) => NotifyTotalsChanged();

    partial void OnTipAmountChanged(decimal value) => NotifyTotalsChanged();

    partial void OnBankCommissionValueChanged(decimal value) => NotifyTotalsChanged();

    partial void OnIsBankCommissionPercentChanged(bool value) => NotifyTotalsChanged();

    public void AddOrIncrement(PosProductDto product, decimal quantity)
    {
        var existing = Lines.FirstOrDefault(l => l.ProductId == product.Id && !l.HasCustomPrice && !l.HasLineDiscount);
        if (existing is not null)
        {
            existing.SetQuantity(existing.Quantity + quantity);
            NotifyTotalsChanged();
            return;
        }

        Lines.Add(new PosCartLine(
            product,
            quantity,
            onChanged: _ => NotifyTotalsChanged(),
            onRemove: RemoveLine,
            onEditQuantity: _onEditLineQuantity,
            onEditPrice: _onEditLinePrice));

        NotifyTotalsChanged();
    }

    public void RemoveLine(PosCartLine line)
    {
        if (Lines.Remove(line))
        {
            NotifyTotalsChanged();
        }
    }

    public void Clear()
    {
        Lines.Clear();
        TicketDiscountValue = 0m;
        IsTicketDiscountPercent = false;
        TipAmount = 0m;
        BankCommissionValue = 0m;
        IsBankCommissionPercent = false;
        AssignedCustomer = null;
        Notes = null;
        NotifyTotalsChanged();
    }

    public void NotifyTotalsChanged()
    {
        OnPropertyChanged(nameof(HasLines));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(ItemsCountText));
        OnPropertyChanged(nameof(Subtotal));
        OnPropertyChanged(nameof(TaxTotal));
        OnPropertyChanged(nameof(DiscountTotal));
        OnPropertyChanged(nameof(TicketDiscountAmount));
        OnPropertyChanged(nameof(BankCommissionAmount));
        OnPropertyChanged(nameof(HasTip));
        OnPropertyChanged(nameof(Total));
        OnPropertyChanged(nameof(SubtotalText));
        OnPropertyChanged(nameof(TaxTotalText));
        OnPropertyChanged(nameof(DiscountTotalText));
        OnPropertyChanged(nameof(TipAmountText));
        OnPropertyChanged(nameof(BankCommissionText));
        OnPropertyChanged(nameof(TotalText));
        OnPropertyChanged(nameof(TabBadgeText));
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

public sealed class PosProductCardViewModel
{
    private readonly Action<PosProductDto> _onTap;

    public PosProductCardViewModel(PosProductDto product, Action<PosProductDto> onTap)
    {
        Product = product;
        _onTap = onTap;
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

    public IRelayCommand TapCommand => new RelayCommand(() => _onTap(Product));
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
    private readonly Action<CustomerLookupDto> _onSelect;

    public PosCustomerOptionViewModel(CustomerLookupDto dto, bool isAssigned, Action<CustomerLookupDto> onSelect)
    {
        Dto = dto;
        IsAssigned = isAssigned;
        _onSelect = onSelect;
    }

    public CustomerLookupDto Dto { get; }

    public string Name => Dto.Name;

    public string SecondaryText => Dto.SecondaryText;

    public bool HasSecondaryText => Dto.HasSecondaryText;

    public bool IsAssigned { get; }

    public IRelayCommand SelectCommand => new RelayCommand(() => _onSelect(Dto));
}
