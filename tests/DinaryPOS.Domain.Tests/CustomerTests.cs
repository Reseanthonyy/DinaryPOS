using DinaryPOS.Domain.Sales;
using Xunit;

namespace DinaryPOS.Domain.Tests;

public sealed class CustomerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_WithValidData_ShouldTrimNameAndNormalizeOptionalContactFields()
    {
        var result = Customer.Create(
            name: "  Carlos Méndez  ",
            phone: "  55-1234-5678 ",
            email: "   ",
            utcNow: Now);

        Assert.True(result.IsSuccess);
        var customer = result.Value;
        Assert.Equal("Carlos Méndez", customer.Name);
        Assert.Equal("55-1234-5678", customer.Phone);
        Assert.Null(customer.Email);
        Assert.True(customer.IsActive);
        Assert.Equal(Now, customer.CreatedAtUtc);
        Assert.Equal(Now, customer.UpdatedAtUtc);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WithEmptyName_ShouldFailValidation(string invalidName)
    {
        var result = Customer.Create(invalidName, "55-0000", "a@b.com", Now);

        Assert.True(result.IsFailure);
        Assert.Equal("Customer.EmptyName", result.Error.Code);
    }

    [Fact]
    public void Create_WithNameExceeding150Chars_ShouldFailValidation()
    {
        var result = Customer.Create(new string('C', 151), null, null, Now);

        Assert.True(result.IsFailure);
        Assert.Equal("Customer.NameTooLong", result.Error.Code);
    }

    [Fact]
    public void Create_WithExact150CharNameAfterTrim_ShouldSucceed()
    {
        var result = Customer.Create($"  {new string('C', 150)} ", null, "cliente@tienda.mx", Now);

        Assert.True(result.IsSuccess);
        Assert.Equal(150, result.Value.Name.Length);
        Assert.Equal("cliente@tienda.mx", result.Value.Email);
    }
}
