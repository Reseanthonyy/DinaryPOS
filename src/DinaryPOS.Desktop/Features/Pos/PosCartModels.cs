using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Application.Features.Sales.GetPosCatalog;

namespace DinaryPOS.Desktop.Features.Pos;

public sealed partial class PosCartLine : ObservableObject
{
    private readonly Action<PosCartLine> _onChanged;
    private readonly Action<PosCartLine> _onRemove;
    private readonly Action<PosCartLine> _onEditQuantity;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(QuantityText))]
    [NotifyPropertyChangedFor(nameof(EffectiveUnitPrice))]
    [NotifyPropertyChangedFor(nameof(AppliedWholesale))]
    [NotifyPropertyChangedFor(nameof(UnitPriceText))]
    [NotifyPropertyChangedFor(nameof(Subtotal))]
    [NotifyPropertyChangedFor(nameof(TaxAmount))]
    [NotifyPropertyChangedFor(nameof(LineTotal))]
    [NotifyPropertyChangedFor(nameof(LineTotalText))]
    private decimal _quantity;

    public PosCartLine(
        PosProductDto product,
        decimal quantity,
        Action<PosCartLine> onChanged,
        Action<PosCartLine> onRemove,
        Action<PosCartLine> onEditQuantity)
    {
        Product = product;
        _quantity = Math.Round(quantity, 4, MidpointRounding.AwayFromZero);
        _onChanged = onChanged;
        _onRemove = onRemove;
        _onEditQuantity = onEditQuantity;
    }

    public PosProductDto Product { get; }

    public Guid ProductId => Product.Id;

    public string Name => Product.Name;

    public string UnitSymbol => Product.UnitSymbol;

    public bool IsBulkUnit => Product.IsBulkUnit;

    public string QuantityText => $"{Quantity.ToString("0.####", CultureInfo.InvariantCulture)} {UnitSymbol}";

    public bool AppliedWholesale =>
        Product.WholesaleMinQuantity is > 0m &&
        Product.WholesalePrice.HasValue &&
        Quantity >= Product.WholesaleMinQuantity.Value;

    public decimal EffectiveUnitPrice => AppliedWholesale
        ? Product.WholesalePrice!.Value
        : Product.SalePrice;

    public string UnitPriceText => $"${EffectiveUnitPrice.ToString("N2", CultureInfo.InvariantCulture)}";

    public decimal Subtotal => RoundCurrency(Quantity * EffectiveUnitPrice);

    public decimal TaxAmount => Product.TaxRate is > 0m
        ? RoundCurrency(Subtotal * (Product.TaxRate.Value / 100m))
        : 0m;

    public decimal LineTotal => RoundCurrency(Subtotal + TaxAmount);

    public string LineTotalText => $"${LineTotal.ToString("N2", CultureInfo.InvariantCulture)}";

    partial void OnQuantityChanged(decimal value) => _onChanged(this);

    public void SetQuantity(decimal newQuantity)
    {
        if (newQuantity <= 0m)
        {
            _onRemove(this);
            return;
        }

        Quantity = Math.Round(newQuantity, 4, MidpointRounding.AwayFromZero);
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
    private void Remove() => _onRemove(this);

    private static decimal RoundCurrency(decimal value)
        => Math.Round(value, 2, MidpointRounding.AwayFromZero);
}

public sealed partial class PosTicketTab : ObservableObject
{
    private readonly Action<PosTicketTab> _onSelect;
    private readonly Action<PosTicketTab> _onClose;
    private readonly Action<PosCartLine> _onEditLineQuantity;

    [ObservableProperty]
    private bool _isActive;

    public PosTicketTab(
        int number,
        Action<PosTicketTab> onSelect,
        Action<PosTicketTab> onClose,
        Action<PosCartLine> onEditLineQuantity)
    {
        Number = number;
        _onSelect = onSelect;
        _onClose = onClose;
        _onEditLineQuantity = onEditLineQuantity;
    }

    public int Number { get; }

    public string Title => $"Ticket {Number}";

    public ObservableCollection<PosCartLine> Lines { get; } = [];

    public bool HasLines => Lines.Count > 0;

    public bool IsEmpty => Lines.Count == 0;

    public int LineCount => Lines.Count;

    public string ItemsCountText => Lines.Count == 1
        ? "1 artículo"
        : $"{Lines.Count} artículos";

    public decimal Subtotal => RoundCurrency(Lines.Sum(l => l.Subtotal));

    public decimal TaxTotal => RoundCurrency(Lines.Sum(l => l.TaxAmount));

    public decimal Total => RoundCurrency(Lines.Sum(l => l.LineTotal));

    public bool HasTax => TaxTotal > 0m;

    public string SubtotalText => $"${Subtotal.ToString("N2", CultureInfo.InvariantCulture)}";

    public string TaxTotalText => $"${TaxTotal.ToString("N2", CultureInfo.InvariantCulture)}";

    public string TotalText => $"${Total.ToString("N2", CultureInfo.InvariantCulture)}";

    public string TabBadgeText => HasLines ? TotalText : "Vacío";

    public void AddOrIncrement(PosProductDto product, decimal quantity)
    {
        var existing = Lines.FirstOrDefault(l => l.ProductId == product.Id);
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
            onEditQuantity: _onEditLineQuantity));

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
        NotifyTotalsChanged();
    }

    public void NotifyTotalsChanged()
    {
        OnPropertyChanged(nameof(HasLines));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(LineCount));
        OnPropertyChanged(nameof(ItemsCountText));
        OnPropertyChanged(nameof(Subtotal));
        OnPropertyChanged(nameof(TaxTotal));
        OnPropertyChanged(nameof(Total));
        OnPropertyChanged(nameof(HasTax));
        OnPropertyChanged(nameof(SubtotalText));
        OnPropertyChanged(nameof(TaxTotalText));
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

/// <summary>
/// Singleton session state keeping open POS ticket tabs alive while navigating to other modules.
/// </summary>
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

    public string Initial => string.IsNullOrWhiteSpace(Product.Name)
        ? "?"
        : Product.Name.Trim()[0].ToString().ToUpperInvariant();

    public string? ImageAbsolutePath => Product.ImageAbsolutePath;

    public bool HasImage => !string.IsNullOrWhiteSpace(Product.ImageAbsolutePath);

    public bool ShowFallbackInitial => !HasImage;

    public string PriceText => $"${Product.SalePrice.ToString("N2", CultureInfo.InvariantCulture)}";

    public string UnitBadgeText => Product.IsBulkUnit ? $"/{Product.UnitSymbol}" : Product.UnitSymbol;

    public bool IsBulkUnit => Product.IsBulkUnit;

    public IRelayCommand TapCommand => new RelayCommand(() => _onTap(Product));
}

public sealed partial class PosGroupFilterChip : ObservableObject
{
    private readonly Action<PosGroupFilterChip> _onSelect;

    [ObservableProperty]
    private bool _isSelected;

    public PosGroupFilterChip(Guid? groupId, string name, Action<PosGroupFilterChip> onSelect)
    {
        GroupId = groupId;
        Name = name;
        _onSelect = onSelect;
    }

    public Guid? GroupId { get; }

    public string Name { get; }

    [RelayCommand]
    private void Select() => _onSelect(this);
}
