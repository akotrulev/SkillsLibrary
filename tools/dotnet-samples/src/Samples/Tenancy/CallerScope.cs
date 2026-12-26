namespace Samples.Tenancy;

/// <summary>For whom this scope works. Set once: by the middleware for a request, by the worker for an item.</summary>
public sealed class CallerScope
{
    private Caller? _caller;

    public bool IsSet => _caller is not null;

    public Caller Caller => _caller ?? throw new InvalidOperationException("Nobody said for which tenant this scope works.");

    public void Set(Caller caller) =>
        _caller = _caller is null ? caller : throw new InvalidOperationException("The caller of a scope is set once.");
}
