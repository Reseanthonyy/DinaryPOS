using DinaryPOS.Domain.Inventory;
using Xunit;

namespace DinaryPOS.Domain.Tests;

public sealed class CategoryTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_WithValidData_ShouldTrimNameAndNormalizeOptionalDescription()
    {
        var result = Category.Create("  Bebidas Frías  ", "   ", Now);

        Assert.True(result.IsSuccess);
        var category = result.Value;
        Assert.Equal("Bebidas Frías", category.Name);
        Assert.Null(category.Description);
        Assert.True(category.IsActive);
        Assert.Equal(Now, category.CreatedAtUtc);
        Assert.Equal(Now, category.UpdatedAtUtc);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WithEmptyOrWhitespaceName_ShouldFailValidation(string invalidName)
    {
        var result = Category.Create(invalidName, "Descripción", Now);

        Assert.True(result.IsFailure);
        Assert.Equal("Category.EmptyName", result.Error.Code);
    }

    [Fact]
    public void Create_WithNameExceeding100Chars_ShouldFailValidation()
    {
        var longName = new string('A', 101);

        var result = Category.Create(longName, null, Now);

        Assert.True(result.IsFailure);
        Assert.Equal("Category.NameTooLong", result.Error.Code);
    }

    [Fact]
    public void Create_WithExact100CharNameAfterTrim_ShouldSucceed()
    {
        var padded100 = $"  {new string('B', 100)}  ";

        var result = Category.Create(padded100, "  Línea refrigerada  ", Now);

        Assert.True(result.IsSuccess);
        Assert.Equal(100, result.Value.Name.Length);
        Assert.Equal("Línea refrigerada", result.Value.Description);
    }

    [Fact]
    public void Update_WithValidData_ShouldModifyFieldsAndTimestamp()
    {
        var category = Category.Create("Lácteos", "Original", Now).Value;
        var later = Now.AddHours(2);

        var updateResult = category.Update("  Quesos y Lácteos  ", "   ", later);

        Assert.True(updateResult.IsSuccess);
        Assert.Equal("Quesos y Lácteos", category.Name);
        Assert.Null(category.Description);
        Assert.Equal(Now, category.CreatedAtUtc);
        Assert.Equal(later, category.UpdatedAtUtc);
    }

    [Fact]
    public void Update_WithInvalidName_ShouldFailWithoutMutatingExistingState()
    {
        var category = Category.Create("Botanas", "Papas y frituras", Now).Value;

        var emptyResult = category.Update("   ", "Otro", Now.AddMinutes(5));
        var tooLongResult = category.Update(new string('X', 101), "Otro", Now.AddMinutes(6));

        Assert.True(emptyResult.IsFailure);
        Assert.Equal("Category.EmptyName", emptyResult.Error.Code);
        Assert.True(tooLongResult.IsFailure);
        Assert.Equal("Category.NameTooLong", tooLongResult.Error.Code);
        Assert.Equal("Botanas", category.Name);
        Assert.Equal("Papas y frituras", category.Description);
        Assert.Equal(Now, category.UpdatedAtUtc);
    }
}
