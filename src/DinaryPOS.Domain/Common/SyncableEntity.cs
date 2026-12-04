namespace DinaryPOS.Domain.Common;

/// <summary>
/// Base entity carrying UTC audit timestamps, unified soft-delete state (<see cref="IsActive"/>),
/// and optimistic version metadata for offline-first storage and future synchronization.
/// </summary>
public abstract class SyncableEntity : Entity
{
    public DateTimeOffset CreatedAtUtc { get; protected init; } = DateTimeOffset.UtcNow;

    public DateTimeOffset UpdatedAtUtc { get; protected set; } = DateTimeOffset.UtcNow;

    public bool IsActive { get; protected set; } = true;

    public long Version { get; protected set; } = 1;

    protected void MarkUpdated(DateTimeOffset utcNow)
    {
        UpdatedAtUtc = utcNow;
        Version++;
    }

    public void Deactivate(DateTimeOffset utcNow)
    {
        if (!IsActive)
        {
            return;
        }

        IsActive = false;
        MarkUpdated(utcNow);
    }

    public void Activate(DateTimeOffset utcNow)
    {
        if (IsActive)
        {
            return;
        }

        IsActive = true;
        MarkUpdated(utcNow);
    }
}
