using Microsoft.EntityFrameworkCore;
using Npgsql;
using Zepwire.Server.Services;

namespace Zepwire.Server.Data;

public class PostgreSqlDbContext : AppDb
{
    private readonly IConfiguration _configuration;

    public PostgreSqlDbContext(IConfiguration configuration, IWebHostEnvironment hostEnv, ITenantContext? tenantContext = null)
        : base(hostEnv, tenantContext)
    {
        _configuration = configuration;
    }

    protected override void OnConfiguring(DbContextOptionsBuilder options)
    {
        // Password should be set in User Secrets in dev environment.
        // See https://docs.microsoft.com/en-us/aspnet/core/security/app-secrets?view=aspnetcore-3.1
        if (!string.IsNullOrWhiteSpace(_configuration.GetValue<string>("PostgresPassword")))
        {
            var connectionBuilder = new NpgsqlConnectionStringBuilder(_configuration.GetConnectionString("PostgreSQL"))
            {
                Password = _configuration["PostgresPassword"]
            };
            options.UseNpgsql(connectionBuilder.ConnectionString);
        }
        else
        {
            options.UseNpgsql(_configuration.GetConnectionString("PostgreSQL"));
        }
        base.OnConfiguring(options);
    }
}
