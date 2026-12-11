namespace Zepwire.Server.Services;

/// <summary>
/// Ambient tenant (organization) accessor used by EF Core query filters in
/// <c>AppDb</c>. <see cref="CurrentOrganizationId"/> == null means
/// "unrestricted" (system/background/agent paths that legitimately span
/// tenants); a non-null value restricts tenant-owned queries to that
/// organization. Nothing sets this per-request yet (that is a middleware
/// follow-up), so filters are inert by default.
/// </summary>
public interface ITenantContext
{
    string? CurrentOrganizationId { get; }

    void Set(string? orgId);

    /// <summary>
    /// Sets the current tenant for the duration of the returned scope and
    /// restores the previous value on dispose. Intended usage (future
    /// middleware): <c>using var _ = tenantContext.BeginScope(user.OrganizationID);</c>
    /// </summary>
    IDisposable BeginScope(string? orgId);
}

/// <summary>
/// <see cref="ITenantContext"/> backed by a static <see cref="AsyncLocal{T}"/>.
/// The storage is static (not per-instance) on purpose: EF Core caches the
/// model — including query-filter expressions that capture the DbContext's
/// tenant-context instance — per context type, so a filter may evaluate
/// against a different instance than the one created for the current query.
/// Because every instance reads/writes the same static AsyncLocal, the
/// ambient value is correct regardless of which instance the cached filter
/// captured, as long as the scoped instance lives for the DbContext lifetime.
/// </summary>
public sealed class TenantContext : ITenantContext
{
    private static readonly AsyncLocal<string?> _current = new();

    public string? CurrentOrganizationId => _current.Value;

    public void Set(string? orgId) => _current.Value = orgId;

    public IDisposable BeginScope(string? orgId)
    {
        var previous = _current.Value;
        _current.Value = orgId;
        return new Scope(previous);
    }

    private sealed class Scope : IDisposable
    {
        private readonly string? _previous;
        private bool _disposed;

        public Scope(string? previous) => _previous = previous;

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _current.Value = _previous;
        }
    }
}

/// <summary>
/// Unrestricted <see cref="ITenantContext"/>: always reports no tenant, so
/// query filters pass every row through. Used as the default when an
/// <c>AppDb</c> is constructed without a tenant context (factory/design-time
/// paths), preserving today's zero-behavior-change default.
/// </summary>
public sealed class NullTenantContext : ITenantContext
{
    public static readonly NullTenantContext Instance = new();

    private NullTenantContext()
    {
    }

    public string? CurrentOrganizationId => null;

    public void Set(string? orgId)
    {
        // Intentionally a no-op: the null context never restricts queries.
    }

    public IDisposable BeginScope(string? orgId) => NullScope.Instance;

    private sealed class NullScope : IDisposable
    {
        public static readonly NullScope Instance = new();

        public void Dispose()
        {
        }
    }
}
