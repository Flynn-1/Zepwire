using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using Zepwire.Server.Hubs;
using Zepwire.Server.Services;
using Zepwire.Shared.Entities;
using Zepwire.Shared.Interfaces;
using Zepwire.Shared.Primitives;

namespace Zepwire.Server.Tests;

/// <summary>
/// FU4: hub tenant scoping. ViewerHub (cookie-authenticated user) resolves
/// the tenant via the shared TenantResolver and applies it per invocation;
/// DesktopHub/AgentHub are device-token authenticated and stay unscoped.
/// </summary>
[TestClass]
public class HubTenantScopingTests
{
    private static readonly Dictionary<string, ZepwireUser> UsersByLookup = new(StringComparer.OrdinalIgnoreCase)
    {
        ["user-1"] = new ZepwireUser { Id = "user-1", UserName = "u1@test.com", OrganizationID = "org-1" },
        ["u1@test.com"] = new ZepwireUser { Id = "user-1", UserName = "u1@test.com", OrganizationID = "org-1" },
        ["admin-1"] = new ZepwireUser { Id = "admin-1", UserName = "admin@test.com", OrganizationID = "org-1", IsServerAdmin = true },
        ["admin@test.com"] = new ZepwireUser { Id = "admin-1", UserName = "admin@test.com", OrganizationID = "org-1", IsServerAdmin = true },
        ["orgadmin-1"] = new ZepwireUser { Id = "orgadmin-1", UserName = "orgadmin@test.com", OrganizationID = "org-1", IsAdministrator = true },
        ["orgadmin@test.com"] = new ZepwireUser { Id = "orgadmin-1", UserName = "orgadmin@test.com", OrganizationID = "org-1", IsAdministrator = true },
    };

    private static readonly Dictionary<string, Organization> OrgsById = new(StringComparer.Ordinal)
    {
        ["org-1"] = new Organization { ID = "org-1", OrganizationName = "Org1" },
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
        // ViewerHub's CallerHasAccessToDeviceAsync path.
        mock.Setup(m => m.DoesUserHaveAccessToDevice(It.IsAny<string>(), It.IsAny<string>()))
            .Returns(false);
        mock.Setup(m => m.DoesUserHaveAccessToDevice(It.IsAny<string>(), It.IsAny<ZepwireUser>()))
            .Returns(false);
        return mock;
    }

    private static ClaimsPrincipal AuthenticatedUser(string userId, string userName)
        => new(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.NameIdentifier, userId),
            new Claim(ClaimTypes.Name, userName),
        }, "TestAuth"));

    private sealed class HubFixture
    {
        public ViewerHub Hub = null!;
        public Mock<HubCallerContext> ContextMock = null!;
        public Dictionary<object, object?> Items = null!;
        public TenantContext TenantContext = null!;
        public Mock<ILogger<ViewerHub>> LoggerMock = null!;
    }

    private static HubFixture CreateViewerHub(Mock<IDataService> dataServiceMock)
    {
        var fixture = new HubFixture
        {
            TenantContext = new TenantContext(),
            LoggerMock = new Mock<ILogger<ViewerHub>>(),
            Items = new Dictionary<object, object?>(),
        };
        fixture.TenantContext.Set(null);

        var hub = new ViewerHub(
            new Mock<IRemoteControlSessionCache>().Object,
            new Mock<IDesktopStreamCache>().Object,
            new Mock<IHubContext<AgentHub, IAgentHubClient>>().Object,
            new Mock<IHubContext<DesktopHub, IDesktopHubClient>>().Object,
            new Mock<ISessionRecordingSink>().Object,
            dataServiceMock.Object,
            new Mock<IAgentHubSessionCache>().Object,
            new Mock<IExpiringTokenService>().Object,
            fixture.LoggerMock.Object,
            fixture.TenantContext,
            Mock.Of<Zepwire.Server.Services.IServerInstanceInfo>(),
            Mock.Of<Zepwire.Server.Services.Relay.IRelaySelectionService>(),
            Mock.Of<Zepwire.Server.Services.Relay.IRelayTokenMinter>(),
            Mock.Of<Zepwire.Server.Services.Relay.IRelayRegistryReader>());

        var contextMock = new Mock<HubCallerContext>();
        contextMock.Setup(c => c.Items).Returns(fixture.Items);
        contextMock.Setup(c => c.ConnectionId).Returns("viewer-conn-1");
        // Context.GetHttpContext() is an extension over Features; provide a
        // real FeatureCollection with no IHttpContextFeature (returns null).
        contextMock.Setup(c => c.Features).Returns(new Microsoft.AspNetCore.Http.Features.FeatureCollection());
        fixture.ContextMock = contextMock;

        hub.Context = contextMock.Object;
        hub.Clients = new Mock<IHubCallerClients<IViewerHubClient>>().Object;
        hub.Groups = new Mock<IGroupManager>().Object;
        fixture.Hub = hub;
        return fixture;
    }

    // --- TenantResolver (shared by middleware + hub) ---

    [TestMethod]
    public async Task TenantResolver_RegularUser_ScopesToHomeOrg()
    {
        var dataService = CreateDataServiceMock().Object;
        var resolution = await TenantResolver.ResolveAsync(AuthenticatedUser("user-1", "u1@test.com"), null, dataService);

        Assert.AreEqual(TenantResolutionKind.Scoped, resolution.Kind);
        Assert.AreEqual("org-1", resolution.OrganizationId);
    }

    [TestMethod]
    public async Task TenantResolver_ServerAdmin_Unrestricted()
    {
        var dataService = CreateDataServiceMock().Object;
        var resolution = await TenantResolver.ResolveAsync(AuthenticatedUser("admin-1", "admin@test.com"), null, dataService);

        Assert.AreEqual(TenantResolutionKind.Unrestricted, resolution.Kind);
        Assert.IsNull(resolution.OrganizationId);
    }

    [TestMethod]
    public async Task TenantResolver_OrgAdminValidChildHeader_ScopesToChild()
    {
        var dataService = CreateDataServiceMock().Object;
        var resolution = await TenantResolver.ResolveAsync(AuthenticatedUser("orgadmin-1", "orgadmin@test.com"), "org-1-child", dataService);

        Assert.AreEqual(TenantResolutionKind.Scoped, resolution.Kind);
        Assert.AreEqual("org-1-child", resolution.OrganizationId);
    }

    [TestMethod]
    public async Task TenantResolver_UnknownUser_Unresolvable()
    {
        var dataService = CreateDataServiceMock().Object;
        var resolution = await TenantResolver.ResolveAsync(AuthenticatedUser("ghost", "ghost@test.com"), null, dataService);

        Assert.AreEqual(TenantResolutionKind.Unresolvable, resolution.Kind);
    }

    // --- ViewerHub scope application ---

    [TestMethod]
    public async Task ViewerHub_MethodInvocation_SetsTenantScopeDuringCall()
    {
        var observedTenants = new List<string?>();
        HubFixture? fixtureRef = null;
        // Capture the ambient tenant from inside every data-service lookup.
        // The first GetUserByName call is TenantResolver's own lookup (before
        // BeginScope); later calls come from the hub method body, inside the scope.
        var dataServiceMock = CreateDataServiceMock();
        dataServiceMock.Setup(m => m.GetUserByName(It.IsAny<string>(), It.IsAny<Action<IQueryable<ZepwireUser>>?>()))
            .ReturnsAsync((string name, Action<IQueryable<ZepwireUser>>? _) =>
            {
                observedTenants.Add(fixtureRef!.TenantContext.CurrentOrganizationId);
                return UsersByLookup.TryGetValue(name, out var user)
                    ? Result.Ok(user)
                    : Result.Fail<ZepwireUser>("User not found.");
            });
        var fixture = CreateViewerHub(dataServiceMock);
        fixtureRef = fixture;
        fixture.ContextMock.Setup(c => c.User).Returns(AuthenticatedUser("user-1", "u1@test.com"));
        fixture.ContextMock.Setup(c => c.UserIdentifier).Returns("user-1");

        // LaunchDiagnosticTool checks CallerHasAccessToDeviceAsync first,
        // which resolves the user via GetUserByName inside the tenant scope.
        var session = new Zepwire.Server.Models.RemoteControlSession { DeviceId = "dev-1" };
        fixture.Items["SessionInfo"] = session;

        var result = await fixture.Hub.LaunchDiagnosticTool("TaskMgr");

        Assert.IsFalse(result.IsSuccess);
        Assert.IsTrue(observedTenants.Contains("org-1"),
            $"Tenant scope must be active during hub method execution. Observed per-lookup tenants: [{string.Join(", ", observedTenants.Select(t => t ?? "(null)"))}].");
        Assert.IsNull(fixture.TenantContext.CurrentOrganizationId, "Scope must be disposed after the invocation.");
    }

    [TestMethod]
    public async Task ViewerHub_UnresolvableUser_AbortsConnection()
    {
        var fixture = CreateViewerHub(CreateDataServiceMock());
        fixture.ContextMock.Setup(c => c.User).Returns(AuthenticatedUser("ghost", "ghost@test.com"));
        fixture.ContextMock.Setup(c => c.UserIdentifier).Returns("ghost");

        var aborted = false;
        fixture.ContextMock.Setup(c => c.Abort()).Callback(() => aborted = true);

        await fixture.Hub.OnConnectedAsync();

        Assert.IsTrue(aborted, "Unresolvable authenticated user must abort the hub connection (fail-closed).");
    }

    [TestMethod]
    public async Task ViewerHub_ServerAdmin_NoScopeAndNoAbort()
    {
        var fixture = CreateViewerHub(CreateDataServiceMock());
        fixture.ContextMock.Setup(c => c.User).Returns(AuthenticatedUser("admin-1", "admin@test.com"));
        fixture.ContextMock.Setup(c => c.UserIdentifier).Returns("admin-1");

        var aborted = false;
        fixture.ContextMock.Setup(c => c.Abort()).Callback(() => aborted = true);

        await fixture.Hub.OnConnectedAsync();

        Assert.IsFalse(aborted);
        Assert.IsNull(fixture.TenantContext.CurrentOrganizationId);
    }

    // --- Device hubs stay unscoped (documented FU4 decision) ---

    [TestMethod]
    public void DeviceHubs_DoNotDependOnTenantContext()
    {
        // DesktopHub/AgentHub are device-token authenticated (no user
        // identity); tenancy is enforced per-device via
        // DeviceTokenValidation / CallerHasAccessToDeviceAsync. Asserting
        // they take no ITenantContext dependency pins that decision: if a
        // future change adds tenant scoping there, this test must be
        // revisited deliberately.
        var desktopParams = typeof(DesktopHub).GetConstructors()[0].GetParameters();
        var agentParams = typeof(AgentHub).GetConstructors()[0].GetParameters();

        Assert.IsFalse(desktopParams.Any(p => p.ParameterType == typeof(ITenantContext)),
            "DesktopHub must stay tenant-unscoped (device-token auth).");
        Assert.IsFalse(agentParams.Any(p => p.ParameterType == typeof(ITenantContext)),
            "AgentHub must stay tenant-unscoped (device-token auth).");
    }
}
