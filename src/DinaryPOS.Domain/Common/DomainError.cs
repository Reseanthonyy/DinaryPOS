namespace DinaryPOS.Domain.Common;

/// <summary>
/// Represents an expected domain or application failure with a machine-readable code and user-friendly message.
/// </summary>
public sealed record DomainError(string Code, string Message)
{
    public static readonly DomainError None = new(string.Empty, string.Empty);

    public static DomainError Validation(string code, string message) => new(code, message);

    public static DomainError NotFound(string code, string message) => new(code, message);

    public static DomainError Conflict(string code, string message) => new(code, message);
}
