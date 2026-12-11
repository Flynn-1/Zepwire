using Microsoft.EntityFrameworkCore;
using System.IO;
using System.Linq;
using Zepwire.Server.Services;

namespace Zepwire.Server.Data;

public class SqliteDbContext : AppDb
{
    private readonly IConfiguration _configuration;

    public SqliteDbContext(IConfiguration configuration, IWebHostEnvironment hostEnv, ITenantContext? tenantContext = null)
        : base(hostEnv, tenantContext)
    {
        _configuration = configuration;
    }

    protected override void OnConfiguring(DbContextOptionsBuilder options)
    {
        var rawConnStr = _configuration.GetConnectionString("SQLite") ?? "DataSource=Zepwire.db";
        var parts = rawConnStr.Split(';').Select(p => p.Trim()).ToList();
        var dataSourcePart = parts.FirstOrDefault(p => p.StartsWith("DataSource=", StringComparison.OrdinalIgnoreCase) || p.StartsWith("Data Source=", StringComparison.OrdinalIgnoreCase));
        
        string dbFileName = "Zepwire.db";
        if (!string.IsNullOrEmpty(dataSourcePart))
        {
            var idx = dataSourcePart.IndexOf('=');
            if (idx >= 0) dbFileName = dataSourcePart.Substring(idx + 1).Trim();
        }

        string resolvedPath = dbFileName;
        if (!Path.IsPathRooted(dbFileName))
        {
            var serverFolderDb = Path.Combine(Directory.GetCurrentDirectory(), "Server", dbFileName);
            var rootFolderDb = Path.Combine(Directory.GetCurrentDirectory(), dbFileName);
            var baseDirDb = Path.Combine(AppContext.BaseDirectory, dbFileName);

            long serverLen = File.Exists(serverFolderDb) ? new FileInfo(serverFolderDb).Length : -1;
            long rootLen = File.Exists(rootFolderDb) ? new FileInfo(rootFolderDb).Length : -1;
            long baseLen = File.Exists(baseDirDb) ? new FileInfo(baseDirDb).Length : -1;

            if (serverLen > 0 && serverLen >= rootLen && serverLen >= baseLen)
            {
                resolvedPath = serverFolderDb;
            }
            else if (baseLen > 0 && baseLen >= rootLen)
            {
                resolvedPath = baseDirDb;
            }
            else if (rootLen > 0)
            {
                resolvedPath = rootFolderDb;
            }
            else if (serverLen >= 0)
            {
                resolvedPath = serverFolderDb;
            }
        }

        options.UseSqlite($"Data Source={resolvedPath};Cache=Shared;Mode=ReadWriteCreate;Pooling=True;", sqliteOptions =>
        {
            sqliteOptions.CommandTimeout(30);
        });
        base.OnConfiguring(options);
    }
}