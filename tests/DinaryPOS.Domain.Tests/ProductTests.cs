using DinaryPOS.Domain.Inventory;
using Xunit;

namespace DinaryPOS.Domain.Tests;

public sealed class ProductTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 22, 18, 0, 0, TimeSpan.Zero);
    private static readonly Guid DefaultUnitId = Guid.CreateVersion7();

    private static ProductData MakeValidData(
        string name = "Producto prueba",
        string? description = null,
        string? locationReference = null,
        string? barcode = null,
        decimal currentStock = 10m,
        decimal? minStock = null,
        decimal? maxStock = null,
        Guid? unitId = null,
        decimal? purchasePrice = null,
        decimal salePrice = 20m,
        decimal? wholesaleMinQuantity = null,
        decimal? wholesalePrice = null,
        decimal? taxRate = null,
        string? imagePath = null)
        => new(
            Name: name,
            Description: description,
            LocationReference: locationReference,
            Barcode: barcode,
            CurrentStock: currentStock,
            MinStock: minStock,
            MaxStock: maxStock,
            UnitOfMeasureId: unitId ?? DefaultUnitId,
            CategoryId: null,
            SupplierId: null,
            PurchasePrice: purchasePrice,
            SalePrice: salePrice,
            WholesaleMinQuantity: wholesaleMinQuantity,
            WholesalePrice: wholesalePrice,
            TaxRate: taxRate,
            ImagePath: imagePath);

    [Fact]
    public void Create_WithValidData_ShouldSupportFractionalAndNegativeStockAndOptionalIva()
    {
        var data = MakeValidData(
            name: "  Azúcar estándar  ",
            description: "Venta a granel",
            locationReference: "Pasillo 1, Costal A",
            barcode: "7500001112223",
            currentStock: -1.25m,
            minStock: 5m,
            maxStock: 50m,
            purchasePrice: 18.50m,
            salePrice: 25.00m,
            wholesaleMinQuantity: 6m,
            wholesalePrice: 21.50m,
            taxRate: null);

        var result = Product.Create(data, Now);

        Assert.True(result.IsSuccess);
        var product = result.Value;
        Assert.Equal("Azúcar estándar", product.Name);
        Assert.Equal("Pasillo 1, Costal A", product.LocationReference);
        Assert.Equal(-1.25m, product.CurrentStock);
        Assert.True(product.IsLowStock);
        Assert.False(product.HasTax);
        Assert.Equal(25.00m, product.SalePriceWithTax);
        Assert.Equal(25.00m, product.GetEffectiveUnitPrice(5.5m));
        Assert.Equal(21.50m, product.GetEffectiveUnitPrice(6m));
        Assert.Equal(21.50m, product.GetEffectiveUnitPrice(10.25m));
    }

    [Fact]
    public void TaxRate_WhenEnabled_ShouldAddPercentageOnTopOfPrice()
    {
        var product = Product.Create(MakeValidData(
            name: "Refresco 600ml",
            locationReference: "Refrigerador 2",
            purchasePrice: 12m,
            salePrice: 20m,
            taxRate: 16m), Now).Value;

        Assert.True(product.HasTax);
        Assert.Equal(3.20m, product.CalculateTaxAmount(20m));
        Assert.Equal(23.20m, product.SalePriceWithTax);
    }

    [Fact]
    public void TaxRate_WhenZero_ShouldBeTreatedAsDisabled()
    {
        var product = Product.Create(MakeValidData(salePrice: 15m, taxRate: 0m), Now).Value;

        Assert.Null(product.TaxRate);
        Assert.False(product.HasTax);
        Assert.Equal(0m, product.CalculateTaxAmount(15m));
        Assert.Equal(15m, product.SalePriceWithTax);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WithEmptyName_ShouldFailValidation(string invalidName)
    {
        var result = Product.Create(MakeValidData(name: invalidName), Now);

        Assert.True(result.IsFailure);
        Assert.Equal("Product.EmptyName", result.Error.Code);
    }

    [Fact]
    public void Create_WithNameExceeding200Chars_ShouldFailValidation()
    {
        var result = Product.Create(MakeValidData(name: new string('A', 201)), Now);

        Assert.True(result.IsFailure);
        Assert.Equal("Product.NameTooLong", result.Error.Code);
    }

    [Fact]
    public void Create_WithEmptyUnitOfMeasure_ShouldFailValidation()
    {
        var result = Product.Create(MakeValidData(unitId: Guid.Empty), Now);

        Assert.True(result.IsFailure);
        Assert.Equal("Product.MissingUnit", result.Error.Code);
    }

    [Theory]
    [InlineData(-0.01, null, null, null, null, "Product.InvalidSalePrice")]
    [InlineData(10, -1.0, null, null, null, "Product.InvalidPurchasePrice")]
    [InlineData(10, null, -0.5, null, null, "Product.InvalidMinStock")]
    [InlineData(10, null, null, -1.0, null, "Product.InvalidMaxStock")]
    [InlineData(10, null, null, null, -0.1, "Product.InvalidTaxRate")]
    [InlineData(10, null, null, null, 100.01, "Product.InvalidTaxRate")]
    public void Create_WithNegativeValuesOrInvalidTaxRate_ShouldFailValidation(
        decimal salePrice,
        double? purchasePrice,
        double? minStock,
        double? maxStock,
        double? taxRate,
        string expectedErrorCode)
    {
        var data = MakeValidData(
            salePrice: salePrice,
            purchasePrice: purchasePrice.HasValue ? (decimal)purchasePrice.Value : null,
            minStock: minStock.HasValue ? (decimal)minStock.Value : null,
            maxStock: maxStock.HasValue ? (decimal)maxStock.Value : null,
            taxRate: taxRate.HasValue ? (decimal)taxRate.Value : null);

        var result = Product.Create(data, Now);

        Assert.True(result.IsFailure);
        Assert.Equal(expectedErrorCode, result.Error.Code);
    }

    [Fact]
    public void Create_WithPartialOrInvalidWholesale_ShouldFailValidation()
    {
        var onlyQty = Product.Create(MakeValidData(wholesaleMinQuantity: 6m, wholesalePrice: null), Now);
        var onlyPrice = Product.Create(MakeValidData(wholesaleMinQuantity: null, wholesalePrice: 12m), Now);
        var zeroQty = Product.Create(MakeValidData(wholesaleMinQuantity: 0m, wholesalePrice: 12m), Now);
        var negativePrice = Product.Create(MakeValidData(wholesaleMinQuantity: 5m, wholesalePrice: -1m), Now);

        Assert.Equal("Product.IncompleteWholesale", onlyQty.Error.Code);
        Assert.Equal("Product.IncompleteWholesale", onlyPrice.Error.Code);
        Assert.Equal("Product.InvalidWholesaleQuantity", zeroQty.Error.Code);
        Assert.Equal("Product.InvalidWholesalePrice", negativePrice.Error.Code);
    }

    [Fact]
    public void Create_WithMaxStockBelowMinStock_ShouldFailValidation()
    {
        var result = Product.Create(MakeValidData(name: "Pan dulce", minStock: 20m, maxStock: 10m), Now);

        Assert.True(result.IsFailure);
        Assert.Equal("Product.MaxBelowMin", result.Error.Code);
    }

    [Fact]
    public void Create_WithEqualMinAndMaxStockAndZeroSalePrice_ShouldSucceedAndRoundCurrency()
    {
        var result = Product.Create(MakeValidData(
            name: "Bolsa ecológica",
            currentStock: 10m,
            minStock: 10m,
            maxStock: 10m,
            purchasePrice: 0.125m,
            salePrice: 0m,
            barcode: "   "), Now);

        Assert.True(result.IsSuccess);
        var product = result.Value;
        Assert.Null(product.Barcode);
        Assert.Equal(0.13m, product.PurchasePrice);
        Assert.Equal(0m, product.SalePrice);
        Assert.True(product.IsLowStock);
    }

    [Fact]
    public void AdjustStockAndLowStockBoundary_ShouldReflectExactThresholdAndAllowNegative()
    {
        var product = Product.Create(MakeValidData(currentStock: 6m, minStock: 5m), Now).Value;
        Assert.False(product.IsLowStock);

        product.AdjustStockBy(-1m, Now.AddMinutes(1));
        Assert.Equal(5m, product.CurrentStock);
        Assert.True(product.IsLowStock);

        product.AdjustStockBy(-7.5m, Now.AddMinutes(2));
        Assert.Equal(-2.5m, product.CurrentStock);
        Assert.True(product.IsLowStock);

        product.SetStock(12m, Now.AddMinutes(3));
        Assert.Equal(12m, product.CurrentStock);
        Assert.False(product.IsLowStock);
    }

    [Fact]
    public void Update_WhenInvalid_ShouldFailWithoutMutatingExistingProduct()
    {
        var product = Product.Create(MakeValidData(
            name: "Galletas",
            barcode: "750111",
            salePrice: 18m), Now).Value;

        var badUpdate = product.Update(MakeValidData(name: "Galletas", salePrice: -5m), Now.AddMinutes(5));

        Assert.True(badUpdate.IsFailure);
        Assert.Equal("Product.InvalidSalePrice", badUpdate.Error.Code);
        Assert.Equal(18m, product.SalePrice);
        Assert.Equal("750111", product.Barcode);
        Assert.Equal(Now, product.UpdatedAtUtc);
    }

    [Fact]
    public void SetSalesGroups_ShouldDeduplicateAndReplaceGroupsCleanly()
    {
        var product = Product.Create(MakeValidData(name: "Café americano", currentStock: 0m, salePrice: 35m), Now).Value;

        var g1 = Guid.CreateVersion7();
        var g2 = Guid.CreateVersion7();
        var g3 = Guid.CreateVersion7();

        product.SetSalesGroups([g1, g2, g1], Now.AddMinutes(1));
        Assert.Equal(2, product.SalesGroupLinks.Count);

        product.SetSalesGroups([g2, g3], Now.AddMinutes(2));
        Assert.Equal(2, product.SalesGroupLinks.Count);
        Assert.Contains(product.SalesGroupLinks, l => l.SalesGroupId == g2);
        Assert.Contains(product.SalesGroupLinks, l => l.SalesGroupId == g3);
        Assert.DoesNotContain(product.SalesGroupLinks, l => l.SalesGroupId == g1);
    }
}
