using DinaryPOS.Domain.Inventory;
using Xunit;

namespace DinaryPOS.Domain.Tests;

public sealed class ProductTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 22, 18, 0, 0, TimeSpan.Zero);
    private static readonly Guid DefaultUnitId = Guid.CreateVersion7();

    [Fact]
    public void Create_WithValidData_ShouldSupportFractionalAndNegativeStockAndOptionalIva()
    {
        var data = new ProductData(
            Name: "  Azúcar estándar  ",
            Description: "Venta a granel",
            LocationReference: "Pasillo 1, Costal A",
            Barcode: "7500001112223",
            CurrentStock: -1.25m,
            MinStock: 5m,
            MaxStock: 50m,
            UnitOfMeasureId: DefaultUnitId,
            CategoryId: null,
            SupplierId: null,
            PurchasePrice: 18.50m,
            SalePrice: 25.00m,
            WholesaleMinQuantity: 6m,
            WholesalePrice: 21.50m,
            TaxRate: null,
            ImagePath: null);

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
        var data = new ProductData(
            Name: "Refresco 600ml",
            Description: null,
            LocationReference: "Refrigerador 2",
            Barcode: null,
            CurrentStock: 10m,
            MinStock: null,
            MaxStock: null,
            UnitOfMeasureId: DefaultUnitId,
            CategoryId: null,
            SupplierId: null,
            PurchasePrice: 12m,
            SalePrice: 20m,
            WholesaleMinQuantity: null,
            WholesalePrice: null,
            TaxRate: 16m,
            ImagePath: null);

        var product = Product.Create(data, Now).Value;

        Assert.True(product.HasTax);
        Assert.Equal(3.20m, product.CalculateTaxAmount(20m));
        Assert.Equal(23.20m, product.SalePriceWithTax);
    }

    [Fact]
    public void Create_WithPartialWholesale_ShouldFailValidation()
    {
        var data = new ProductData(
            Name: "Agua 1L",
            Description: null,
            LocationReference: null,
            Barcode: null,
            CurrentStock: 5m,
            MinStock: null,
            MaxStock: null,
            UnitOfMeasureId: DefaultUnitId,
            CategoryId: null,
            SupplierId: null,
            PurchasePrice: null,
            SalePrice: 15m,
            WholesaleMinQuantity: 6m,
            WholesalePrice: null,
            TaxRate: null,
            ImagePath: null);

        var result = Product.Create(data, Now);

        Assert.True(result.IsFailure);
        Assert.Equal("Product.IncompleteWholesale", result.Error.Code);
    }

    [Fact]
    public void Create_WithMaxStockBelowMinStock_ShouldFailValidation()
    {
        var data = new ProductData(
            Name: "Pan dulce",
            Description: null,
            LocationReference: null,
            Barcode: null,
            CurrentStock: 10m,
            MinStock: 20m,
            MaxStock: 10m,
            UnitOfMeasureId: DefaultUnitId,
            CategoryId: null,
            SupplierId: null,
            PurchasePrice: null,
            SalePrice: 12m,
            WholesaleMinQuantity: null,
            WholesalePrice: null,
            TaxRate: null,
            ImagePath: null);

        var result = Product.Create(data, Now);

        Assert.True(result.IsFailure);
        Assert.Equal("Product.MaxBelowMin", result.Error.Code);
    }

    [Fact]
    public void SetSalesGroups_ShouldDeduplicateAndReplaceGroupsCleanly()
    {
        var product = Product.Create(new ProductData(
            Name: "Café americano",
            Description: null,
            LocationReference: null,
            Barcode: null,
            CurrentStock: 0m,
            MinStock: null,
            MaxStock: null,
            UnitOfMeasureId: DefaultUnitId,
            CategoryId: null,
            SupplierId: null,
            PurchasePrice: null,
            SalePrice: 35m,
            WholesaleMinQuantity: null,
            WholesalePrice: null,
            TaxRate: null,
            ImagePath: null), Now).Value;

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
