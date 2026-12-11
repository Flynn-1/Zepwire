using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Zepwire.Server.Data;
using Zepwire.Server.Middleware;
using Zepwire.Server.Services;
using Zepwire.Shared.Entities;
using Zepwire.Shared.Models;
using Zepwire.Shared.Primitives;

namespace Zepwire.Server.Tests;

[TestClass]
public class TenantContextMiddlewareTests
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

    private sealed class TestAppDbFactory : IAppDbFactory
    {
        private readonly ITenantContext _tenantContext;
        private readonly string _dbName;

        public TestAppDbFactory(ITenantContext tenantContext, string dbName)
        {
            _tenantContext = tenantContext;
            _dbName = dbName;
        }

        public AppDb GetContext() => new FactoryDbContext(_dbName, _tenantContext);

        private sealed class FactoryDbContext : AppDb
        {
            private readonly string _dbName;

            public FactoryDbContext(string dbName, ITenantContext tenantContext)
                : base(new TestHostEnvironment(), tenantContext)
            {
                _dbName = dbName;
            }

            protected override void OnConfiguring(DbContextOptionsBuilder options)
            {
                options.UseInMemoryDatabase(_dbName);
                base.OnConfiguring(options);
            }
        }
    }

    private static readonly Dictionary<string, ZepwireUser> UsersByLookup = new(StringComparer.OrdinalIgnoreCase)
    {
        ["user-1"] = new ZepwireUser { Id = "user-1", UserName = "u1@test.com", OrganizationID = "org-1" },
        ["u1@test.com"] = new ZepwireUser { Id = "user-1", UserName = "u1@test.com", OrganizationID = "org-1" },
        ["user-2"] = new ZepwireUser { Id = "user-2", UserName = "u2@test.com", OrganizationID = "org-2" },
        ["u2@test.com"] = new ZepwireUser { Id = "user-2", UserName = "u2@test.com", OrganizationID = "org-2" },
        ["admin-1"] = new ZepwireUser { Id = "admin-1", UserName = "admin@test.com", OrganizationID = "org-1", IsServerAdmin = true },
        ["admin@test.com"] = new ZepwireUser { Id = "admin-1", UserName = "admin@test.com", OrganizationID = "org-1", IsServerAdmin = true },
        ["orgadmin-1"] = new ZepwireUser { Id = "orgadmin-1", UserName = "orgadmin@test.com", OrganizationID = "org-1", IsAdministrator = true },
        ["orgadmin@test.com"] = new ZepwireUser { Id = "orgadmin-1", UserName = "orgadmin@test.com", OrganizationID = "org-1", IsAdministrator = true },
    };

    private static readonly Dictionary<string, Organization> OrgsById = new(StringComparer.Ordinal)
    {
        ["org-1"] = new Organization { ID = "org-1", OrganizationName = "Org1" },
        ["org-2"] = new Organization { ID = "org-2", OrganizationName = "Org2" },
        ["org-1-child"] = new Organization { ID = "org-1-child", OrganizationName = "Org1Child", ParentOrganizationId = "org-1" },
    };

    private static Mock<IDataService> CreateDataServiceMock()
    {
        var mock = new Mock<IDataService>();
        mock.Setup(m => m.GetUserByName(It.IsAny<string>(), It.IsAny<Action<IQueryable<ZepwireUser>>?>()))
            .ReturnsAsync((string name, Action<IQueryable<ZepwireUser>>? _) =>
                UsersByLookup.TryGetValue(name, out var user)
                    ? Result.Ok(user)
                    : Result.Fail<ZepwireUser>("User not found."));
        mock.Setup(m => m.GetOrganizationById(It.IsAny<string>()))
            .ReturnsAsync((string id) =>
                OrgsById.TryGetValue(id, out var org)
                    ? Result.Ok(org)
                    : Result.Fail<Organization>("Organization not found."));
        return mock;
    }

    private static TestAppDbFactory CreateFactory(ITenantContext tenantContext, out string dbName)
    {
        dbName = "ZepwireTenantMiddlewareTests-" + Guid.NewGuid();
        return new TestAppDbFactory(tenantContext, dbName);
    }

    private static void Seed(TestAppDbFactory factory)
    {
        using var db = factory.GetContext();
        db.Database.EnsureDeleted();
        db.Database.EnsureCreated();
        db.Organizations.AddRange(
            new Organization { ID = "org-1", OrganizationName = "Org1" },
            new Organization { ID = "org-2", OrganizationName = "Org2" },
            new Organization { ID = "org-1-child", OrganizationName = "Org1Child", ParentOrganizationId = "org-1" });
        db.Devices.AddRange(
            new Device { ID = "dev-1", OrganizationID = "org-1", DeviceName = "Dev1" },
            new Device { ID = "dev-2", OrganizationID = "org-2", DeviceName = "Dev2" },
            new Device { ID = "dev-1-child", OrganizationID = "org-1-child", DeviceName = "Dev1Child" });
        db.SaveChanges();
        db.ChangeTracker.Clear();
    }

    private static DefaultHttpContext CreateHttpContext(ClaimsPrincipal? user, string? orgHeader = null)
    {
        var context = new DefaultHttpContext();
        context.User = user ?? new ClaimsPrincipal(new ClaimsIdentity());
        if (!string.IsNullOrWhiteSpace(orgHeader))
        {
            context.Request.Headers["X-OrganizationId"] = orgHeader;
        }
        return context;
    }

    private static ClaimsPrincipal AuthenticatedUser(string userId, string userName, string? orgClaim = null)
    {
        var claims = new List<Claim>
        {
            new Claim(ClaimTypes.NameIdentifier, userId),
            new Claim(ClaimTypes.Name, userName),
        };
        if (orgClaim != null)
        {
            claims.Add(new Claim("OrganizationID", orgClaim));
        }
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "TestAuth"));
    }

    private static TenantContextMiddleware CreateMiddleware(RequestDelegate next)
        => new(next, NullLogger<TenantContextMiddleware>.Instance);

    [TestMethod]
    public async Task Middleware_AuthenticatedUser_SetsTenantForDownstream()
    {
        var tenantContext = new TenantContext();
        tenantContext.Set(null);
        var factory = CreateFactory(tenantContext, out _);
        Seed(factory);
        var dataService = CreateDataServiceMock().Object;

        string? observedTenant = "not-run";
        var middleware = CreateMiddleware(ctx =>
        {
            observedTenant = tenantContext.CurrentOrganizationId;
            return Task.CompletedTask;
        });

        await middleware.InvokeAsync(CreateHttpContext(AuthenticatedUser("user-1", "u1@test.com")), tenantContext, dataService);

        Assert.AreEqual("org-1", observedTenant);
        Assert.IsNull(tenantContext.CurrentOrganizationId, "Scope must be disposed after next().");
    }

    [TestMethod]
    public async Task Middleware_AuthenticatedUser_QueryFilterRestrictsDownstream()
    {
        var tenantContext = new TenantContext();
        tenantContext.Set(null);
        var factory = CreateFactory(tenantContext, out _);
        Seed(factory);
        var dataService = CreateDataServiceMock().Object;

        var middleware = CreateMiddleware(ctx =>
        {
            using var db = factory.GetContext();
            var devices = db.Devices.ToList();
            Assert.AreEqual(1, devices.Count);
            Assert.AreEqual("dev-1", devices[0].ID);
            return Task.CompletedTask;
        });

        await middleware.InvokeAsync(CreateHttpContext(AuthenticatedUser("user-1", "u1@test.com")), tenantContext, dataService);
    }

    [TestMethod]
    public async Task Middleware_Unauthenticated_StaysUnrestricted()
    {
        var tenantContext = new TenantContext();
        tenantContext.Set(null);
        var factory = CreateFactory(tenantContext, out _);
        Seed(factory);
        var dataService = CreateDataServiceMock().Object;

        string? observedTenant = "not-run";
        var middleware = CreateMiddleware(ctx =>
        {
            observedTenant = tenantContext.CurrentOrganizationId;
            using var db = factory.GetContext();
            Assert.AreEqual(3, db.Devices.Count());
            return Task.CompletedTask;
        });

        var httpContext = CreateHttpContext(null);
        await middleware.InvokeAsync(httpContext, tenantContext, dataService);

        Assert.IsNull(observedTenant);
        Assert.AreEqual(200, httpContext.Response.StatusCode);
    }

    [TestMethod]
    public async Task Middleware_ApiTokenNoUser_StaysUnrestrictedAndCallsNext()
    {
        // API-token/agent paths carry no user identity at middleware time
        // (ApiAuthorizationFilter validates the token downstream), so the
        // tenant must stay null and next() must run.
        var tenantContext = new TenantContext();
        tenantContext.Set(null);
        var factory = CreateFactory(tenantContext, out _);
        Seed(factory);
        var dataService = CreateDataServiceMock().Object;

        var nextCalled = false;
        var middleware = CreateMiddleware(ctx =>
        {
            nextCalled = true;
            Assert.IsNull(tenantContext.CurrentOrganizationId);
            using var db = factory.GetContext();
            Assert.AreEqual(3, db.Devices.Count());
            return Task.CompletedTask;
        });

        var httpContext = CreateHttpContext(null);
        httpContext.Request.Headers["X-Api-Key"] = "some-token";
        await middleware.InvokeAsync(httpContext, tenantContext, dataService);

        Assert.IsTrue(nextCalled);
        Assert.AreEqual(200, httpContext.Response.StatusCode);
    }

    [TestMethod]
    public async Task Middleware_OrganizationClaim_IsIgnored_DbOrgWins()
    {
        // No OrganizationID claim issuer exists; a forged/stale claim must
        // never scope the request. DB home org (org-1) wins over claim org-2.
        var tenantContext = new TenantContext();
        tenantContext.Set(null);
        var dataService = CreateDataServiceMock().Object;

        string? observedTenant = "not-run";
        var middleware = CreateMiddleware(ctx =>
        {
            observedTenant = tenantContext.CurrentOrganizationId;
            return Task.CompletedTask;
        });

        await middleware.InvokeAsync(
            CreateHttpContext(AuthenticatedUser("user-1", "u1@test.com", orgClaim: "org-2")),
            tenantContext,
            dataService);

        Assert.AreEqual("org-1", observedTenant);
    }

    [TestMethod]
    public async Task Middleware_ServerAdmin_StaysUnrestricted_ByDesign()
    {
        // Deviation-by-design (reviewer-accepted): server/root admins
        // administer across tenants, so no tenant scope is applied. This
        // test proves that intentional deviation, not an oversight.
        // ApiAuthorizationFilter still validates their org-switch header.
        var tenantContext = new TenantContext();
        tenantContext.Set(null);
        var dataService = CreateDataServiceMock().Object;

        string? observedTenant = "not-run";
        var nextCalled = false;
        var middleware = CreateMiddleware(ctx =>
        {
            nextCalled = true;
            observedTenant = tenantContext.CurrentOrganizationId;
            return Task.CompletedTask;
        });

        var httpContext = CreateHttpContext(AuthenticatedUser("admin-1", "admin@test.com"));
        await middleware.InvokeAsync(httpContext, tenantContext, dataService);

        Assert.IsTrue(nextCalled);
        Assert.IsNull(observedTenant);
        Assert.AreEqual(200, httpContext.Response.StatusCode);
    }

    [TestMethod]
    public async Task Middleware_OrgAdmin_NoHeader_ScopesToHomeOrg()
    {
        var tenantContext = new TenantContext();
        tenantContext.Set(null);
        var dataService = CreateDataServiceMock().Object;

        string? observedTenant = "not-run";
        var middleware = CreateMiddleware(ctx =>
        {
            observedTenant = tenantContext.CurrentOrganizationId;
            return Task.CompletedTask;
        });

        await middleware.InvokeAsync(CreateHttpContext(AuthenticatedUser("orgadmin-1", "orgadmin@test.com")), tenantContext, dataService);

        Assert.AreEqual("org-1", observedTenant);
    }

    [TestMethod]
    public async Task Middleware_OrgAdmin_ValidChildHeader_ScopesToChild()
    {
        var tenantContext = new TenantContext();
        tenantContext.Set(null);
        var dataService = CreateDataServiceMock().Object;

        string? observedTenant = "not-run";
        var middleware = CreateMiddleware(ctx =>
        {
            observedTenant = tenantContext.CurrentOrganizationId;
            return Task.CompletedTask;
        });

        await middleware.InvokeAsync(
            CreateHttpContext(AuthenticatedUser("orgadmin-1", "orgadmin@test.com"), orgHeader: "org-1-child"),
            tenantContext,
            dataService);

        Assert.AreEqual("org-1-child", observedTenant);
    }

    [TestMethod]
    public async Task Middleware_OrgAdmin_InvalidHeader_FallsBackToHomeOrg()
    {
        var tenantContext = new TenantContext();
        tenantContext.Set(null);
        var dataService = CreateDataServiceMock().Object;

        string? observedTenant = "not-run";
        var middleware = CreateMiddleware(ctx =>
        {
            observedTenant = tenantContext.CurrentOrganizationId;
            return Task.CompletedTask;
        });

        // org-2 is neither the home org nor its child -> home org wins.
        await middleware.InvokeAsync(
            CreateHttpContext(AuthenticatedUser("orgadmin-1", "orgadmin@test.com"), orgHeader: "org-2"),
            tenantContext,
            dataService);

        Assert.AreEqual("org-1", observedTenant);
    }

    [TestMethod]
    public async Task Middleware_ResolutionThrows_Returns403AndSkipsNext()
    {
        var tenantContext = new TenantContext();
        tenantContext.Set(null);

        var mock = new Mock<IDataService>();
        mock.Setup(m => m.GetUserByName(It.IsAny<string>(), It.IsAny<Action<IQueryable<ZepwireUser>>?>()))
            .ThrowsAsync(new InvalidOperationException("db boom"));

        var nextCalled = false;
        var middleware = CreateMiddleware(ctx =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        });

        var httpContext = CreateHttpContext(AuthenticatedUser("user-1", "u1@test.com"));
        await middleware.InvokeAsync(httpContext, tenantContext, mock.Object);

        Assert.IsFalse(nextCalled);
        Assert.AreEqual(StatusCodes.Status403Forbidden, httpContext.Response.StatusCode);
    }

    [TestMethod]
    public async Task Middleware_UnknownUser_Returns403AndSkipsNext()
    {
        var tenantContext = new TenantContext();
        tenantContext.Set(null);
        var dataService = CreateDataServiceMock().Object;

        var nextCalled = false;
        var middleware = CreateMiddleware(ctx =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        });

        var httpContext = CreateHttpContext(AuthenticatedUser("ghost", "ghost@test.com"));
        await middleware.InvokeAsync(httpContext, tenantContext, dataService);

        Assert.IsFalse(nextCalled);
        Assert.AreEqual(StatusCodes.Status403Forbidden, httpContext.Response.StatusCode);
    }

    [TestMethod]
    public async Task Middleware_DownstreamThrows_ScopeIsDisposed()
    {
        var tenantContext = new TenantContext();
        tenantContext.Set(null);
        var dataService = CreateDataServiceMock().Object;

        var middleware = CreateMiddleware(ctx =>
        {
            Assert.AreEqual("org-1", tenantContext.CurrentOrganizationId);
            throw new InvalidOperationException("downstream boom");
        });

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            middleware.InvokeAsync(CreateHttpContext(AuthenticatedUser("user-1", "u1@test.com")), tenantContext, dataService));

        Assert.IsNull(tenantContext.CurrentOrganizationId, "Scope must be disposed even when downstream throws.");
    }
}
