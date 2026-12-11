using Zepwire.Server.Services;

namespace Zepwire.Server.Data;

public interface IAppDbFactory
{
    AppDb GetContext();
}


public class AppDbFactory : IAppDbFactory
{
    private readonly IConfiguration _configuration;
    private readonly IWebHostEnvironment _hostEnv;
    private readonly IServiceProvider? _serviceProvider;
    private readonly IHttpContextAccessor? _httpContextAccessor;

    public AppDbFactory(
        IConfiguration configuration,
        IWebHostEnvironment hostEnv,
        IServiceProvider? serviceProvider = null,
        IHttpContextAccessor? httpContextAccessor = null)
    {
        _configuration = configuration;
        _hostEnv = hostEnv;
        _serviceProvider = serviceProvider;
        _httpContextAccessor = httpContextAccessor;
    }

    // AppDbFactory is a singleton, so it must never capture a scoped
    // ITenantContext in a field. Resolve per call instead: prefer the
    // current request's scoped TenantContext (set by TenantContextMiddleware
    // via the static AsyncLocal), otherwise create a short-lived scope so
    // background/hosted paths get a real TenantContext whose ambient value
    // is null (unrestricted) rather than NullTenantContext. The returned
    // context is not owned by that scope; TenantContext has no disposable
    // state beyond the static AsyncLocal, so disposing the scope is safe.
    private ITenantContext? ResolveTenantContext()
    {
        var requestServices = _httpContextAccessor?.HttpContext?.RequestServices;
        if (requestServices != null)
        {
            return requestServices.GetService<ITenantContext>();
        }

        if (_serviceProvider == null)
        {
            return null;
        }

        using var scope = _serviceProvider.CreateScope();
        return scope.ServiceProvider.GetService<ITenantContext>();
    }

    public AppDb GetContext()
    {
        var dbProvider = _configuration["ApplicationOptions:DbProvider"]?.ToLower();
        var tenantContext = ResolveTenantContext();

        return dbProvider switch
        {
            "sqlite" => new SqliteDbContext(_configuration, _hostEnv, tenantContext),
            "sqlserver" => new SqlServerDbContext(_configuration, _hostEnv, tenantContext),
            "postgresql" => new PostgreSqlDbContext(_configuration, _hostEnv, tenantContext),
            "inmemory" => new TestingDbContext(_hostEnv, tenantContext),
            _ => throw new ArgumentException("Unknown DB provider."),
        };
    }
}