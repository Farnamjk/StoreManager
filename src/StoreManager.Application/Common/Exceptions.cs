namespace StoreManager.Application.Common;

/// <summary>
/// Thrown when an update is attempted with a stale RowVersion
/// (optimistic concurrency). Mapped to HTTP 409 Conflict.
/// </summary>
public class ConcurrencyConflictException : Exception
{
    public ConcurrencyConflictException(string message) : base(message)
    {
    }

    public ConcurrencyConflictException(string message, Exception inner) : base(message, inner)
    {
    }
}
