namespace Adapter;

/// <summary>The store did not answer (unreachable, no leader, past its deadline): no fault of the command being handled.</summary>
public sealed class StoreUnavailableException(string message, Exception inner) : Exception(message, inner)
{
    /// <summary>True when the exception, or anything it wraps, is one.</summary>
    public static bool In(Exception? exception)
    {
        for (var ex = exception; ex is not null; ex = ex.InnerException)
            if (ex is StoreUnavailableException) return true;
        return false;
    }
}
