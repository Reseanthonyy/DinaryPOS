using DinaryPOS.Domain.Common;
using DinaryPOS.Domain.Inventory;
using Xunit;

namespace DinaryPOS.Domain.Tests;

public sealed class DomainPrimitivesTests
{
    private sealed class SampleEntity : AuditableEntity
    {
        public void Touch(DateTimeOffset now) => MarkUpdated(now);
    }

    [Fact]
    public void Entity_ShouldGenerateUniqueNonEmptyGuidV7()
    {
        var first = new SampleEntity();
        var second = new SampleEntity();

        Assert.NotEqual(Guid.Empty, first.Id);
        Assert.NotEqual(Guid.Empty, second.Id);
        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal(7, first.Id.Version);
    }

    [Fact]
    public void AuditableEntity_ActivateAndDeactivate_ShouldToggleIsActiveAndUpdateTimestamp()
    {
        var entity = new SampleEntity();
        var t1 = new DateTimeOffset(2026, 11, 22, 12, 0, 0, TimeSpan.Zero);
        var t2 = t1.AddMinutes(5);
        var t3 = t2.AddMinutes(5);

        Assert.True(entity.IsActive);

        entity.Touch(t1);
        Assert.Equal(t1, entity.UpdatedAtUtc);

        entity.Deactivate(t2);
        Assert.False(entity.IsActive);
        Assert.Equal(t2, entity.UpdatedAtUtc);

        entity.Activate(t3);
        Assert.True(entity.IsActive);
        Assert.Equal(t3, entity.UpdatedAtUtc);
    }

    [Fact]
    public void Result_ShouldRepresentSuccessAndFailureExplicitly()
    {
        var ok = Result.Success(42);
        Assert.True(ok.IsSuccess);
        Assert.Equal(42, ok.Value);

        var err = DomainError.Validation("Product.InvalidPrice", "El precio debe ser mayor o igual a cero.");
        var fail = Result.Failure<int>(err);
        Assert.True(fail.IsFailure);
        Assert.Equal(err, fail.Error);
        Assert.Throws<InvalidOperationException>(() => _ = fail.Value);
    }

    [Fact]
    public void UnitOfMeasure_Create_ShouldValidateNameAndSymbol()
    {
        var now = new DateTimeOffset(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);

        var ok = UnitOfMeasure.Create("  Kilogramo ", " kg ", isDefault: false, now);
        Assert.True(ok.IsSuccess);
        Assert.Equal("Kilogramo", ok.Value.Name);
        Assert.Equal("kg", ok.Value.Symbol);

        Assert.Equal("UnitOfMeasure.EmptyName", UnitOfMeasure.Create("  ", "pz", true, now).Error.Code);
        Assert.Equal("UnitOfMeasure.EmptySymbol", UnitOfMeasure.Create("Pieza", " ", true, now).Error.Code);
    }
}
