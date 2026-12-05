using DinaryPOS.Domain.Inventory;
using Xunit;

namespace DinaryPOS.Domain.Tests;

public sealed class SalesGroupTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_WithExplicitAndGeneratedId_ShouldTrimNameAndNormalizeColor()
    {
        var systemId = Guid.CreateVersion7();
        var systemGroup = SalesGroup.Create("  Favoritos  ", " #F59E0B ", displayOrder: 0, isSystem: true, utcNow: Now, explicitId: systemId);
        var userGroup = SalesGroup.Create("Bebidas", "   ", displayOrder: 3, isSystem: false, utcNow: Now);

        Assert.True(systemGroup.IsSuccess);
        Assert.Equal(systemId, systemGroup.Value.Id);
        Assert.Equal("Favoritos", systemGroup.Value.Name);
        Assert.Equal("#F59E0B", systemGroup.Value.ColorHex);
        Assert.True(systemGroup.Value.IsSystem);
        Assert.Empty(systemGroup.Value.Products);

        Assert.True(userGroup.IsSuccess);
        Assert.NotEqual(Guid.Empty, userGroup.Value.Id);
        Assert.Null(userGroup.Value.ColorHex);
        Assert.False(userGroup.Value.IsSystem);
        Assert.Equal(3, userGroup.Value.DisplayOrder);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WithEmptyName_ShouldFailValidation(string invalidName)
    {
        var result = SalesGroup.Create(invalidName, "#0EA5E9", 1, false, Now);

        Assert.True(result.IsFailure);
        Assert.Equal("SalesGroup.EmptyName", result.Error.Code);
    }

    [Fact]
    public void Create_WithNameExceeding80Chars_ShouldFailValidation()
    {
        var result = SalesGroup.Create(new string('G', 81), "#0EA5E9", 1, false, Now);

        Assert.True(result.IsFailure);
        Assert.Equal("SalesGroup.NameTooLong", result.Error.Code);
    }

    [Fact]
    public void Rename_WithValidAndInvalidData_ShouldValidateAndUpdateTimestamp()
    {
        var group = SalesGroup.Create("Granel", "#10B981", 2, false, Now).Value;
        var t1 = Now.AddMinutes(10);

        var ok = group.Rename("  Granel y Semillas  ", "  #14B8A6 ", 5, t1);
        Assert.True(ok.IsSuccess);
        Assert.Equal("Granel y Semillas", group.Name);
        Assert.Equal("#14B8A6", group.ColorHex);
        Assert.Equal(5, group.DisplayOrder);
        Assert.Equal(t1, group.UpdatedAtUtc);

        var emptyFail = group.Rename(" ", "#000000", 1, t1.AddMinutes(1));
        Assert.True(emptyFail.IsFailure);
        Assert.Equal("SalesGroup.EmptyName", emptyFail.Error.Code);

        var longFail = group.Rename(new string('Z', 81), null, 1, t1.AddMinutes(2));
        Assert.True(longFail.IsFailure);
        Assert.Equal("SalesGroup.NameTooLong", longFail.Error.Code);

        Assert.Equal("Granel y Semillas", group.Name);
        Assert.Equal(t1, group.UpdatedAtUtc);
    }

    [Fact]
    public void SalesGroupProduct_ThroughProductSetSalesGroups_ShouldDeduplicatePreserveOrderAndClear()
    {
        var unitId = Guid.CreateVersion7();
        var product = Product.Create(new ProductData(
            Name: "Tortillas 1kg",
            Description: null,
            LocationReference: null,
            Barcode: null,
            CurrentStock: 10m,
            MinStock: null,
            MaxStock: null,
            UnitOfMeasureId: unitId,
            CategoryId: null,
            SupplierId: null,
            PurchasePrice: null,
            SalePrice: 24m,
            WholesaleMinQuantity: null,
            WholesalePrice: null,
            TaxRate: null,
            ImagePath: null), Now).Value;

        var gFav = Guid.CreateVersion7();
        var gGranel = Guid.CreateVersion7();
        var gBasicos = Guid.CreateVersion7();

        // Duplicate group IDs should only create one SalesGroupProduct link per group
        product.SetSalesGroups([gFav, gGranel, gFav], Now.AddMinutes(1));
        Assert.Equal(2, product.SalesGroupLinks.Count);
        Assert.All(product.SalesGroupLinks, l => Assert.Equal(product.Id, l.ProductId));
        Assert.Contains(product.SalesGroupLinks, l => l.SalesGroupId == gFav && l.DisplayOrder == 0);
        Assert.Contains(product.SalesGroupLinks, l => l.SalesGroupId == gGranel && l.DisplayOrder == 1);

        // Replacing keeps retained link and adds new link cleanly
        product.SetSalesGroups([gGranel, gBasicos], Now.AddMinutes(2));
        Assert.Equal(2, product.SalesGroupLinks.Count);
        Assert.DoesNotContain(product.SalesGroupLinks, l => l.SalesGroupId == gFav);
        Assert.Contains(product.SalesGroupLinks, l => l.SalesGroupId == gGranel);
        Assert.Contains(product.SalesGroupLinks, l => l.SalesGroupId == gBasicos);

        // Clearing removes all links
        product.SetSalesGroups([], Now.AddMinutes(3));
        Assert.Empty(product.SalesGroupLinks);
    }
}
