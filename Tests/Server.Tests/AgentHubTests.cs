using Zepwire.Server.Hubs;
using Zepwire.Server.Services;
using Bitbound.SimpleMessenger;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using Zepwire.Shared.Extensions;
using Zepwire.Shared.Interfaces;
using System.Threading.Tasks;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Connections.Features;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Caching.Distributed;
using System;
using System.Collections.Generic;
using Zepwire.Shared.Dtos;
namespace Zepwire.Server.Tests;

[TestClass]
public class AgentHubTests
{
    private TestData _testData = null!;
    private IDataService _dataService = null!;

    [TestMethod]
    [DoNotParallelize]
    public async Task DeviceCameOnline_BannedByName()
    {
        var circuitManager = new Mock<ICircuitManager>();
        var circuitConnection = new Mock<ICircuitConnection>();
        circuitManager.Setup(x => x.Connections).Returns(new[] { circuitConnection.Object });
        circuitConnection.Setup(x => x.User).Returns(_testData.Org1Admin1);
        var viewerHub = new Mock<IHubContext<ViewerHub>>();
        var expiringTokenService = new Mock<IExpiringTokenService>();
        var serviceSessionCache = new Mock<IAgentHubSessionCache>();
        var remoteControlSessions = new Mock<IRemoteControlSessionCache>();
        var messenger = new Mock<IMessenger>();
        var logger = new Mock<ILogger<AgentHub>>();
        var scopeFactory = new Mock<IServiceScopeFactory>();

        var settings = await _dataService.GetSettings();
        settings.BannedDevices = [_testData.Org1Device1.DeviceName!];
        await _dataService.SaveSettings(settings);

        var distributedCache = new Mock<IDistributedCache>();
 
        var hub = new AgentHub(
            _dataService,
            serviceSessionCache.Object,
            viewerHub.Object,
            circuitManager.Object,
            expiringTokenService.Object,
            remoteControlSessions.Object,
            messenger.Object,
            scopeFactory.Object,
            distributedCache.Object,
            logger.Object);

        var hubClients = new Mock<IHubCallerClients<IAgentHubClient>>();
        var caller = new Mock<IAgentHubClient>();
        hubClients.Setup(x => x.Caller).Returns(caller.Object);
        hub.Clients = hubClients.Object;

        var result = await hub.DeviceCameOnline(_testData.Org1Device1.ToDto(), string.Empty);
        Assert.IsFalse(result);
        hubClients.Verify(x => x.Caller, Times.Once);
        caller.Verify(x => x.UninstallAgent(), Times.Once);
    }

    [TestMethod]
    [DoNotParallelize]
    public async Task DeviceCameOnline_NullStoredToken_RejectsRegistration()
    {
        var appDbFactory = IoCActivator.ServiceProvider.GetRequiredService<Zepwire.Server.Data.IAppDbFactory>();
        using (var db = appDbFactory.GetContext())
        {
            var dev = await db.Devices.FindAsync(_testData.Org1Device1.ID);
            dev!.ServerVerificationToken = null;
            await db.SaveChangesAsync();
        }

        var (hub, _) = CreateHubWithContext();
        var result = await hub.DeviceCameOnline(_testData.Org1Device1.ToDto(), "ATTACKER_SUPPLIED_TOKEN");
        Assert.IsFalse(result);
        Assert.AreEqual("Invalid device verification token.", result.Reason);

        using (var db = appDbFactory.GetContext())
        {
            var dev = await db.Devices.FindAsync(_testData.Org1Device1.ID);
            Assert.IsNull(dev!.ServerVerificationToken, "Null stored token must not be established by unauthenticated DeviceCameOnline!");
        }
    }

    [TestMethod]
    [DoNotParallelize]
    public async Task DeviceCameOnline_DeduplicatedBySerialNumber_InvalidToken_RejectsRegistration()
    {
        const string storedToken = "STORED_VALID_TOKEN_DEDUP";
        var appDbFactory = IoCActivator.ServiceProvider.GetRequiredService<Zepwire.Server.Data.IAppDbFactory>();
        using (var db = appDbFactory.GetContext())
        {
            var dev = await db.Devices.FindAsync(_testData.Org1Device1.ID);
            dev!.ServerVerificationToken = storedToken;
            dev.SerialNumber = "SN-DEDUP-12345";
            await db.SaveChangesAsync();
        }

        var (hub, _) = CreateHubWithContext();
        var spoofedDto = _testData.Org1Device1.ToDto();
        spoofedDto.ID = Guid.NewGuid().ToString();
        spoofedDto.SerialNumber = "SN-DEDUP-12345";

        var result = await hub.DeviceCameOnline(spoofedDto, "WRONG_TOKEN");
        Assert.IsFalse(result);
        Assert.AreEqual("Invalid device verification token.", result.Reason);
    }

    [TestMethod]
    [DoNotParallelize]
    public async Task DeviceCameOnline_ValidToken_Succeeds()
    {
        const string storedToken = "VALID_RECONNECT_TOKEN_123";
        var appDbFactory = IoCActivator.ServiceProvider.GetRequiredService<Zepwire.Server.Data.IAppDbFactory>();
        using (var db = appDbFactory.GetContext())
        {
            var dev = await db.Devices.FindAsync(_testData.Org1Device1.ID);
            dev!.ServerVerificationToken = storedToken;
            await db.SaveChangesAsync();
        }

        var (hub, _) = CreateHubWithContext();
        var result = await hub.DeviceCameOnline(_testData.Org1Device1.ToDto(), storedToken);
        Assert.IsTrue(result);
        Assert.AreEqual(_testData.Org1Device1.ID, result.DeviceId);
    }

    [TestMethod]
    [DoNotParallelize]
    public async Task DeviceCameOnline_NewDevice_GeneratesVerificationToken()
    {
        var (hub, _) = CreateHubWithContext();
        var newDeviceId = Guid.NewGuid().ToString();
        var newDto = new DeviceClientDto
        {
            ID = newDeviceId,
            OrganizationID = _testData.Org1Id,
            DeviceName = "BrandNewHost-" + newDeviceId[..8],
            Manufacturer = "TestVendor",
            SerialNumber = "SN-NEW-" + newDeviceId[..8],
        };

        var result = await hub.DeviceCameOnline(newDto, string.Empty);
        Assert.IsTrue(result);
        Assert.AreEqual(newDeviceId, result.DeviceId);

        var appDbFactory = IoCActivator.ServiceProvider.GetRequiredService<Zepwire.Server.Data.IAppDbFactory>();
        using var db = appDbFactory.GetContext();
        var saved = await db.Devices.FindAsync(newDeviceId);
        Assert.IsNotNull(saved);
        Assert.IsFalse(string.IsNullOrWhiteSpace(saved.ServerVerificationToken));
    }

    [TestMethod]
    [DoNotParallelize]
    public async Task OnConnectedAsync_InvalidToken_AbortsConnection()
    {
        const string storedToken = "VALID_ONCONNECTED_TOKEN";
        var appDbFactory = IoCActivator.ServiceProvider.GetRequiredService<Zepwire.Server.Data.IAppDbFactory>();
        using (var db = appDbFactory.GetContext())
        {
            var dev = await db.Devices.FindAsync(_testData.Org1Device1.ID);
            dev!.ServerVerificationToken = storedToken;
            await db.SaveChangesAsync();
        }

        var httpContext = new DefaultHttpContext();
        httpContext.Request.Headers["X-Device-Id"] = _testData.Org1Device1.ID;
        httpContext.Request.Headers["X-Agent-Token"] = "WRONG_TOKEN";

        var (hub, contextMock) = CreateHubWithContext(httpContext);
        await hub.OnConnectedAsync();

        contextMock.Verify(x => x.Abort(), Times.Once);
    }

    [TestMethod]
    [DoNotParallelize]
    public async Task OnConnectedAsync_UnknownDeviceWithToken_AbortsConnection()
    {
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Headers["X-Device-Id"] = Guid.NewGuid().ToString();
        httpContext.Request.Headers["X-Agent-Token"] = "SOME_TOKEN";

        var (hub, contextMock) = CreateHubWithContext(httpContext);
        await hub.OnConnectedAsync();

        contextMock.Verify(x => x.Abort(), Times.Once);
    }

    private (AgentHub Hub, Mock<HubCallerContext> ContextMock) CreateHubWithContext(HttpContext? httpContext = null)
    {
        var circuitManager = new Mock<ICircuitManager>();
        circuitManager.Setup(x => x.Connections).Returns(Array.Empty<ICircuitConnection>());
        var viewerHub = new Mock<IHubContext<ViewerHub>>();
        var expiringTokenService = new Mock<IExpiringTokenService>();
        var serviceSessionCache = new Mock<IAgentHubSessionCache>();
        var remoteControlSessions = new Mock<IRemoteControlSessionCache>();
        var messenger = new Mock<IMessenger>();
        var logger = new Mock<ILogger<AgentHub>>();
        var scopeFactory = IoCActivator.ServiceProvider.GetRequiredService<IServiceScopeFactory>();
        var distributedCache = new Mock<IDistributedCache>();

        var hub = new AgentHub(
            _dataService,
            serviceSessionCache.Object,
            viewerHub.Object,
            circuitManager.Object,
            expiringTokenService.Object,
            remoteControlSessions.Object,
            messenger.Object,
            scopeFactory,
            distributedCache.Object,
            logger.Object);

        var hubClients = new Mock<IHubCallerClients<IAgentHubClient>>();
        var caller = new Mock<IAgentHubClient>();
        hubClients.Setup(x => x.Caller).Returns(caller.Object);
        hub.Clients = hubClients.Object;

        var contextMock = new Mock<HubCallerContext>();
        var items = new Dictionary<object, object?>();
        contextMock.Setup(c => c.Items).Returns(items);
        contextMock.Setup(c => c.ConnectionId).Returns(Guid.NewGuid().ToString());

        var features = new FeatureCollection();
        if (httpContext != null)
        {
            var httpFeature = new Mock<IHttpContextFeature>();
            httpFeature.Setup(f => f.HttpContext).Returns(httpContext);
            features.Set(httpFeature.Object);
        }
        contextMock.Setup(c => c.Features).Returns(features);
        hub.Context = contextMock.Object;

        return (hub, contextMock);
    }

    [TestMethod]
    [DoNotParallelize]
    public async Task DeviceCameOnline_MismatchedVerificationToken_RejectsRegistration()
    {
        var circuitManager = new Mock<ICircuitManager>();
        var viewerHub = new Mock<IHubContext<ViewerHub>>();
        var expiringTokenService = new Mock<IExpiringTokenService>();
        var serviceSessionCache = new Mock<IAgentHubSessionCache>();
        var remoteControlSessions = new Mock<IRemoteControlSessionCache>();
        var messenger = new Mock<IMessenger>();
        var logger = new Mock<ILogger<AgentHub>>();
        var scopeFactory = IoCActivator.ServiceProvider.GetRequiredService<IServiceScopeFactory>();
        var distributedCache = new Mock<IDistributedCache>();

        const string storedToken = "STORED_VALID_TOKEN_12345";
        var appDbFactory = IoCActivator.ServiceProvider.GetRequiredService<Zepwire.Server.Data.IAppDbFactory>();
        using (var db = appDbFactory.GetContext())
        {
            var dev = await db.Devices.FindAsync(_testData.Org1Device1.ID);
            if (dev != null)
            {
                dev.ServerVerificationToken = storedToken;
                await db.SaveChangesAsync();
            }
        }

        var hub = new AgentHub(
            _dataService,
            serviceSessionCache.Object,
            viewerHub.Object,
            circuitManager.Object,
            expiringTokenService.Object,
            remoteControlSessions.Object,
            messenger.Object,
            scopeFactory,
            distributedCache.Object,
            logger.Object);

        var hubClients = new Mock<IHubCallerClients<IAgentHubClient>>();
        var caller = new Mock<IAgentHubClient>();
        hubClients.Setup(x => x.Caller).Returns(caller.Object);
        hub.Clients = hubClients.Object;

        var result = await hub.DeviceCameOnline(_testData.Org1Device1.ToDto(), "ATTACKER_MISMATCHED_TOKEN_999");
        Assert.IsFalse(result);
        Assert.AreEqual("Invalid device verification token.", result.Reason);

        using (var db = appDbFactory.GetContext())
        {
            var dev = await db.Devices.FindAsync(_testData.Org1Device1.ID);
            Assert.AreEqual(storedToken, dev!.ServerVerificationToken, "Stored token must not be overwritten by attacker!");
        }
    }

    // TODO: Checking of device ban should be pulled out into
    // a separate service that's better testable.
    [TestMethod]
    [DoNotParallelize]
    public async Task DeviceCameOnline_BannedById()
    {
        var circuitManager = new Mock<ICircuitManager>();
        var circuitConnection = new Mock<ICircuitConnection>();
        circuitManager.Setup(x => x.Connections).Returns(new[] { circuitConnection.Object });
        circuitConnection.Setup(x => x.User).Returns(_testData.Org1Admin1);
        var viewerHub = new Mock<IHubContext<ViewerHub>>();
        var expiringTokenService = new Mock<IExpiringTokenService>();
        var serviceSessionCache = new Mock<IAgentHubSessionCache>();
        var remoteControlSessions = new Mock<IRemoteControlSessionCache>();
        var messenger = new Mock<IMessenger>();
        var logger = new Mock<ILogger<AgentHub>>();
        var scopeFactory = new Mock<IServiceScopeFactory>();


        var settings = await _dataService.GetSettings();
        settings.BannedDevices = [$"{_testData.Org1Device1.ID}"];
        await _dataService.SaveSettings(settings);

        var distributedCache = new Mock<IDistributedCache>();
 
        var hub = new AgentHub(
            _dataService,
            serviceSessionCache.Object,
            viewerHub.Object,
            circuitManager.Object,
            expiringTokenService.Object,
            remoteControlSessions.Object,
            messenger.Object,
            scopeFactory.Object,
            distributedCache.Object,
            logger.Object);

        var hubClients = new Mock<IHubCallerClients<IAgentHubClient>>();
        var caller = new Mock<IAgentHubClient>();
        hubClients.Setup(x => x.Caller).Returns(caller.Object);
        hub.Clients = hubClients.Object;

        var result = await hub.DeviceCameOnline(_testData.Org1Device1.ToDto(), string.Empty);
        Assert.IsFalse(result);
        hubClients.Verify(x => x.Caller, Times.Once);
        caller.Verify(x => x.UninstallAgent(), Times.Once);
    }

    [TestCleanup]
    public async Task TestCleanup()
    {
        if (_dataService is not null)
        {
            var settings = await _dataService.GetSettings();
            if (settings.BannedDevices.Count > 0)
            {
                settings.BannedDevices = [];
                await _dataService.SaveSettings(settings);
            }
        }
        _testData.ClearData();
    }

    [TestInitialize]
    public async Task TestInit()
    {
        _testData = new TestData();
        await _testData.Init();
        _dataService = IoCActivator.ServiceProvider.GetRequiredService<IDataService>();
    }
}
