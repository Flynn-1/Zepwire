using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Linq;
using Zepwire.Server.Data;
using Zepwire.Server.Services;
using Zepwire.Shared.Entities;

namespace Zepwire.Server.Tests;

[TestClass]
public class TenantContextTests
{
    private sealed class TestHostEnvironment : Microsoft.AspNetCore.Hosting.IWebHostEnvironment
    {
        public string WebRootPath { get; set; } = string.Empty;
        public IFileProvider WebRootFileProvider { get; set; } = default!;
        public string ApplicationName { get; set; } = string.Empty;
        public IFileProvider ContentRootFileProvider { get; set; } = default!;
        public string ContentRootPath { get; set; } = string.Empty;
        public string EnvironmentName { get; set; } = "Development";
    }

    // Local subclass: TestingDbContext (not owned by this change) has no
    // tenant-context ctor param, and a distinct context type also avoids
    // sharing EF's cached model with the factory path.
    private sealed class TenantTestingDbContext : AppDb
    {
        public TenantTestingDbContext(ITenantContext? tenantContext = null)
            : base(new TestHostEnvironment(), tenantContext)
        {
        }

        protected override void OnConfiguring(DbContextOptionsBuilder options)
        {
            options.UseInMemoryDatabase("ZepwireTenantTests-" + Guid.NewGuid());
            base.OnConfiguring(options);
        }
    }

    private static TenantTestingDbContext CreateContext(ITenantContext? tenantContext = null)
        => new(tenantContext);

    private static void SeedTwoOrgs(TenantTestingDbContext db)
    {
        db.Database.EnsureDeleted();
        db.Database.EnsureCreated();

        db.Organizations.AddRange(
            new Organization { ID = "org-1", OrganizationName = "Org1" },
            new Organization { ID = "org-2", OrganizationName = "Org2" });
        db.Devices.AddRange(
            new Device { ID = "dev-1", OrganizationID = "org-1", DeviceName = "Dev1" },
            new Device { ID = "dev-2", OrganizationID = "org-2", DeviceName = "Dev2" });
        db.DeviceGroups.AddRange(
            new DeviceGroup { ID = "grp-1", Name = "G1", OrganizationID = "org-1" },
            new DeviceGroup { ID = "grp-2", Name = "G2", OrganizationID = "org-2" });
        db.Users.AddRange(
            new ZepwireUser { Id = "user-1", UserName = "u1@test.com", OrganizationID = "org-1" },
            new ZepwireUser { Id = "user-2", UserName = "u2@test.com", OrganizationID = "org-2" });
        db.SaveChanges();
        db.ChangeTracker.Clear();
    }

    [TestMethod]
    public void NullTenantContext_IsAlwaysUnrestricted()
    {
        var ctx = NullTenantContext.Instance;

        ctx.Set("org-1");
        Assert.IsNull(ctx.CurrentOrganizationId);

        using (ctx.BeginScope("org-1"))
        {
            Assert.IsNull(ctx.CurrentOrganizationId);
        }

        Assert.IsNull(ctx.CurrentOrganizationId);
    }

    [TestMethod]
    public void TenantContext_BeginScope_RestoresPreviousValue()
    {
        var ctx = new TenantContext();
        ctx.Set(null);

        using (ctx.BeginScope("org-1"))
        {
            Assert.AreEqual("org-1", ctx.CurrentOrganizationId);

            using (ctx.BeginScope("org-2"))
            {
                Assert.AreEqual("org-2", ctx.CurrentOrganizationId);
            }

            Assert.AreEqual("org-1", ctx.CurrentOrganizationId);
        }

        Assert.IsNull(ctx.CurrentOrganizationId);
    }

    [TestMethod]
    public void QueryFilter_NoTenant_ReturnsAllTenants()
    {
        var tenantContext = new TenantContext();
        tenantContext.Set(null);

        using var db = CreateContext(tenantContext);
        SeedTwoOrgs(db);

        Assert.AreEqual(2, db.Devices.Count());
        Assert.AreEqual(2, db.DeviceGroups.Count());
        Assert.AreEqual(2, db.Users.Count());
    }

    [TestMethod]
    public void QueryFilter_WithTenant_ReturnsOnlyThatTenant()
    {
        var tenantContext = new TenantContext();

        using var db = CreateContext(tenantContext);
        SeedTwoOrgs(db);

        using (tenantContext.BeginScope("org-1"))
        {
            var devices = db.Devices.ToList();
            Assert.AreEqual(1, devices.Count);
            Assert.AreEqual("dev-1", devices[0].ID);

            var groups = db.DeviceGroups.ToList();
            Assert.AreEqual(1, groups.Count);
            Assert.AreEqual("grp-1", groups[0].ID);

            var users = db.Users.ToList();
            Assert.AreEqual(1, users.Count);
            Assert.AreEqual("user-1", users[0].Id);
        }

        // Scope disposed: unrestricted again.
        Assert.AreEqual(2, db.Devices.Count());
    }

    [TestMethod]
    public void QueryFilter_DefaultContext_IsUnrestricted()
    {
        // No tenant context injected (factory/design-time path): filters inert.
        using var db = CreateContext();
        SeedTwoOrgs(db);

        Assert.AreEqual(2, db.Devices.Count());
    }
}
