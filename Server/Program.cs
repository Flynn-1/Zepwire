using Zepwire.Server.Extensions;
using Bitbound.SimpleMessenger;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.ResponseCompression;
using System.IO.Compression;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server.Circuits;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.FileProviders;
using Zepwire.Server.Auth;

using Zepwire.Server.Data;
using Zepwire.Server.Hubs;
using Zepwire.Server.Middleware;
using Zepwire.Server.Models;
using Zepwire.Server.Options;
using Zepwire.Server.Services;
using Zepwire.Server.Services.Domain;
using Zepwire.Server.Services.Stores;
using Zepwire.Shared.Entities;
using Zepwire.Shared.Services;
using Serilog;
using System.Net;
using System.Security.Claims;
using System.Threading.RateLimiting;
using RatePolicyNames = Zepwire.Server.RateLimiting.PolicyNames;
using Zepwire.Server.Filters;

if (Microsoft.Extensions.Hosting.WindowsServices.WindowsServiceHelpers.IsWindowsService())
{
    var exePath = System.Environment.ProcessPath ?? System.Environment.GetCommandLineArgs().FirstOrDefault() ?? System.AppDomain.CurrentDomain.BaseDirectory;
    var exeDir = System.IO.Path.GetDirectoryName(exePath) ?? System.AppDomain.CurrentDomain.BaseDirectory;
    System.IO.Directory.SetCurrentDirectory(exeDir);
}

var builder = WebApplication.CreateBuilder(args);
builder.Host.UseWindowsService();
// Graceful drain window for rolling restarts: on shutdown the host stops
// accepting new work and waits this long for in-flight requests/connections
// before forcing exit. Clients auto-reconnect to sibling instances meanwhile.
builder.Host.ConfigureHostOptions(options =>
{
    options.ShutdownTimeout = TimeSpan.FromSeconds(builder.Configuration.GetValue("Host:ShutdownTimeoutSeconds", 60));
});
var configuration = builder.Configuration;
var services = builder.Services;

configuration.AddEnvironmentVariables("Zepwire_");

services.Configure<ApplicationOptions>(
    configuration.GetSection(ApplicationOptions.SectionKey));

var appOptions = configuration
    .GetSection(ApplicationOptions.SectionKey)
    .Get<ApplicationOptions>();



services.AddRazorPages();



var dbProvider = appOptions?.DbProvider?.ToLower();

switch (dbProvider)
{
    case "sqlite":
        services.AddDbContext<AppDb, SqliteDbContext>(
            contextLifetime: ServiceLifetime.Transient,
            optionsLifetime: ServiceLifetime.Transient);
        break;

    case "sqlserver":
        services.AddDbContext<AppDb, SqlServerDbContext>(
            contextLifetime: ServiceLifetime.Transient,
            optionsLifetime: ServiceLifetime.Transient);
        break;

    case "postgresql":
        services.AddDbContext<AppDb, PostgreSqlDbContext>(
            contextLifetime: ServiceLifetime.Transient,
            optionsLifetime: ServiceLifetime.Transient);
        break;

    default:
        throw new InvalidOperationException(
            $"Invalid DBProvider: {dbProvider}.  Ensure a valid value " +
            $"is set in appsettings.json or environment variables.");
}

using AppDb appDb = dbProvider switch
{
    "sqlite" => new SqliteDbContext(builder.Configuration, builder.Environment),
    "sqlserver" => new SqlServerDbContext(builder.Configuration, builder.Environment),
    "postgresql" => new PostgreSqlDbContext(builder.Configuration, builder.Environment),
    _ => throw new InvalidOperationException($"Invalid DBProvider: {dbProvider}")
};

// --- Auto backup before migrations (SQLite only) ---
if (dbProvider == "sqlite")
{
    try
    {
        var pendingMigrations = (await appDb.Database.GetPendingMigrationsAsync()).ToList();
        if (pendingMigrations.Count > 0)
        {
            var connStr = builder.Configuration.GetConnectionString("SQLite") ?? "DataSource=Zepwire.db";
            // Extract file path from connection string, e.g. "DataSource=Zepwire.db"
            var dbPath = connStr
                .Split(';')
                .Select(p => p.Trim())
                .FirstOrDefault(p => p.StartsWith("DataSource=", StringComparison.OrdinalIgnoreCase))
                ?.Substring("DataSource=".Length)
                ?? "Zepwire.db";

            if (!System.IO.Path.IsPathRooted(dbPath))
            {
                var serverDb = System.IO.Path.Combine(System.IO.Directory.GetCurrentDirectory(), "Server", dbPath);
                var rootDb = System.IO.Path.Combine(System.IO.Directory.GetCurrentDirectory(), dbPath);
                if (System.IO.File.Exists(serverDb) && new System.IO.FileInfo(serverDb).Length >= (System.IO.File.Exists(rootDb) ? new System.IO.FileInfo(rootDb).Length : 0))
                {
                    dbPath = serverDb;
                }
                else
                {
                    dbPath = rootDb;
                }
            }

            if (System.IO.File.Exists(dbPath))
            {
                var backupDir = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(dbPath)!, "Backups");
                System.IO.Directory.CreateDirectory(backupDir);

                var timestamp = DateTimeOffset.Now.ToString("yyyy-MM-dd_HH-mm-ss");
                var migrationSuffix = pendingMigrations.Last().Replace(" ", "_");
                var backupName = $"Zepwire_{timestamp}_{migrationSuffix}.db";
                var backupPath = System.IO.Path.Combine(backupDir, backupName);

                System.IO.File.Copy(dbPath, backupPath, overwrite: true);
                Console.WriteLine($"[DB Backup] Created pre-migration backup: {backupPath}");
            }
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[DB Backup] Warning: Could not create pre-migration backup. Error: {ex.Message}");
    }
}

await appDb.Database.MigrateAsync();

// One-time (idempotent) migration: hash any legacy plain-text 2FA recovery
// codes still stored in AspNetUserTokens. Segments already stored as 64-char
// SHA-256 hex are left untouched, so this is a no-op after the first run.
try
{
    var recoveryTokens = await appDb.UserTokens
        .Where(t => t.Name == "RecoveryCodes")
        .ToListAsync();
    var migratedCount = 0;
    foreach (var token in recoveryTokens)
    {
        if (string.IsNullOrEmpty(token.Value))
        {
            continue;
        }

        var segments = token.Value.Split(';', StringSplitOptions.RemoveEmptyEntries);
        if (segments.All(HashedRecoveryCodeUserStore.IsHashed))
        {
            continue;
        }

        token.Value = string.Join(";", segments.Select(s => HashedRecoveryCodeUserStore.IsHashed(s) ? s : HashedRecoveryCodeUserStore.HashCode(s)));
        migratedCount++;
    }

    if (migratedCount > 0)
    {
        await appDb.SaveChangesAsync();
        Console.WriteLine($"[RecoveryCodes] Hashed legacy plain-text recovery codes for {migratedCount} user(s).");
    }
}
catch (Exception ex)
{
    Console.WriteLine($"[RecoveryCodes] Warning: could not hash legacy recovery codes. Error: {ex.Message}");
}

// ME-3: Schema columns and new tables (QueuedCommands, DeviceSecurityPostures,
// DeviceNetworkDiagnostics, ZepwireUsers fields, Organizations fields, DevicePatches
// fields) are now managed through proper EF Core migrations:
//   Migrations/Sqlite/20261001000000_AddMissingSchemaColumns.cs
//   Migrations/PostgreSql/20261001000000_AddMissingSchemaColumns.cs
//   Migrations/SqlServer/20261001000000_AddMissingSchemaColumns.cs
// The raw SQL patching that previously lived here has been removed.

if (dbProvider == "sqlite")
{
    try
    {
        // SQLite connection-level PRAGMA settings (runtime config, not schema).
        await appDb.Database.ExecuteSqlRawAsync("PRAGMA journal_mode = WAL;");
        await appDb.Database.ExecuteSqlRawAsync("PRAGMA synchronous = NORMAL;");
        await appDb.Database.ExecuteSqlRawAsync("PRAGMA busy_timeout = 10000;");
        Console.WriteLine("[SQLite PRAGMA] Configured WAL mode, synchronous=NORMAL, and busy_timeout=10000.");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[SQLite PRAGMA] Note: {ex.Message}");
    }
}



// Backfill initial Root Server Admin if not designated
try
{
    var hasRoot = await appDb.Users.AnyAsync(u => u.IsRootServerAdmin);
    if (!hasRoot)
    {
        var firstServerAdmin = await appDb.Users.FirstOrDefaultAsync(u => u.IsServerAdmin);
        if (firstServerAdmin != null)
        {
            firstServerAdmin.IsRootServerAdmin = true;
            firstServerAdmin.IsServerAdminApproved = true;
            await appDb.SaveChangesAsync();
        }
    }
}
catch (Exception ex)
{
    Console.WriteLine($"[Root Admin Init] Note: {ex.Message}");
}

// Clean up unassigned legacy seed apps so only admin-registered apps are displayed
try
{
    var unassignedApps = await appDb.SelfServiceApps
        .Where(a => a.OrganizationID == null || a.OrganizationID == "")
        .ToListAsync();
    if (unassignedApps.Count > 0)
    {
        appDb.SelfServiceApps.RemoveRange(unassignedApps);
        await appDb.SaveChangesAsync();
    }
}
catch (Exception ex)
{
    Console.WriteLine($"[SelfServiceApps Cleanup] Note: {ex.Message}");
}

// Automatically clean up orphaned legacy "Default Organization" placeholder if real tenant organizations exist
try
{
    var emptyDefaultOrgs = await appDb.Organizations
        .Where(o => o.OrganizationName == "Default Organization" 
                 && !appDb.Users.Any(u => u.OrganizationID == o.ID)
                 && !appDb.Devices.Any(d => d.OrganizationID == o.ID)
                 && appDb.Organizations.Count() > 1)
        .ToListAsync();

    if (emptyDefaultOrgs.Count > 0)
    {
        appDb.Organizations.RemoveRange(emptyDefaultOrgs);
        await appDb.SaveChangesAsync();
    }
}
catch (Exception ex)
{
    Console.WriteLine($"[Org Cleanup] Note: {ex.Message}");
}

var settings = await appDb.GetAppSettings();

ConfigureSerilog(builder, settings);

builder.Logging.AddConfiguration(builder.Configuration.GetSection("Logging"));

if (OperatingSystem.IsWindows() && settings.EnableWindowsEventLog)
{
    builder.Logging.AddEventLog();
}

services.AddSingleton<SessionRevocationService>();
services.AddSingleton<ISessionRevocationService>(sp => sp.GetRequiredService<SessionRevocationService>());
services.AddSingleton<IBloomFilterRevocationService>(sp => sp.GetRequiredService<SessionRevocationService>());
services.AddHostedService(sp => sp.GetRequiredService<SessionRevocationService>());
services.AddSingleton<Microsoft.AspNetCore.Authentication.Cookies.ITicketStore, DistributedTicketStore>();
services.AddSingleton<ISecretProtectionService, SecretProtectionService>();

builder.Services.AddAuthentication(options =>
{
    options.DefaultScheme = IdentityConstants.ApplicationScheme;
    options.DefaultSignInScheme = IdentityConstants.ExternalScheme;
})
    .AddIdentityCookies();

builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.HttpOnly = true;
    options.Cookie.Name = "ZepwireAuthSession";
    options.SlidingExpiration = true;
    // OWASP hybrid session: 30-minute server-enforced idle timeout + 8-hour absolute max lifetime.
    options.ExpireTimeSpan = TimeSpan.FromMinutes(30);

    // In development (HTTP), use SameAsRequest so cookies are not blocked.
    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
        ? CookieSecurePolicy.SameAsRequest
        : CookieSecurePolicy.Always;
    options.Cookie.SameSite = builder.Environment.IsDevelopment()
        ? SameSiteMode.Lax
        : SameSiteMode.Strict;
    options.Events.OnSigningIn = context =>
    {
        if (!context.Properties.Items.ContainsKey("login_utc"))
        {
            context.Properties.Items["login_utc"] = DateTimeOffset.UtcNow.ToString("O");
        }
        return System.Threading.Tasks.Task.CompletedTask;
    };
    options.Events.OnValidatePrincipal = context =>
    {
        // Enforce server-side absolute max session lifetime (8 hours from original sign-in).
        var maxLifetime = TimeSpan.FromHours(8);
        if (context.Properties.Items.TryGetValue("login_utc", out var loginUtcStr) &&
            DateTimeOffset.TryParse(loginUtcStr, out var loginUtc))
        {
            if (DateTimeOffset.UtcNow - loginUtc >= maxLifetime)
            {
                context.RejectPrincipal();
                return System.Threading.Tasks.Task.CompletedTask;
            }
        }
        else if (context.Properties.IssuedUtc.HasValue)
        {
            // Seed login_utc for pre-existing cookies issued before this update.
            if (DateTimeOffset.UtcNow - context.Properties.IssuedUtc.Value >= maxLifetime)
            {
                context.RejectPrincipal();
                return System.Threading.Tasks.Task.CompletedTask;
            }
            context.Properties.Items["login_utc"] = context.Properties.IssuedUtc.Value.ToString("O");
            context.ShouldRenew = true;
        }

        var revocation = context.HttpContext.RequestServices.GetService<ISessionRevocationService>();
        if (revocation != null && context.Principal != null)
        {
            var sid = context.Principal.FindFirst("sid")?.Value;
            var userId = context.Principal.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if ((!string.IsNullOrEmpty(sid) && revocation.IsRevoked(sid)) ||
                (!string.IsNullOrEmpty(userId) && revocation.IsUserSessionRevoked(userId, context.Properties.IssuedUtc)))
            {
                context.RejectPrincipal();
                return System.Threading.Tasks.Task.CompletedTask;
            }
        }
        return System.Threading.Tasks.Task.CompletedTask;
    };
    options.Events.OnRedirectToLogin = context =>
    {
        if (context.Request.Path.StartsWithSegments("/api"))
        {
            context.Response.StatusCode = Microsoft.AspNetCore.Http.StatusCodes.Status401Unauthorized;
        }
        else
        {
            context.Response.Redirect(context.RedirectUri);
        }
        return System.Threading.Tasks.Task.CompletedTask;
    };
    options.Events.OnRedirectToAccessDenied = context =>
    {
        if (context.Request.Path.StartsWithSegments("/api"))
        {
            context.Response.StatusCode = Microsoft.AspNetCore.Http.StatusCodes.Status403Forbidden;
        }
        else
        {
            context.Response.Redirect(context.RedirectUri);
        }
        return System.Threading.Tasks.Task.CompletedTask;
    };
});

builder.Services.ConfigureExternalCookie(options =>
{
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Strict;
});

services.AddIdentityCore<ZepwireUser>(options =>
{
    options.Stores.MaxLengthForKeys = 128;

    // WA-3: Password policy — enforced for an RMM platform with remote-control access.
    // Note: this applies to NEW passwords only; existing passwords are not invalidated.
    options.Password.RequiredLength = 12;
    options.Password.RequireNonAlphanumeric = true;
    options.Password.RequireDigit = true;
    options.Password.RequireLowercase = true;
    options.Password.RequireUppercase = true;
    options.Password.RequiredUniqueChars = 4;

    // WA-3: Account lockout — 5 failed attempts triggers a 15-minute lockout.
    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
    options.Lockout.MaxFailedAccessAttempts = 5;
    options.Lockout.AllowedForNewUsers = true;

    // P0-2: Require a confirmed account (e.g. verified email) before sign-in.
    // Pairs with registration no longer auto-confirming new accounts; existing
    // unconfirmed users must confirm before they can sign in.
    options.SignIn.RequireConfirmedAccount = true;
})
    .AddEntityFrameworkStores<AppDb>()
    .AddSignInManager()
    .AddDefaultTokenProviders();

// Store 2FA recovery codes as SHA-256 hashes instead of plain text in
// AspNetUserTokens (stock EF store behaviour). Registered after
// AddEntityFrameworkStores so this wins IUserStore<ZepwireUser> resolution.
services.AddScoped<IUserStore<ZepwireUser>, HashedRecoveryCodeUserStore>();

services.AddHttpContextAccessor();

services.AddScoped<IAuthorizationHandler, TwoFactorRequiredHandler>();
services.AddScoped<IAuthorizationHandler, OrganizationAdminRequirementHandler>();
services.AddScoped<IAuthorizationHandler, ServerAdminRequirementHandler>();


services.AddAuthorization(options =>
{
    options.AddPolicy(PolicyNames.TwoFactorRequired, builder =>
    {
        builder.Requirements.Add(new TwoFactorRequiredRequirement());
    });

    options.AddPolicy(PolicyNames.OrganizationAdminRequired, builder =>
    {
        builder.Requirements.Add(new OrganizationAdminRequirement());
    });

    options.AddPolicy(PolicyNames.ServerAdminRequired, builder =>
    {
        builder.Requirements.Add(new ServerAdminRequirement());
    });
});

services.AddDatabaseDeveloperPageExceptionFilter();

if (settings.UseHttpLogging)
{
    services.AddHttpLogging(options =>
    {
        options.RequestHeaders.Add("X-Forwarded-For");
        options.RequestHeaders.Add("X-Forwarded-Proto");
        options.RequestHeaders.Add("X-Forwarded-Host");
        options.RequestHeaders.Add("X-Original-For");
        options.RequestHeaders.Add("X-Original-Proto");
        options.RequestHeaders.Add("X-Original-Host");
        options.RequestHeaders.Add("Host");
    });
}

services.AddCors(options =>
{
    options.AddPolicy("TrustedOriginPolicy", corsBuilder =>
    {
        var origins = settings.TrustedCorsOrigins?.ToList() ?? new List<string>();
        if (builder.Environment.IsDevelopment())
        {
            foreach (var devOrigin in new[] { "http://localhost:3000", "http://localhost:5173", "http://localhost:5174" })
            {
                if (!origins.Contains(devOrigin))
                    origins.Add(devOrigin);
            }
        }

        corsBuilder
            .WithOrigins(origins.ToArray())
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials();
    });
});

services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.ForwardLimit = 2;

    // P0-3: Only trust X-Forwarded-* headers from explicitly configured proxies.
    // KnownProxies (settings) and the Docker gateway are added below; when neither
    // is configured, ForwardedHeadersMiddleware falls back to trusting loopback
    // only (its built-in default), so local dev keeps working without failing
    // startup — but see the warning at UseForwardedHeaders() and the LocalOnlyFilter
    // caveat there. Do not add KnownNetworks ranges here unless a setting exists
    // for them; an overly broad network would let any host in it spoof client IPs.
    if (IPAddress.TryParse(appOptions?.DockerGatewayIp, out var dockerGatewayIp))
    {
        options.KnownProxies.Add(dockerGatewayIp);
    }

    if (settings.KnownProxies is { Count: > 0 } knownProxies)
    {
        foreach (var proxy in knownProxies)
        {
            if (IPAddress.TryParse(proxy, out var ip))
            {
                options.KnownProxies.Add(ip);
            }
        }
    }
});

var signalRBuilder = services.AddSignalR(options =>
{
    options.EnableDetailedErrors = builder.Environment.IsDevelopment();
    options.MaximumReceiveMessageSize = Zepwire.Shared.AppConstants.MaxSignalRMessageSize;
})
    .AddJsonProtocol(options =>
    {
        options.PayloadSerializerOptions.PropertyNameCaseInsensitive = true;
    })
    .AddMessagePackProtocol();

var redisConn = builder.Configuration.GetConnectionString("Redis");
if (!string.IsNullOrEmpty(redisConn))
{
    var redisMultiplexer = StackExchange.Redis.ConnectionMultiplexer.Connect(redisConn);
    builder.Services.AddSingleton<StackExchange.Redis.IConnectionMultiplexer>(redisMultiplexer);

    signalRBuilder.AddStackExchangeRedis(redisConn, options =>
    {
        options.Configuration.ChannelPrefix = StackExchange.Redis.RedisChannel.Literal("Zepwire_SignalR");
    });
    builder.Services.AddStackExchangeRedisCache(options =>
    {
        options.Configuration = redisConn;
        options.InstanceName = "Zepwire_Cache_";
    });

    // Persist Data Protection keys (Identity cookies, antiforgery tokens) in
    // Redis so every server instance can decrypt tokens issued by any other
    // instance.  Without this, multi-instance deployments lose auth state.
    builder.Services.AddDataProtection()
        .PersistKeysToStackExchangeRedis(redisMultiplexer, "Zepwire_DataProtection_Keys");

    builder.Services.AddOptions<Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationOptions>(IdentityConstants.ApplicationScheme)
        .Configure<Microsoft.AspNetCore.Authentication.Cookies.ITicketStore>((cookieOpts, ticketStore) =>
        {
            cookieOpts.SessionStore = ticketStore;
        });
}
else
{
    builder.Services.AddDistributedMemoryCache();
}

// In-process memory cache for short-lived RTC signaling payloads
services.AddMemoryCache();

// Global Kestrel MaxRequestBodySize (30 MB) and FormOptions remain at framework defaults;
// dedicated upload endpoints apply explicit [RequestSizeLimit] / [RequestFormLimits].

// P1-2 (HTTP/2 Rapid Reset, CVE-2023-44487): cap concurrent HTTP/2 streams per
// connection so a client cannot open/reset streams at unbounded rate to exhaust
// the server. On net10.0 the property is Http2Limits.MaxStreamsPerConnection
// (there is no MaxConcurrentStreams / MaxStreamResetRate on Http2Limits in
// net10.0 either — those names arrived with later Kestrel APIs); it defaults to 100,
// set explicitly here so the limit is intentional and auditable. All other
// limits keep their framework defaults.
builder.WebHost.ConfigureKestrel(serverOptions =>
{
    serverOptions.Limits.Http2.MaxStreamsPerConnection = 100;
});

services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    static string GetClientIpKey(HttpContext context) =>
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown";

    options.AddPolicy(RatePolicyNames.Login, context =>
        RateLimitPartition.GetFixedWindowLimiter(GetClientIpKey(context), _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 5,
            Window = TimeSpan.FromSeconds(60),
            QueueLimit = 0
        }));

    options.AddPolicy(RatePolicyNames.Register, context =>
        RateLimitPartition.GetFixedWindowLimiter(GetClientIpKey(context), _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 5,
            Window = TimeSpan.FromMinutes(10),
            QueueLimit = 0
        }));

    options.AddPolicy(RatePolicyNames.Scripting, context =>
        RateLimitPartition.GetFixedWindowLimiter(GetClientIpKey(context), _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 60,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        }));

    options.AddPolicy(RatePolicyNames.FileUpload, context =>
        RateLimitPartition.GetFixedWindowLimiter(GetClientIpKey(context), _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 20,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        }));

    options.AddPolicy(RatePolicyNames.RemoteControl, context =>
        RateLimitPartition.GetFixedWindowLimiter(GetClientIpKey(context), _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 30,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        }));

    options.AddPolicy(RatePolicyNames.RtcSignal, context =>
        RateLimitPartition.GetFixedWindowLimiter(GetClientIpKey(context), _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 100,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        }));

    options.AddPolicy(RatePolicyNames.PublicSupport, context =>
        RateLimitPartition.GetFixedWindowLimiter(GetClientIpKey(context), _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 5,
            Window = TimeSpan.FromMinutes(5),
            QueueLimit = 0
        }));

    options.AddPolicy(RatePolicyNames.MdmProtocol, context =>
        RateLimitPartition.GetFixedWindowLimiter(GetClientIpKey(context), _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 120,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        }));

    options.AddConcurrencyLimiter(RatePolicyNames.AgentUpdateDownloads, clOptions =>
    {
        clOptions.QueueLimit = int.MaxValue;

        clOptions.PermitLimit =
            settings.MaxConcurrentUpdates <= 0 ?
                10 :
                settings.MaxConcurrentUpdates;
    });
});

services.AddResponseCompression(options =>
{
    options.EnableForHttps = true;
    options.Providers.Add<BrotliCompressionProvider>();
    options.Providers.Add<GzipCompressionProvider>();
    options.MimeTypes = ResponseCompressionDefaults.MimeTypes.Concat(
        new[] { "application/json", "application/problem+json" });
});

services.Configure<BrotliCompressionProviderOptions>(options =>
{
    options.Level = CompressionLevel.Fastest;
});

services.Configure<GzipCompressionProviderOptions>(options =>
{
    options.Level = CompressionLevel.Fastest;
});

services.AddHttpClient();
services.AddLogging();
services.AddScoped<IEmailSender, EmailSender>();
// Temporarily bypassed EmailSenderFake in development to allow testing real SMTP configurations
services.AddScoped<IEmailSender<ZepwireUser>, EmailSenderEx>();
services.AddScoped<IEmailSenderEx, EmailSenderEx>();
services.AddSingleton<IAppDbFactory, AppDbFactory>();
services.AddTransient<IDataService, DataService>();
services.AddTransient<IDeviceDataService>(sp => sp.GetRequiredService<IDataService>());
services.AddTransient<IUserDataService>(sp => sp.GetRequiredService<IDataService>());
services.AddTransient<IAlertDataService>(sp => sp.GetRequiredService<IDataService>());
services.AddTransient<IScriptDataService>(sp => sp.GetRequiredService<IDataService>());
services.AddTransient<IOrganizationDataService>(sp => sp.GetRequiredService<IDataService>());
services.AddSingleton<IObjectStorageService, LocalObjectStorageService>();
services.AddScoped<ApiAuthorizationFilter>();
services.AddScoped<LocalOnlyFilter>();
services.AddScoped<ExpiringTokenFilter>();
services.AddHostedService<DataCleanupService>();
services.AddHostedService<PatchCleanupService>();
services.AddHostedService<BackupService>();
services.AddSingleton<TelemetryIngestionService>();
services.AddHostedService<TelemetryWriterService>();
services.AddHostedService<ScriptScheduler>();
services.AddSingleton<IJobQueue, ChannelJobQueue>();
services.AddHostedService<ScriptDispatchJobWorker>();
services.AddHostedService<TerminalResultRouter>();
services.AddHostedService<AlertMonitoringService>();
services.AddSingleton<IWebhookDispatcherService, WebhookDispatcherService>();
services.AddHostedService(provider => (WebhookDispatcherService)provider.GetRequiredService<IWebhookDispatcherService>());
services.AddSingleton<IRemediationDispatcherService, RemediationDispatcherService>();
services.AddHostedService(provider => (RemediationDispatcherService)provider.GetRequiredService<IRemediationDispatcherService>());
services.AddSingleton<ISoftwareTemplateCatalogService, SoftwareTemplateCatalogService>();
services.AddHostedService(provider => (SoftwareTemplateCatalogService)provider.GetRequiredService<ISoftwareTemplateCatalogService>());
services.AddSingleton<ISelfServiceWorkflowService, SelfServiceWorkflowService>();
services.AddSingleton<IUpgradeService, UpgradeService>();
services.AddScoped<IToastService, ToastService>();
services.AddScoped<IModalService, ModalService>();
services.AddScoped<IJsInterop, JsInterop>();
services.AddScoped<ICircuitConnection, CircuitConnection>();
services.AddScoped<ILoaderService, LoaderService>();
services.AddScoped(x => (CircuitHandler)x.GetRequiredService<ICircuitConnection>());
services.AddSingleton<ICircuitManager>(sp => new CircuitManager(
    sp.GetRequiredService<Microsoft.Extensions.Caching.Distributed.IDistributedCache>(),
    sp.GetService<StackExchange.Redis.IConnectionMultiplexer>()));
services.AddScoped<IAlertService, AlertService>();
services.AddScoped<IAuthService, AuthService>();
services.AddScoped<ITenantContext, TenantContext>();
services.AddScoped<ISelectedCardsStore, SelectedCardsStore>();
services.AddScoped<IExpiringTokenService, ExpiringTokenService>();
services.AddScoped<IScriptScheduleDispatcher, ScriptScheduleDispatcher>();
services.AddSingleton<IOtpProvider, OtpProvider>();
services.AddSingleton<IEmbeddedServerDataProvider, EmbeddedServerDataProvider>();
if (OperatingSystem.IsWindows())
    services.AddSingleton<IMsiPatcherService, MsiPatcherService>();
else
    services.AddSingleton<IMsiPatcherService, MsiPatcherServiceUnsupported>();
services.AddSingleton<ILogsManager, LogsManager>();
services.AddScoped<IThemeProvider, ThemeProvider>();
services.AddScoped<IChatSessionStore, ChatSessionStore>();
services.AddScoped<ITerminalStore, TerminalStore>();
services.AddScoped<ViewerAuthorizationFilter>();
services.AddSingleton(WeakReferenceMessenger.Default);
services.AddSingleton<ISessionRecordingSink, SessionRecordingSink>();
builder.Services.Configure<Zepwire.Server.Services.Storage.ObjectStorageOptions>(
    builder.Configuration.GetSection(Zepwire.Server.Services.Storage.ObjectStorageOptions.SectionName));
services.AddSingleton<Zepwire.Server.Services.Storage.IObjectStorage, Zepwire.Server.Services.Storage.SettingsBackedObjectStorage>();
services.AddSingleton<Zepwire.Server.Services.Relay.IRelayTokenMinter, Zepwire.Server.Services.Relay.RelayTokenMinter>();
services.AddSingleton<Zepwire.Server.Services.Relay.IRelayRegistryReader>(sp => new Zepwire.Server.Services.Relay.RelayRegistryReader(
    sp.GetRequiredService<Microsoft.Extensions.Caching.Distributed.IDistributedCache>(),
    sp.GetRequiredService<ILogger<Zepwire.Server.Services.Relay.RelayRegistryReader>>(),
    sp.GetService<StackExchange.Redis.IConnectionMultiplexer>()));
services.AddSingleton<Zepwire.Server.Services.Relay.IRelaySelectionService, Zepwire.Server.Services.Relay.RelaySelectionService>();
services.AddSingleton<IDesktopStreamCache, DesktopStreamCache>();
services.AddSingleton<IRemoteControlSessionCache>(sp => new RemoteControlSessionCache(
    sp.GetRequiredService<ISystemTime>(),
    sp.GetRequiredService<ILogger<RemoteControlSessionCache>>(),
    sp.GetRequiredService<Microsoft.Extensions.Caching.Distributed.IDistributedCache>(),
    sp.GetService<StackExchange.Redis.IConnectionMultiplexer>()));
services.AddSingleton<IServerInstanceInfo, ServerInstanceInfo>();
services.AddSingleton<ISystemTime, SystemTime>();
services.AddSingleton<IAgentHubSessionCache, AgentHubSessionCache>();
services.AddSingleton<MdmService>();
services.AddHostedService<RemoteControlSessionCleaner>();
services.AddHostedService<RemoteControlSessionReconnector>();

// Health checks: DB reachability always; Redis + SignalR backplane when
// Redis is configured (multi-instance deployments).
services.AddHealthChecks()
    .AddDbContextCheck<AppDb>("database", tags: ["core"])
    .AddCheck<RedisHealthCheck>("redis", tags: ["core"], failureStatus: HealthStatus.Degraded);

builder.Services.AddOpenApi();

var app = builder.Build();

// Ensure dynamic schema columns exist in SQLite/SQL databases
try
{
    using var scope = app.Services.CreateScope();
    var dbFactory = scope.ServiceProvider.GetRequiredService<IAppDbFactory>();
    using var db = dbFactory.GetContext();
    try
    {
        db.Database.ExecuteSqlRaw("ALTER TABLE Organizations ADD COLUMN IsMspAccount INTEGER NOT NULL DEFAULT 0;");
    }
    catch { /* Column already exists */ }
    try
    {
        db.Database.ExecuteSqlRaw("ALTER TABLE Organizations ADD COLUMN ParentOrganizationId TEXT NULL;");
    }
    catch { /* Column already exists */ }
    try
    {
        db.Database.ExecuteSqlRaw("ALTER TABLE SelfServiceApps ADD COLUMN TargetOS TEXT NULL DEFAULT 'All';");
    }
    catch { /* Column already exists */ }
    try
    {
        db.Database.ExecuteSqlRaw("ALTER TABLE SelfServiceApps ADD COLUMN TargetArchitecture TEXT NULL DEFAULT 'All';");
    }
    catch { /* Column already exists */ }
    try
    {
        db.Database.ExecuteSqlRaw(@"CREATE TABLE IF NOT EXISTS MdmConfigs (
            ID TEXT PRIMARY KEY,
            OrganizationID TEXT NULL,
            PushCertP12Base64 TEXT NULL,
            PushCertPassword TEXT NULL,
            PushTopic TEXT NULL,
            PushCertSubject TEXT NULL,
            PushCertExpiresAt TEXT NULL,
            IdentityCaP12Base64 TEXT NULL,
            IdentityCaPassword TEXT NULL,
            UpdatedAt TEXT NOT NULL
        );");
        db.Database.ExecuteSqlRaw(@"CREATE TABLE IF NOT EXISTS MdmDevices (
            UDID TEXT PRIMARY KEY,
            OrganizationID TEXT NULL,
            SerialNumber TEXT NULL,
            DeviceName TEXT NULL,
            ModelName TEXT NULL,
            Model TEXT NULL,
            OSVersion TEXT NULL,
            BuildVersion TEXT NULL,
            PushMagic TEXT NULL,
            DeviceTokenBase64 TEXT NULL,
            UnlockTokenBase64 TEXT NULL,
            FileVaultEnabled INTEGER NOT NULL DEFAULT 0,
            FileVaultRecoveryKey TEXT NULL,
            Status TEXT NOT NULL DEFAULT 'Enrolled',
            EnrolledAt TEXT NOT NULL,
            LastCheckIn TEXT NOT NULL
        );");
        db.Database.ExecuteSqlRaw(@"CREATE TABLE IF NOT EXISTS MdmCommands (
            ID TEXT PRIMARY KEY,
            MdmDeviceUDID TEXT NOT NULL,
            OrganizationID TEXT NULL,
            RequestType TEXT NOT NULL,
            DisplayLabel TEXT NOT NULL,
            PayloadXml TEXT NOT NULL,
            Status TEXT NOT NULL DEFAULT 'Pending',
            ErrorMessage TEXT NULL,
            CreatedAt TEXT NOT NULL,
            CompletedAt TEXT NULL
        );");
    }
    catch { /* Tables already exist */ }
    try { db.Database.ExecuteSqlRaw("ALTER TABLE MdmConfigs ADD COLUMN AutoPushPppcOnEnroll INTEGER NOT NULL DEFAULT 1;"); } catch { }
    try { db.Database.ExecuteSqlRaw("ALTER TABLE MdmDevices ADD COLUMN InstalledProfilesJson TEXT NULL;"); } catch { }
    try { db.Database.ExecuteSqlRaw("ALTER TABLE MdmDevices ADD COLUMN AvailableUpdatesJson TEXT NULL;"); } catch { }
    try { db.Database.ExecuteSqlRaw("ALTER TABLE MdmDevices ADD COLUMN SipEnabled INTEGER NULL;"); } catch { }
    try { db.Database.ExecuteSqlRaw("ALTER TABLE MdmDevices ADD COLUMN IsSupervised INTEGER NULL;"); } catch { }
    try { db.Database.ExecuteSqlRaw("ALTER TABLE MdmDevices ADD COLUMN ActivationLockManageable INTEGER NULL;"); } catch { }
    try { db.Database.ExecuteSqlRaw("ALTER TABLE MdmDevices ADD COLUMN AvailableDeviceCapacityGb REAL NULL;"); } catch { }
    try { db.Database.ExecuteSqlRaw("ALTER TABLE MdmDevices ADD COLUMN TotalDeviceCapacityGb REAL NULL;"); } catch { }
    try { db.Database.ExecuteSqlRaw("ALTER TABLE MdmDevices ADD COLUMN UsersJson TEXT NULL;"); } catch { }
    try { db.Database.ExecuteSqlRaw("ALTER TABLE MdmDevices ADD COLUMN InstalledAppsJson TEXT NULL;"); } catch { }
    try { db.Database.ExecuteSqlRaw("ALTER TABLE MdmDevices ADD COLUMN ManagedAppsJson TEXT NULL;"); } catch { }
    try { db.Database.ExecuteSqlRaw("ALTER TABLE MdmDevices ADD COLUMN InstalledCertsJson TEXT NULL;"); } catch { }
    try { db.Database.ExecuteSqlRaw("ALTER TABLE MdmDevices ADD COLUMN ActivationLockBypassCode TEXT NULL;"); } catch { }
    try
    {
        db.Database.ExecuteSqlRaw(@"CREATE TABLE IF NOT EXISTS MdmPolicyTemplates (
            ID TEXT PRIMARY KEY,
            OrganizationID TEXT NULL,
            Name TEXT NOT NULL,
            PolicyType TEXT NOT NULL,
            PayloadJson TEXT NOT NULL DEFAULT '{}',
            AutoApplyOnEnroll INTEGER NOT NULL DEFAULT 0,
            CreatedAt TEXT NOT NULL,
            UpdatedAt TEXT NOT NULL
        );");
    }
    catch { }
}
catch (Exception ex)
{
    app.Logger.LogWarning(ex, "Database schema check completed.");
}

app.UseForwardedHeaders();

if (settings.KnownProxies is not { Count: > 0 } &&
    string.IsNullOrWhiteSpace(appOptions?.DockerGatewayIp))
{
    // P0-3: Warn (do not fail startup — local dev must keep working) when no
    // proxy is explicitly trusted. In this state ForwardedHeadersMiddleware
    // trusts only loopback proxies by default, so X-Forwarded-For from a real
    // reverse proxy is ignored and client-IP attribution reflects the direct
    // connection. Configure KnownProxies (or DockerGatewayIp) behind a proxy.
    //
    // Caveat for LocalOnlyFilter: it checks Connection.RemoteIpAddress for
    // loopback. Behind a loopback reverse proxy (e.g. nginx on the same host),
    // RemoteIpAddress is loopback for every proxied request, so LocalOnlyFilter
    // would admit remote clients via that proxy. Only expose LocalOnlyFilter
    // endpoints directly / on loopback, or ensure the proxy itself restricts them.
    app.Logger.LogWarning(
        "ForwardedHeaders is enabled but no known proxies are configured (KnownProxies/DockerGatewayIp unset). " +
        "X-Forwarded-For/Proto will only be trusted from loopback; behind a reverse proxy, " +
        "client IP attribution (rate limiting, bans, audit logs) will only reflect the direct connection. " +
        "Configure KnownProxies or DockerGatewayIp for proxied deployments.");
}

// Meaningful 413 Payload Too Large error response
app.Use(async (context, next) =>
{
    try
    {
        await next();
    }
    catch (BadHttpRequestException ex) when (ex.StatusCode == StatusCodes.Status413PayloadTooLarge || ex.StatusCode == 413)
    {
        context.Response.StatusCode = StatusCodes.Status413PayloadTooLarge;
        context.Response.ContentType = "application/json";
        await context.Response.WriteAsJsonAsync(new
        {
            error = $"File too large. Maximum allowed size is {Zepwire.Shared.AppConstants.MaxUploadFileSize / 1_073_741_824:0.#} GB."
        });
    }
});

app.UseRateLimiter();

app.Use(async (context, next) =>
{
    var path = context.Request.Path.Value ?? string.Empty;
    var method = context.Request.Method;

    if (path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase) && 
        !HttpMethods.IsGet(method) && 
        !HttpMethods.IsOptions(method) && 
        !HttpMethods.IsHead(method))
    {
        var isPublicAuthRoute = path.Equals("/api/Login", StringComparison.OrdinalIgnoreCase) ||
                                path.Equals("/api/Login/Register", StringComparison.OrdinalIgnoreCase) ||
                                path.Equals("/api/Login/VerifyResetEmail", StringComparison.OrdinalIgnoreCase) ||
                                path.Equals("/api/Devices/enroll", StringComparison.OrdinalIgnoreCase) ||
                                path.Equals("/api/Mdm/checkin", StringComparison.OrdinalIgnoreCase) ||
                                path.Equals("/api/Mdm/server", StringComparison.OrdinalIgnoreCase);

        if (!isPublicAuthRoute)
        {
            var hasXRequestedWith = context.Request.Headers.TryGetValue("X-Requested-With", out var requestWith) &&
                                    string.Equals(requestWith.ToString(), "XMLHttpRequest", StringComparison.OrdinalIgnoreCase);

            if (!hasXRequestedWith)
            {
                var hasAuthCookie = context.Request.Cookies.ContainsKey("ZepwireAuthSession");
                var hasNonCookieToken =
                    !hasAuthCookie &&
                    ((context.Request.Headers.TryGetValue(Zepwire.Shared.AppConstants.ApiKeyHeaderName, out var apiKeyVal) &&
                      !string.IsNullOrWhiteSpace(apiKeyVal)) ||
                     (context.Request.Headers.TryGetValue(Zepwire.Shared.AppConstants.ExpiringTokenHeaderName, out var expVal) &&
                      !string.IsNullOrWhiteSpace(expVal)) ||
                     (context.Request.Headers.TryGetValue(Zepwire.Shared.AppConstants.DeviceVerificationTokenHeaderName, out var devTokVal) &&
                      !string.IsNullOrWhiteSpace(devTokVal)));

                if (!hasNonCookieToken)
                {
                    context.Response.StatusCode = (int)HttpStatusCode.BadRequest;
                    await context.Response.WriteAsync("Bad Request - CSRF validation failed. Missing X-Requested-With header.");
                    return;
                }
            }
        }
    }

    await next();
});

if (settings.UseHttpLogging)
{
    app.UseHttpLogging();
}

if (app.Environment.IsDevelopment())
{
    app.UseDeveloperExceptionPage();
    app.UseMigrationsEndPoint();
}
else
{
    app.UseExceptionHandler(exceptionApp =>
    {
        exceptionApp.Run(async context =>
        {
            var correlationId = context.Response.Headers["X-Correlation-ID"].FirstOrDefault()
                ?? context.Request.Headers["X-Correlation-ID"].FirstOrDefault()
                ?? context.TraceIdentifier;

            context.Response.Headers["X-Correlation-ID"] = correlationId;

            var path = context.Request.Path.Value ?? string.Empty;
            var exceptionFeature = context.Features.Get<Microsoft.AspNetCore.Diagnostics.IExceptionHandlerPathFeature>();
            var ex = exceptionFeature?.Error;

            var logger = context.RequestServices.GetService<ILogger<Program>>() ?? app.Logger;
            logger.LogError(ex, "Unhandled exception on {Method} {Path}. CorrelationId: {CorrelationId}", 
                context.Request.Method, path, correlationId);

            if (path.StartsWith("/api", StringComparison.OrdinalIgnoreCase) || 
                context.Request.Headers.Accept.Any(a => a?.Contains("application/json") == true))
            {
                context.Response.StatusCode = StatusCodes.Status500InternalServerError;
                context.Response.ContentType = "application/problem+json";

                var problem = new
                {
                    type = "https://tools.ietf.org/html/rfc7807",
                    title = "An internal server error occurred.",
                    status = StatusCodes.Status500InternalServerError,
                    detail = app.Environment.IsDevelopment() ? ex?.Message : "An unexpected error occurred processing your request.",
                    instance = path,
                    correlationId = correlationId,
                    timestamp = DateTime.UtcNow
                };

                await context.Response.WriteAsJsonAsync(problem);
            }
            else
            {
                context.Response.Redirect("/Error");
            }
        });
    });

    if (settings.UseHsts)
    {
        app.UseHsts();
    }
    if (settings.RedirectToHttps)
    {
        app.UseHttpsRedirection();
    }
}

if (app.Environment.IsDevelopment() || settings.EnableSwaggerInProduction)
{
    if (!app.Environment.IsDevelopment())
    {
        // F-14: production OpenAPI requires an authenticated server-admin session.
        app.Use(async (context, next) =>
        {
            if (context.Request.Path.StartsWithSegments("/openapi"))
            {
                var dataService = context.RequestServices.GetService<IDataService>();
                var userName = context.User.Identity?.Name;
                if (dataService is null || string.IsNullOrWhiteSpace(userName) || context.User.Identity?.IsAuthenticated != true)
                {
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    return;
                }

                var userResult = await dataService.GetUserByName(userName);
                if (!userResult.IsSuccess || userResult.Value is null || !userResult.Value.IsServerAdmin)
                {
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    return;
                }
            }

            await next();
        });
    }

    app.MapOpenApi();
}

app.UseResponseCompression();

ConfigureStaticFiles();

app.UseRouting();

// P1-4: API responses must not be stored by shared/intermediary caches.
// Set before next() so endpoints execute afterwards; only set when no
// Cache-Control is already present so explicit endpoint values win.
app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/api") &&
        !context.Response.Headers.ContainsKey("Cache-Control"))
    {
        context.Response.Headers.CacheControl = "no-store";
    }

    await next();
});

app.Use(async (context, next) =>
{
    context.Response.Headers["X-Frame-Options"] = "SAMEORIGIN";
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    context.Response.Headers["X-Permitted-Cross-Domain-Policies"] = "none";
    context.Response.Headers["Permissions-Policy"] = "accelerometer=(), camera=(), geolocation=(), microphone=(), display-capture=(self)";

    if (context.Request.IsHttps)
    {
        context.Response.Headers["Strict-Transport-Security"] = "max-age=31536000; includeSubDomains";
    }

    // Content-Security-Policy compatible with the SPA, the /Viewer iframe
    // (RemoteControlView embeds it same-origin), SignalR websockets, and the
    // xterm terminal.  Inline styles are required by the viewer/xterm markup;
    // scripts must be self-hosted (no inline script tags, no CDNs).
    context.Response.Headers["Content-Security-Policy"] =
        "default-src 'self'; " +
        "script-src 'self'; " +
        "style-src 'self' 'unsafe-inline' https://fonts.googleapis.com; " +
        "img-src 'self' data: blob:; " +
        "font-src 'self' data: https://fonts.gstatic.com; " +
        "connect-src 'self' ws: wss:; " +
        "media-src 'self' blob:; " +
        "frame-src 'self'; " +
        "frame-ancestors 'self'; " +
        "object-src 'none'; " +
        "base-uri 'self'; " +
        "form-action 'self'";

    var correlationId = context.Request.Headers["X-Correlation-ID"].FirstOrDefault() ?? Guid.NewGuid().ToString();
    context.Response.Headers["X-Correlation-ID"] = correlationId;
    using (Serilog.Context.LogContext.PushProperty("CorrelationId", correlationId))
    {
        await next();
    }
});

app.UseCors("TrustedOriginPolicy");
app.UseAuthentication();
app.UseAuthorization();

// Tenant activation: after authentication (HttpContext.User populated) and
// routing, before endpoints execute. Wraps the rest of the pipeline in
// tenantContext.BeginScope(user.OrganizationID) so AppDb query filters
// restrict to the caller's tenant. Unauthenticated/agent/background paths
// stay unrestricted (null tenant). See TenantContextMiddleware remarks
// (incl. the SignalR hub limitation).
app.UseMiddleware<TenantContextMiddleware>();

app.UseAntiforgery();


app.MapRazorPages();
app.MapHub<DesktopHub>("/hubs/desktop");
app.MapHub<ViewerHub>("/hubs/viewer");
app.MapHub<AgentHub>("/hubs/service");
app.MapControllers();

// Liveness/readiness for load balancers and orchestrators: returns 200
// when DB (and Redis, when configured) are reachable, 503 otherwise.
// While draining (host shutting down) readiness fails so the load balancer
// stops routing new connections to this instance during a rolling restart.
var instanceInfo = app.Services.GetRequiredService<IServerInstanceInfo>();
app.Lifetime.ApplicationStopping.Register(() =>
{
    instanceInfo.BeginDrain();
    app.Logger.LogWarning(
        "Server instance {InstanceId} is draining: no new remote sessions will be accepted.",
        instanceInfo.InstanceId);
});
app.MapHealthChecks("/health", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
{
    Predicate = _ => !instanceInfo.IsDraining
});

app.MapGet("/Viewer", async context =>
{
    var isAuthenticated = context.User.Identity?.IsAuthenticated == true;
    var hasOtpOrSession = context.Request.Query.ContainsKey("otp") ||
                          context.Request.Query.ContainsKey("sessionId") ||
                          context.Request.Query.ContainsKey("accessKey");

    if (!isAuthenticated && !hasOtpOrSession)
    {
        context.Response.Redirect("/");
        return;
    }

    context.Response.ContentType = "text/html";
    await context.Response.SendFileAsync(Path.Combine(app.Environment.WebRootPath, "Viewer.html"));
});

app.MapFallbackToFile("index.html");



using (var scope = app.Services.CreateScope())
{
    var dataService = scope.ServiceProvider.GetRequiredService<IDataService>();

    await dataService.SetAllDevicesNotOnline();
    await dataService.CleanupOldRecords();
}

await app.RunAsync();

void ConfigureStaticFiles()
{
    var provider = new FileExtensionContentTypeProvider();
    provider.Mappings["."] = "application/octet-stream";
    provider.Mappings[".ps1"] = "application/octet-stream";
    provider.Mappings[".sh"] = "application/octet-stream";
    provider.Mappings[".plist"] = "application/octet-stream";
    provider.Mappings[".exe"] = "application/octet-stream";
    provider.Mappings[".msi"] = "application/octet-stream";
    provider.Mappings[".dmg"] = "application/octet-stream";
    provider.Mappings[".pkg"] = "application/octet-stream";
    provider.Mappings[".deb"] = "application/octet-stream";
    provider.Mappings[".rpm"] = "application/octet-stream";
    provider.Mappings[".sh"] = "application/octet-stream";
    provider.Mappings[".tar"] = "application/octet-stream";
    provider.Mappings[".gz"] = "application/octet-stream";
    provider.Mappings[".dll"] = "application/octet-stream";
    provider.Mappings[".appimage"] = "application/octet-stream";
    provider.Mappings[".zip"] = "application/octet-stream";
    provider.Mappings[".config"] = "application/octet-stream";
    
    app.UseStaticFiles(new StaticFileOptions()
    {
        ContentTypeProvider = provider,
        ServeUnknownFileTypes = false,
        // P1-4: Vite emits content-hashed assets under /assets/ — cache them
        // immutably for a year. Everything else (index.html, Viewer.html, etc.)
        // must revalidate so deploys take effect immediately.
        OnPrepareResponse = context =>
        {
            var path = context.Context.Request.Path.Value ?? string.Empty;
            context.Context.Response.Headers.CacheControl =
                path.StartsWith("/assets/", StringComparison.OrdinalIgnoreCase)
                    ? "public, max-age=31536000, immutable"
                    : "no-cache";
        }
    });

    // Needed for Let's Encrypt.
    if (Directory.Exists(Path.Combine(app.Environment.ContentRootPath, ".well-known")))
    {
        app.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = new PhysicalFileProvider(Path.Combine(app.Environment.ContentRootPath, @".well-known")),
            RequestPath = new PathString("/.well-known"),
            ServeUnknownFileTypes = true,
            OnPrepareResponse = context =>
                context.Context.Response.Headers.CacheControl = "no-cache"
        });
    }
}

void ConfigureSerilog(WebApplicationBuilder webAppBuilder, SettingsModel settings)
{
    try
    {
        var dataRetentionDays = settings.DataRetentionInDays;
        if (dataRetentionDays <= 0)
        {
            dataRetentionDays = 7;
        }

        var logPath = LogsManager.DefaultLogsDirectory;

        void ApplySharedLoggerConfig(LoggerConfiguration loggerConfiguration)
        {
            loggerConfiguration
                .Enrich.FromLogContext()
                .Enrich.WithThreadId()
                .Enrich.With(new PiiMaskingEnricher())
                .WriteTo.Console(outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {Message:lj} {Properties}{NewLine}{Exception}")
                .WriteTo.File($"{logPath}/Zepwire_Server.log",
                    rollingInterval: RollingInterval.Day,
                    retainedFileTimeLimit: TimeSpan.FromDays(dataRetentionDays),
                    outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {Message:lj} {Properties}{NewLine}{Exception}",
                    shared: true);
        }

        // https://github.com/serilog/serilog-aspnetcore#two-stage-initialization
        var loggerConfig = new LoggerConfiguration();
        ApplySharedLoggerConfig(loggerConfig);
        Log.Logger = loggerConfig.CreateBootstrapLogger();

        builder.Host.UseSerilog((context, services, configuration) =>
        {
            configuration
                .ReadFrom.Configuration(context.Configuration)
                .ReadFrom.Services(services);

            ApplySharedLoggerConfig(configuration);
        });
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Failed to configure Serilog file logging.  Error: {ex.Message}");
    }
}

class PiiMaskingEnricher : Serilog.Core.ILogEventEnricher
{
    public void Enrich(Serilog.Events.LogEvent logEvent, Serilog.Core.ILogEventPropertyFactory propertyFactory)
    {
        var keysToMask = new System.Collections.Generic.List<string>();
        foreach (var prop in logEvent.Properties)
        {
            if (prop.Key.Contains("password", StringComparison.OrdinalIgnoreCase) ||
                prop.Key.Contains("token", StringComparison.OrdinalIgnoreCase) ||
                prop.Key.Contains("secret", StringComparison.OrdinalIgnoreCase) ||
                prop.Key.Contains("key", StringComparison.OrdinalIgnoreCase))
            {
                keysToMask.Add(prop.Key);
            }
        }
        foreach (var key in keysToMask)
        {
            logEvent.AddOrUpdateProperty(propertyFactory.CreateProperty(key, "***MASKED***"));
        }
    }
}

public partial class Program { }