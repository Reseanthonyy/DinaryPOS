using DinaryPOS.Domain.Common;

namespace DinaryPOS.Domain.Inventory;

public sealed class Product : AuditableEntity
{
    private readonly List<SalesGroupProduct> _salesGroupLinks = [];

    private Product()
    {
    }

    public string Name { get; private set; } = string.Empty;

    public string? Description { get; private set; }

    /// <summary>
    /// Open text indicating where the product is physically located (e.g., aisle, shelf, rack).
    /// </summary>
    public string? LocationReference { get; private set; }

    public string? Barcode { get; private set; }

    /// <summary>
    /// Current stock on hand. Allows fractional (decimal) quantities and negative stock.
    /// </summary>
    public decimal CurrentStock { get; private set; }

    public decimal? MinStock { get; private set; }

    public decimal? MaxStock { get; private set; }

    public Guid UnitOfMeasureId { get; private set; }

    public UnitOfMeasure UnitOfMeasure { get; private set; } = null!;

    public Guid? CategoryId { get; private set; }

    public Category? Category { get; private set; }

    public Guid? SupplierId { get; private set; }

    public Supplier? Supplier { get; private set; }

    public decimal? PurchasePrice { get; private set; }

    public decimal SalePrice { get; private set; }

    public decimal? WholesaleMinQuantity { get; private set; }

    public decimal? WholesalePrice { get; private set; }

    /// <summary>
    /// Optional VAT/IVA percentage added on top of sale price (e.g. 16 means +16%).
    /// Null means tax is disabled.
    /// </summary>
    public decimal? TaxRate { get; private set; }

    /// <summary>
    /// Relative path to the locally managed product image inside the application's data folder.
    /// </summary>
    public string? ImagePath { get; private set; }

    public IReadOnlyCollection<SalesGroupProduct> SalesGroupLinks => _salesGroupLinks.AsReadOnly();

    public bool HasTax => TaxRate is > 0m;

    public bool HasWholesale => WholesaleMinQuantity is > 0m && WholesalePrice.HasValue;

    public bool IsLowStock => MinStock.HasValue && CurrentStock <= MinStock.Value;

    public decimal SalePriceWithTax => RoundCurrency(SalePrice + CalculateTaxAmount(SalePrice));

    public decimal GetEffectiveUnitPrice(decimal quantity)
    {
        if (HasWholesale && quantity >= WholesaleMinQuantity!.Value)
        {
            return WholesalePrice!.Value;
        }

        return SalePrice;
    }

    public decimal CalculateTaxAmount(decimal netAmount)
    {
        if (!HasTax || netAmount <= 0m)
        {
            return 0m;
        }

        return RoundCurrency(netAmount * (TaxRate!.Value / 100m));
    }

    public static Result<Product> Create(ProductData data, DateTimeOffset utcNow)
    {
        var validation = Validate(data);
        if (validation.IsFailure)
        {
            return Result.Failure<Product>(validation.Error);
        }

        var product = new Product
        {
            CreatedAtUtc = utcNow,
            UpdatedAtUtc = utcNow,
        };

        product.ApplyData(data);
        return Result.Success(product);
    }

    public Result Update(ProductData data, DateTimeOffset utcNow)
    {
        var validation = Validate(data);
        if (validation.IsFailure)
        {
            return validation;
        }

        ApplyData(data);
        MarkUpdated(utcNow);
        return Result.Success();
    }

    public void SetStock(decimal newStock, DateTimeOffset utcNow)
    {
        CurrentStock = newStock;
        MarkUpdated(utcNow);
    }

    public void AdjustStockBy(decimal delta, DateTimeOffset utcNow)
    {
        CurrentStock += delta;
        MarkUpdated(utcNow);
    }

    public Result ApplyPurchaseReceipt(
        decimal receivedQuantity,
        decimal newPurchasePrice,
        decimal newSalePrice,
        DateTimeOffset utcNow)
    {
        if (receivedQuantity <= 0m)
        {
            return Result.Failure(
                DomainError.Validation(
                    "Product.InvalidPurchaseQuantity",
                    "La cantidad recibida en la compra debe ser mayor a cero."));
        }

        if (newPurchasePrice < 0m)
        {
            return Result.Failure(
                DomainError.Validation(
                    "Product.InvalidPurchasePrice",
                    "El precio de compra no puede ser negativo."));
        }

        if (newSalePrice < 0m)
        {
            return Result.Failure(
                DomainError.Validation(
                    "Product.InvalidSalePrice",
                    "El precio de venta no puede ser negativo."));
        }

        CurrentStock = Math.Round(CurrentStock + receivedQuantity, 4, MidpointRounding.AwayFromZero);
        PurchasePrice = RoundCurrency(newPurchasePrice);
        SalePrice = RoundCurrency(newSalePrice);
        MarkUpdated(utcNow);
        return Result.Success();
    }

    public void SetImagePath(string? relativeImagePath, DateTimeOffset utcNow)
    {
        ImagePath = NormalizeOptional(relativeImagePath);
        MarkUpdated(utcNow);
    }

    public void SetSalesGroups(IEnumerable<Guid> salesGroupIds, DateTimeOffset utcNow)
    {
        var distinctIds = salesGroupIds.Distinct().ToList();
        _salesGroupLinks.RemoveAll(link => !distinctIds.Contains(link.SalesGroupId));

        var existingIds = _salesGroupLinks.Select(link => link.SalesGroupId).ToHashSet();
        var nextOrder = _salesGroupLinks.Count;

        foreach (var groupId in distinctIds)
        {
            if (!existingIds.Contains(groupId))
            {
                _salesGroupLinks.Add(new SalesGroupProduct
                {
                    ProductId = Id,
                    SalesGroupId = groupId,
                    DisplayOrder = nextOrder++,
                });
            }
        }

        MarkUpdated(utcNow);
    }

    private void ApplyData(ProductData data)
    {
        Name = data.Name.Trim();
        Description = NormalizeOptional(data.Description);
        LocationReference = NormalizeOptional(data.LocationReference);
        Barcode = NormalizeOptional(data.Barcode);
        CurrentStock = data.CurrentStock;
        MinStock = data.MinStock;
        MaxStock = data.MaxStock;
        UnitOfMeasureId = data.UnitOfMeasureId;
        CategoryId = data.CategoryId;
        SupplierId = data.SupplierId;
        PurchasePrice = data.PurchasePrice.HasValue ? RoundCurrency(data.PurchasePrice.Value) : null;
        SalePrice = RoundCurrency(data.SalePrice);
        WholesaleMinQuantity = data.WholesaleMinQuantity;
        WholesalePrice = data.WholesalePrice.HasValue ? RoundCurrency(data.WholesalePrice.Value) : null;
        TaxRate = data.TaxRate is > 0m ? Math.Round(data.TaxRate.Value, 2, MidpointRounding.AwayFromZero) : null;
        ImagePath = NormalizeOptional(data.ImagePath);
    }

    private static Result Validate(ProductData data)
    {
        if (string.IsNullOrWhiteSpace(data.Name))
        {
            return Result.Failure(
                DomainError.Validation("Product.EmptyName", "El nombre del producto es obligatorio."));
        }

        if (data.Name.Trim().Length > 200)
        {
            return Result.Failure(
                DomainError.Validation("Product.NameTooLong", "El nombre del producto no puede exceder 200 caracteres."));
        }

        if (data.UnitOfMeasureId == Guid.Empty)
        {
            return Result.Failure(
                DomainError.Validation("Product.MissingUnit", "Debe seleccionarse una unidad de medida."));
        }

        if (data.SalePrice < 0m)
        {
            return Result.Failure(
                DomainError.Validation("Product.InvalidSalePrice", "El precio de venta no puede ser negativo."));
        }

        if (data.PurchasePrice is < 0m)
        {
            return Result.Failure(
                DomainError.Validation("Product.InvalidPurchasePrice", "El precio de compra no puede ser negativo."));
        }

        if (data.MinStock is < 0m)
        {
            return Result.Failure(
                DomainError.Validation("Product.InvalidMinStock", "El stock mínimo no puede ser negativo."));
        }

        if (data.MaxStock is < 0m)
        {
            return Result.Failure(
                DomainError.Validation("Product.InvalidMaxStock", "El stock máximo no puede ser negativo."));
        }

        if (data.MinStock.HasValue && data.MaxStock.HasValue && data.MaxStock.Value < data.MinStock.Value)
        {
            return Result.Failure(
                DomainError.Validation("Product.MaxBelowMin", "El stock máximo no puede ser menor que el stock mínimo."));
        }

        var hasWholesaleQty = data.WholesaleMinQuantity.HasValue;
        var hasWholesalePrice = data.WholesalePrice.HasValue;
        if (hasWholesaleQty != hasWholesalePrice)
        {
            return Result.Failure(
                DomainError.Validation(
                    "Product.IncompleteWholesale",
                    "Para configurar mayoreo debes capturar tanto la cantidad mínima como el precio de mayoreo."));
        }

        if (data.WholesaleMinQuantity is <= 0m)
        {
            return Result.Failure(
                DomainError.Validation(
                    "Product.InvalidWholesaleQuantity",
                    "La cantidad mínima de mayoreo debe ser mayor a cero."));
        }

        if (data.WholesalePrice is < 0m)
        {
            return Result.Failure(
                DomainError.Validation(
                    "Product.InvalidWholesalePrice",
                    "El precio de mayoreo no puede ser negativo."));
        }

        if (data.TaxRate is < 0m or > 100m)
        {
            return Result.Failure(
                DomainError.Validation(
                    "Product.InvalidTaxRate",
                    "El porcentaje de IVA debe estar entre 0 y 100."));
        }

        return Result.Success();
    }

    private static decimal RoundCurrency(decimal value)
        => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    private static string? NormalizeOptional(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public sealed record ProductData(
    string Name,
    string? Description,
    string? LocationReference,
    string? Barcode,
    decimal CurrentStock,
    decimal? MinStock,
    decimal? MaxStock,
    Guid UnitOfMeasureId,
    Guid? CategoryId,
    Guid? SupplierId,
    decimal? PurchasePrice,
    decimal SalePrice,
    decimal? WholesaleMinQuantity,
    decimal? WholesalePrice,
    decimal? TaxRate,
    string? ImagePath);
