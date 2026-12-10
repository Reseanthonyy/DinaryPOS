using DinaryPOS.Domain.Expenses;
using DinaryPOS.Domain.Purchases;
using DinaryPOS.Domain.Sales;
using DinaryPOS.Domain.Users;
using Xunit;

namespace DinaryPOS.Domain.Tests;

public sealed class UsersTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 18, 0, 0, TimeSpan.Zero);

    [Fact]
    public void UserCreate_ValidInputs_ShouldNormalizeUsernameAndTrimFields()
    {
        var result = User.Create(
            fullName: "  Rosa Hernández  ",
            username: "  Rosa.Admin ",
            passwordHash: "v1$100000$salt$key",
            role: UserRole.Administrator,
            email: "  rosa@tienda.mx ",
            utcNow: Now);

        Assert.True(result.IsSuccess);
        var user = result.Value;
        Assert.Equal("Rosa Hernández", user.FullName);
        Assert.Equal("Rosa.Admin", user.Username);
        Assert.Equal("ROSA.ADMIN", user.NormalizedUsername);
        Assert.Equal("rosa@tienda.mx", user.Email);
        Assert.Equal(UserRole.Administrator, user.Role);
        Assert.True(user.IsActive);
        Assert.Null(user.LastLoginAtUtc);

        user.RecordLogin(Now.AddMinutes(5));
        Assert.Equal(Now.AddMinutes(5), user.LastLoginAtUtc);
    }

    [Theory]
    [InlineData("", "user1", "User.EmptyFullName")]
    [InlineData("Rosa", "", "User.EmptyUsername")]
    [InlineData("Rosa", "a", "User.UsernameLength")]
    [InlineData("Rosa", "maria lopez", "User.InvalidUsernameChars")]
    [InlineData("Rosa", "maria@1", "User.InvalidUsernameChars")]
    public void UserCreate_InvalidNameOrUsername_ShouldFailValidation(
        string fullName,
        string username,
        string expectedErrorCode)
    {
        var result = User.Create(
            fullName,
            username,
            "hash",
            UserRole.Cashier,
            email: null,
            utcNow: Now);

        Assert.True(result.IsFailure);
        Assert.Equal(expectedErrorCode, result.Error.Code);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("correo@dominio.com", true)]
    [InlineData("correo-sin-arroba.com", false)]
    [InlineData("correo@sinpunto", false)]
    [InlineData("correo con espacio@a.com", false)]
    public void ValidateEmail_ShouldAcceptOptionalValidOrRejectMalformed(string? email, bool expectedSuccess)
    {
        var result = User.ValidateEmail(email);

        Assert.Equal(expectedSuccess, result.IsSuccess);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("   ", false)]
    [InlineData("123", false)]
    [InlineData("1234", true)]
    [InlineData("pin-secreto", true)]
    public void ValidatePlainPassword_ShouldRequireMinimumFourCharacters(string? password, bool expectedSuccess)
    {
        var result = User.ValidatePlainPassword(password);

        Assert.Equal(expectedSuccess, result.IsSuccess);
    }

    [Fact]
    public void UserUpdateProfileAndSetActive_ShouldUpdateStateAndTimestamp()
    {
        var user = User.Create("Ana Pérez", "ana", "hash1", UserRole.Cashier, null, Now).Value;
        var later = Now.AddHours(2);

        var update = user.UpdateProfile("Ana María Pérez", "ana.m", UserRole.Administrator, "ana@tienda.com", later);
        Assert.True(update.IsSuccess);
        Assert.Equal("Ana María Pérez", user.FullName);
        Assert.Equal("ANA.M", user.NormalizedUsername);
        Assert.Equal(UserRole.Administrator, user.Role);
        Assert.Equal("ana@tienda.com", user.Email);
        Assert.Equal(later, user.UpdatedAtUtc);

        user.SetActive(false, later.AddMinutes(10));
        Assert.False(user.IsActive);

        user.SetActive(true, later.AddMinutes(20));
        Assert.True(user.IsActive);
    }

    [Fact]
    public void OperationalEntities_ShouldStoreOptionalUserIdAndUserNameSnapshot()
    {
        var userId = Guid.CreateVersion7();
        const string userName = "Rosa Hernández";
        var productId = Guid.CreateVersion7();

        var sale = Sale.Create(
            folio: 1,
            soldAtUtc: Now,
            itemDrafts: [new SaleItemDraft(productId, "Refresco", "7501", "pz", 1m, 20m, 10m, false, null)],
            cashAmount: 20m,
            cardAmount: 0m,
            transferAmount: 0m,
            userId: userId,
            userNameSnapshot: userName).Value;

        Assert.Equal(userId, sale.UserId);
        Assert.Equal(userName, sale.UserNameSnapshot);

        var purchase = Purchase.CreateDraft(
            folio: 1,
            supplierId: null,
            supplierNameSnapshot: null,
            notes: null,
            averagePurchasePrice: true,
            itemDrafts: [new PurchaseItemDraft(productId, "Refresco", "7501", "pz", 5m, 0m, false, 10m, 20m)],
            utcNow: Now,
            userId: userId,
            userNameSnapshot: userName).Value;

        Assert.Equal(userId, purchase.UserId);
        Assert.Equal(userName, purchase.UserNameSnapshot);

        var cashierId = Guid.CreateVersion7();
        purchase.Complete(Now.AddMinutes(2), cashierId, "Prima Cajera");
        Assert.Equal(cashierId, purchase.UserId);
        Assert.Equal("Prima Cajera", purchase.UserNameSnapshot);

        var expense = Expense.Create(
            concept: "Bolsas",
            expenseCategoryId: null,
            amount: 50m,
            expenseDate: new DateOnly(2026, 12, 10),
            frequency: ExpenseFrequency.OneTime,
            notes: null,
            utcNow: Now,
            userId: userId,
            userNameSnapshot: userName).Value;

        Assert.Equal(userId, expense.UserId);
        Assert.Equal(userName, expense.UserNameSnapshot);
    }
}
