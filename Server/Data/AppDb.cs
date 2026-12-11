using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Zepwire.Server.Converters;
using Zepwire.Server.Services;
using Zepwire.Shared.Entities;
using Zepwire.Shared.Models;
using System.Text.Json;

namespace Zepwire.Server.Data;

public class AppDb : IdentityDbContext
{
    private static readonly ValueComparer<string[]> _stringArrayComparer = new(
                (a, b) => (a ?? Array.Empty<string>()).SequenceEqual(b ?? Array.Empty<string>()),
                c => c.Aggregate(0, (a, b) => HashCode.Combine(a, b.GetHashCode())),
                c => c.ToArray());

    private readonly IWebHostEnvironment _hostEnv;
    private readonly ITenantContext _tenantContext;

    // tenantContext is optional so design-time construction (no DI) compiles
    // unchanged and gets NullTenantContext (unrestricted). DI-resolved
    // contexts (AddDbContext<T> via the provider subclasses) and
    // AppDbFactory-resolved contexts receive the real scoped TenantContext;
    // TenantContextMiddleware sets its ambient value per request.
    public AppDb(IWebHostEnvironment hostEnvironment, ITenantContext? tenantContext = null)
    {
        _hostEnv = hostEnvironment;
        _tenantContext = tenantContext ?? NullTenantContext.Instance;
    }

    public DbSet<Alert> Alerts { get; set; }
    public DbSet<AlertRecipient> AlertRecipients { get; set; }

    public DbSet<ApiToken> ApiTokens { get; set; }
    public DbSet<BrandingInfo> BrandingInfos { get; set; }
    public DbSet<DeviceGroup> DeviceGroups { get; set; }
    public DbSet<Device> Devices { get; set; }
    public DbSet<PendingDeviceRequest> PendingDeviceRequests { get; set; }
    public DbSet<InviteLink> InviteLinks { get; set; }
    public DbSet<KeyValueRecord> KeyValueRecords { get; set; }
    public DbSet<Organization> Organizations { get; set; }
    public DbSet<SavedScript> SavedScripts { get; set; }
    public DbSet<ScriptResult> ScriptResults { get; set; }
    public DbSet<ScriptRun> ScriptRuns { get; set; }
    public DbSet<ScriptSchedule> ScriptSchedules { get; set; }
    public DbSet<SharedFile> SharedFiles { get; set; }
    public new DbSet<ZepwireUser> Users { get; set; }
    public DbSet<SelfServiceApp> SelfServiceApps { get; set; }
    public DbSet<WebhookEndpoint> WebhookEndpoints { get; set; }
    public DbSet<WebhookDelivery> WebhookDeliveries { get; set; }
    public DbSet<RemediationPolicy> RemediationPolicies { get; set; }
    public DbSet<DevicePatch> DevicePatches { get; set; }
    public DbSet<DeviceSoftware> DeviceSoftware { get; set; }
    public DbSet<Activity> Activities { get; set; }
    public DbSet<MaintenanceLog> MaintenanceLogs { get; set; }
    public DbSet<TeamMember> TeamMembers { get; set; }
    public DbSet<DeviceSecurityPosture> DeviceSecurityPostures { get; set; } = null!;
    public DbSet<DeviceNetworkDiagnostics> DeviceNetworkDiagnostics { get; set; } = null!;
    public DbSet<QueuedCommand> QueuedCommands { get; set; } = null!;
    public DbSet<MdmConfig> MdmConfigs { get; set; } = null!;
    public DbSet<MdmDevice> MdmDevices { get; set; } = null!;
    public DbSet<MdmCommand> MdmCommands { get; set; } = null!;
    public DbSet<MdmPolicyTemplate> MdmPolicyTemplates { get; set; } = null!;

    protected override void OnConfiguring(DbContextOptionsBuilder options)
    {
        options.ConfigureWarnings(x => x.Ignore(RelationalEventId.MultipleCollectionIncludeWarning));
        options.LogTo((message) => System.Diagnostics.Debug.Write(message));

        if (_hostEnv.IsDevelopment())
        {
            options.EnableDetailedErrors();
            options.EnableSensitiveDataLogging();
        }
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        // Tenant query filters (follow-up #5, replaces the old P2-4 note).
        // Each tenant-owned entity below is filtered to the ambient tenant:
        //   e => _tenantContext.CurrentOrganizationId == null
        //        || e.OrganizationID == _tenantContext.CurrentOrganizationId
        // Null tenant = unrestricted (background/agent/system paths and
        // unauthenticated requests). TenantContextMiddleware wraps each
        // authenticated HTTP request in
        // tenantContext.BeginScope(user.OrganizationID), so these filters
        // restrict queries to the caller's tenant as a safety net on top of
        // the explicit per-query OrganizationID predicates in DataService,
        // which remain the primary enforcement.
        //
        // EF caveat: query filters capture this context instance, and EF
        // caches the model per context type. This works because TenantContext
        // is backed by a static AsyncLocal (see TenantContext.cs), so any
        // captured instance reads the same ambient value; the scoped instance
        // must still live for the DbContext lifetime (normal DI behavior).
        // Entities whose OrganizationID is nullable (SavedScript, SharedFile,
        // SelfServiceApp) simply never match a non-null tenant when null.
        // ZepwireUser.OrganizationID is non-nullable string in the entity, so
        // the same comparison applies safely.
        builder.Entity<Device>().HasQueryFilter(e => _tenantContext.CurrentOrganizationId == null || e.OrganizationID == _tenantContext.CurrentOrganizationId);
        builder.Entity<DeviceGroup>().HasQueryFilter(e => _tenantContext.CurrentOrganizationId == null || e.OrganizationID == _tenantContext.CurrentOrganizationId);
        builder.Entity<Alert>().HasQueryFilter(e => _tenantContext.CurrentOrganizationId == null || e.OrganizationID == _tenantContext.CurrentOrganizationId);
        builder.Entity<SavedScript>().HasQueryFilter(e => _tenantContext.CurrentOrganizationId == null || e.OrganizationID == _tenantContext.CurrentOrganizationId);
        builder.Entity<ScriptRun>().HasQueryFilter(e => _tenantContext.CurrentOrganizationId == null || e.OrganizationID == _tenantContext.CurrentOrganizationId);
        builder.Entity<ScriptSchedule>().HasQueryFilter(e => _tenantContext.CurrentOrganizationId == null || e.OrganizationID == _tenantContext.CurrentOrganizationId);
        builder.Entity<ScriptResult>().HasQueryFilter(e => _tenantContext.CurrentOrganizationId == null || e.OrganizationID == _tenantContext.CurrentOrganizationId);
        builder.Entity<SharedFile>().HasQueryFilter(e => _tenantContext.CurrentOrganizationId == null || e.OrganizationID == _tenantContext.CurrentOrganizationId);
        builder.Entity<ApiToken>().HasQueryFilter(e => _tenantContext.CurrentOrganizationId == null || e.OrganizationID == _tenantContext.CurrentOrganizationId);
        builder.Entity<InviteLink>().HasQueryFilter(e => _tenantContext.CurrentOrganizationId == null || e.OrganizationID == _tenantContext.CurrentOrganizationId);
        builder.Entity<WebhookEndpoint>().HasQueryFilter(e => _tenantContext.CurrentOrganizationId == null || e.OrganizationID == _tenantContext.CurrentOrganizationId);
        builder.Entity<RemediationPolicy>().HasQueryFilter(e => _tenantContext.CurrentOrganizationId == null || e.OrganizationID == _tenantContext.CurrentOrganizationId);
        builder.Entity<SelfServiceApp>().HasQueryFilter(e => _tenantContext.CurrentOrganizationId == null || e.OrganizationID == _tenantContext.CurrentOrganizationId);
        builder.Entity<Activity>().HasQueryFilter(e => _tenantContext.CurrentOrganizationId == null || e.OrganizationID == _tenantContext.CurrentOrganizationId);
        builder.Entity<MdmConfig>().HasQueryFilter(e => _tenantContext.CurrentOrganizationId == null || e.OrganizationID == _tenantContext.CurrentOrganizationId);
        builder.Entity<MdmDevice>().HasQueryFilter(e => _tenantContext.CurrentOrganizationId == null || e.OrganizationID == _tenantContext.CurrentOrganizationId);
        builder.Entity<MdmCommand>().HasQueryFilter(e => _tenantContext.CurrentOrganizationId == null || e.OrganizationID == _tenantContext.CurrentOrganizationId);
        builder.Entity<MdmPolicyTemplate>().HasQueryFilter(e => _tenantContext.CurrentOrganizationId == null || e.OrganizationID == _tenantContext.CurrentOrganizationId);
        builder.Entity<TeamMember>().HasQueryFilter(e => _tenantContext.CurrentOrganizationId == null || e.OrganizationID == _tenantContext.CurrentOrganizationId);
        builder.Entity<MaintenanceLog>().HasQueryFilter(e => _tenantContext.CurrentOrganizationId == null || e.OrganizationID == _tenantContext.CurrentOrganizationId);
        // BrandingInfo's tenant property is OrganizationId (not OrganizationID).
        builder.Entity<BrandingInfo>().HasQueryFilter(e => _tenantContext.CurrentOrganizationId == null || e.OrganizationId == _tenantContext.CurrentOrganizationId);
        // ZepwireUser is a TPH subtype of IdentityUser (same table), and EF
        // only allows a query filter on the hierarchy root, so the filter is
        // declared on IdentityUser and casts back to reach OrganizationID.
        builder.Entity<IdentityUser>().HasQueryFilter(e => _tenantContext.CurrentOrganizationId == null || ((ZepwireUser)e).OrganizationID == _tenantContext.CurrentOrganizationId);
        var jsonOptions = JsonSerializerOptions.Default;

        base.OnModelCreating(builder);

        // EF Core 10 / Identity adds IdentityPasskeyData (passkey credentials)
        // to the model. Zepwire does not use passkeys, and the entity has no
        // key by default, which fails model validation at runtime. Exclude it
        // from the model entirely (no table, no migration impact).
        builder.Ignore<IdentityPasskeyData>();

        builder.Entity<IdentityUser>().ToTable("ZepwireUsers");

        builder.Entity<Organization>()
            .HasMany(x => x.Devices)
            .WithOne(x => x.Organization);
        builder.Entity<Organization>()
            .HasMany(x => x.ZepwireUsers)
            .WithOne(x => x.Organization);
        builder.Entity<Organization>()
            .HasMany(x => x.DeviceGroups)
            .WithOne(x => x.Organization)
            .OnDelete(DeleteBehavior.ClientCascade);
        builder.Entity<Organization>()
            .HasMany(x => x.InviteLinks)
            .WithOne(x => x.Organization);
        builder.Entity<Organization>()
            .HasMany(x => x.SharedFiles)
            .WithOne(x => x.Organization)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.ClientSetNull);
        builder.Entity<Organization>()
            .HasMany(x => x.ApiTokens)
            .WithOne(x => x.Organization);
        builder.Entity<Organization>()
            .HasMany(x => x.Alerts)
            .WithOne(x => x.Organization);
        builder.Entity<Organization>()
            .HasMany(x => x.WebhookEndpoints)
            .WithOne(x => x.Organization);
        builder.Entity<Organization>()
            .HasMany(x => x.RemediationPolicies)
            .WithOne(x => x.Organization);
        builder.Entity<Organization>()
            .HasMany<SelfServiceApp>()
            .WithOne(x => x.Organization)
            .HasForeignKey(x => x.OrganizationID)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Entity<Organization>()
            .HasMany(x => x.ScriptRuns)
            .WithOne(x => x.Organization)
            .OnDelete(DeleteBehavior.ClientCascade);
        builder.Entity<Organization>()
            .HasMany(x => x.ScriptSchedules)
            .WithOne(x => x.Organization)
            .OnDelete(DeleteBehavior.ClientCascade);
        builder.Entity<Organization>()
            .HasMany(x => x.ScriptResults)
            .WithOne(x => x.Organization);
        builder.Entity<Organization>()
            .HasMany(x => x.SavedScripts)
            .WithOne(x => x.Organization);
        builder.Entity<Organization>()
            .HasOne(x => x.BrandingInfo)
            .WithOne(x => x.Organization)
            .HasForeignKey<BrandingInfo>(x => x.OrganizationId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.ClientSetNull);


        builder.Entity<ZepwireUser>()
            .HasMany(x => x.DeviceGroups)
            .WithMany(x => x.Users);



        builder.Entity<ZepwireUser>()
            .Property(x => x.UserOptions)
            .HasConversion(
                x => JsonSerializer.Serialize(x, jsonOptions),
                x => JsonSerializer.Deserialize<ZepwireUserOptions>(x, jsonOptions));

        builder.Entity<ZepwireUser>()
            .HasMany(x => x.SavedScripts)
            .WithOne(x => x.Creator)
            .HasForeignKey(x => x.CreatorId)
            .OnDelete(DeleteBehavior.ClientCascade);

        builder.Entity<ZepwireUser>()
            .HasMany(x => x.ScriptSchedules)
            .WithOne(x => x.Creator)
            .HasForeignKey(x => x.CreatorId)
            .OnDelete(DeleteBehavior.ClientCascade);

        builder.Entity<ZepwireUser>()
            .HasIndex(x => x.UserName);

        builder.Entity<AlertRecipient>()
            .HasOne(x => x.Alert)
            .WithMany(x => x.Recipients)
            .HasForeignKey(x => x.AlertID)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Entity<AlertRecipient>()
            .HasOne(x => x.User)
            .WithMany()
            .HasForeignKey(x => x.UserID)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Entity<Device>()
            .Property(x => x.Drives)
            .HasConversion(
                x => JsonSerializer.Serialize(x, jsonOptions),
                x => TryDeserializeProperty<List<Drive>>(x, jsonOptions));

        builder.Entity<Device>()
           .Property(x => x.Drives)
           .Metadata.SetValueComparer(new ValueComparer<List<Drive>>(true));

        builder.Entity<Device>()
            .HasIndex(x => x.DeviceName);

        builder.Entity<Device>()
            .HasIndex(x => new { x.OrganizationID, x.IsOnline, x.LastOnline });

        builder.Entity<Device>()
            .HasMany(x => x.Alerts)
            .WithOne(x => x.Device)
            .OnDelete(DeleteBehavior.ClientCascade);

        builder.Entity<Device>()
            .HasMany(x => x.ScriptRuns)
            .WithMany(x => x.Devices);

        builder.Entity<Device>()
            .HasMany(x => x.ScriptSchedules)
            .WithMany(x => x.Devices);

        builder.Entity<Device>()
            .HasMany(x => x.ScriptResults)
            .WithOne(x => x.Device)
            .OnDelete(DeleteBehavior.ClientCascade);

        builder.Entity<Device>()
            .HasMany(x => x.DevicePatches)
            .WithOne(x => x.Device)
            .OnDelete(DeleteBehavior.ClientCascade);

        builder.Entity<Device>()
            .HasMany<DeviceSoftware>()
            .WithOne(x => x.Device)
            .HasForeignKey(x => x.DeviceID)
            .OnDelete(DeleteBehavior.ClientCascade);

        builder.Entity<Device>()
            .Property(x => x.MacAddresses)
            .HasConversion(
                x => JsonSerializer.Serialize(x, jsonOptions),
                x => DeserializeStringArray(x, jsonOptions),
                valueComparer: _stringArrayComparer);

        builder.Entity<DeviceGroup>()
            .HasMany(x => x.Devices)
            .WithOne(x => x.DeviceGroup)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.ClientSetNull);

        builder.Entity<DeviceGroup>()
            .HasMany(x => x.ScriptSchedules)
            .WithMany(x => x.DeviceGroups);

        builder.Entity<ScriptRun>()
            .HasIndex(x => new { x.OrganizationID, x.RunAt });

        builder.Entity<SharedFile>()
            .HasIndex(x => new { x.OrganizationID, x.Timestamp });

        builder.Entity<DevicePatch>()
            .HasIndex(x => new { x.DeviceID, x.IsInstalled });

        builder.Entity<ScriptRun>()
            .HasMany(x => x.Devices)
            .WithMany(x => x.ScriptRuns);

        builder.Entity<ScriptRun>()
            .HasMany(x => x.Results)
            .WithOne(x => x.ScriptRun)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.ClientSetNull);


        builder.Entity<ScriptResult>()
          .Property(x => x.ErrorOutput)
          .HasConversion(
              x => JsonSerializer.Serialize(x, jsonOptions),
              x => DeserializeStringArray(x, jsonOptions))
          .Metadata
          .SetValueComparer(_stringArrayComparer);

        builder.Entity<ScriptResult>()
          .Property(x => x.StandardOutput)
          .HasConversion(
              x => JsonSerializer.Serialize(x, jsonOptions),
              x => DeserializeStringArray(x, jsonOptions))
          .Metadata
          .SetValueComparer(_stringArrayComparer);

        builder.Entity<SavedScript>()
            .HasMany(x => x.ScriptRuns)
            .WithOne(x => x.SavedScript)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.ClientSetNull);

        builder.Entity<SavedScript>()
            .HasMany(x => x.ScriptResults)
            .WithOne(x => x.SavedScript)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.ClientSetNull);

        builder.Entity<ScriptSchedule>()
            .HasMany(x => x.ScriptRuns)
            .WithOne(x => x.Schedule)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.ClientSetNull);


        var isSqlite = Database.IsSqlite();
        var isPostgres = Database.IsNpgsql();
        
        if (isSqlite || isPostgres)
        {
            // SQLite and PostgreSQL don't support DateTimeOffset natively (or don't support
            // it correctly), so we need to use a converter.
            foreach (var entityType in builder.Model.GetEntityTypes())
            {
                if (entityType.IsKeyless)
                {
                    continue;
                }

                var properties = entityType.ClrType
                    .GetProperties()
                    .Where(p => 
                        p.PropertyType == typeof(DateTimeOffset) ||
                        p.PropertyType == typeof(DateTimeOffset?));

                foreach (var property in properties)
                {
                    if (isSqlite)
                    {
                        builder
                             .Entity(entityType.Name)
                             .Property(property.Name)
                             .HasConversion(new DateTimeOffsetToStringConverter());
                    }
                    else if (isPostgres)
                    {
                        builder
                             .Entity(entityType.Name)
                             .Property(property.Name)
                             .HasConversion(new PostgresDateTimeOffsetConverter());
                    }
                }
            }
        }

        builder.Entity<Alert>()
            .HasIndex(x => new { x.DeviceID, x.CreatedOn });

        builder.Entity<Alert>()
            .HasIndex(x => new { x.OrganizationID, x.CreatedOn });

        builder.Entity<Activity>()
            .HasIndex(x => new { x.OrganizationID, x.CreatedAt });

        // ----- Performance indexes for the 5k-agent fleet scale target -----

        // Script results are queried per-device (dashboard/history) and pruned
        // by timestamp in CleanupOldRecords; this composite index serves both.
        builder.Entity<ScriptResult>()
            .HasIndex(x => new { x.DeviceID, x.TimeStamp });

        // ReportPatches upserts by (DeviceID, PatchId); make the pair unique
        // so no duplicate patch rows can ever accumulate for a device.
        builder.Entity<DevicePatch>()
            .HasIndex(x => new { x.DeviceID, x.PatchId })
            .IsUnique();

        // Script runs are pruned by RunAt and listed per-organization.
        builder.Entity<ScriptRun>()
            .HasIndex(x => new { x.OrganizationID, x.RunAt });

        // Shared files are pruned by Timestamp in CleanupOldRecords.
        builder.Entity<SharedFile>()
            .HasIndex(x => x.Timestamp);

        // Devices are scoped by organization in nearly every query path.
        builder.Entity<Device>()
            .HasIndex(x => x.OrganizationID);
    }

    private static string[] DeserializeStringArray(string value, JsonSerializerOptions jsonOptions)
    {
        try
        {
            if (string.IsNullOrEmpty(value))
            {
                return [];
            }
            return JsonSerializer.Deserialize<string[]>(value, jsonOptions) ?? [];
        }
        catch
        {
            return [];
        }
    }

    private static T TryDeserializeProperty<T>(string value, JsonSerializerOptions jsonOptions)
        where T: new()
    {
        try
        {
            if (string.IsNullOrEmpty(value))
            {
                return new();
            }
            return JsonSerializer.Deserialize<T>(value, jsonOptions) ?? new();
        }
        catch
        {
            return new();
        }
    }
}
