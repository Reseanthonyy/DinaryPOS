namespace DinaryPOS.Domain.Inventory;

public sealed class SalesGroupProduct
{
    public Guid SalesGroupId { get; set; }

    public SalesGroup SalesGroup { get; set; } = null!;

    public Guid ProductId { get; set; }

    public Product Product { get; set; } = null!;

    public int DisplayOrder { get; set; }
}
