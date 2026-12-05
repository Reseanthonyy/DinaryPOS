using DinaryPOS.Domain.Inventory;
using Xunit;

namespace DinaryPOS.Domain.Tests;

public sealed class SupplierTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_WithValidData_ShouldTrimFieldsAndNormalizeBlankOptionals()
    {
        var result = Supplier.Create(
            name: "  Distribuidora Central  ",
            contactName: "  Juan Pérez ",
            phone: "   ",
            email: " ventas@central.mx ",
            notes: "",
            utcNow: Now);

        Assert.True(result.IsSuccess);
        var supplier = result.Value;
        Assert.Equal("Distribuidora Central", supplier.Name);
        Assert.Equal("Juan Pérez", supplier.ContactName);
        Assert.Null(supplier.Phone);
        Assert.Equal("ventas@central.mx", supplier.Email);
        Assert.Null(supplier.Notes);
        Assert.True(supplier.IsActive);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WithEmptyName_ShouldFailValidation(string invalidName)
    {
        var result = Supplier.Create(invalidName, "Contacto", "555", null, null, Now);

        Assert.True(result.IsFailure);
        Assert.Equal("Supplier.EmptyName", result.Error.Code);
    }

    [Fact]
    public void Create_WithNameExceeding150Chars_ShouldFailValidation()
    {
        var result = Supplier.Create(new string('P', 151), null, null, null, null, Now);

        Assert.True(result.IsFailure);
        Assert.Equal("Supplier.NameTooLong", result.Error.Code);
    }

    [Fact]
    public void Update_WithValidAndInvalidData_ShouldMutateOnlyOnSuccess()
    {
        var supplier = Supplier.Create("Abarrotes Norte", "Ana", "55-1234", null, "Lunes", Now).Value;
        var later = Now.AddDays(1);

        var ok = supplier.Update("  Abarrotes Norte SA  ", " ", "55-9999", "ana@norte.mx", " ", later);
        Assert.True(ok.IsSuccess);
        Assert.Equal("Abarrotes Norte SA", supplier.Name);
        Assert.Null(supplier.ContactName);
        Assert.Equal("55-9999", supplier.Phone);
        Assert.Equal("ana@norte.mx", supplier.Email);
        Assert.Null(supplier.Notes);
        Assert.Equal(later, supplier.UpdatedAtUtc);

        var fail = supplier.Update("", "Alguien", null, null, null, later.AddHours(1));
        Assert.True(fail.IsFailure);
        Assert.Equal("Supplier.EmptyName", fail.Error.Code);
        Assert.Equal("Abarrotes Norte SA", supplier.Name);
        Assert.Equal(later, supplier.UpdatedAtUtc);
    }
}
