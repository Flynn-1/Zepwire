using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using Zepwire.Server.Data;
using Zepwire.Server.Services;
using Zepwire.Shared.Entities;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

namespace Zepwire.Server.Tests;

[TestClass]
[DoNotParallelize]
public class AlertMonitoringServiceTests
{
    private TestData _testData = null!;
    private AlertMonitoringService _service = null!;
    private IServiceScopeFactory _scopeFactory = null!;
    private AppDb _dbContext = null!;

    [TestInitialize]
    public async Task Init()
    {
        _testData = new TestData();
        await _testData.Init();
        _scopeFactory = IoCActivator.ServiceProvider.GetRequiredService<IServiceScopeFactory>();
        _service = new AlertMonitoringService(_scopeFactory, new Mock<ILogger<AlertMonitoringService>>().Object);
        _dbContext = IoCActivator.ServiceProvider.GetRequiredService<IAppDbFactory>().GetContext();
    }

    [TestMethod]
    public async Task CheckDevicesOfflineStatus_DevicesOnline_NoAlertsCreated()
    {
        // Act
        await RunCheckMethod();

        // Assert
        using var assertContext = IoCActivator.ServiceProvider.GetRequiredService<IAppDbFactory>().GetContext();
        var alerts = assertContext.Alerts.ToList();
        Assert.AreEqual(0, alerts.Count);
    }

    [TestMethod]
    public async Task CheckDevicesOfflineStatus_DeviceOffline_AlertCreated()
    {
        // Arrange
        var device = await _dbContext.Devices.FindAsync(_testData.Org1Device1.ID);
        device!.IsOnline = false;
        device.LastOnline = DateTimeOffset.Now.AddMinutes(-15);
        await _dbContext.SaveChangesAsync();

        // Act
        await RunCheckMethod();

        // Assert
        using var assertContext = IoCActivator.ServiceProvider.GetRequiredService<IAppDbFactory>().GetContext();
        var alerts = assertContext.Alerts.ToList();
        Assert.AreEqual(1, alerts.Count);
        Assert.IsTrue(alerts[0].Message?.StartsWith("Device is offline:"));
    }

    [TestMethod]
    public async Task CheckDevicesOfflineStatus_DeviceOffline_AlreadyAlerted_NoDuplicate()
    {
        // Arrange
        var device = await _dbContext.Devices.FindAsync(_testData.Org1Device1.ID);
        device!.IsOnline = false;
        device.LastOnline = DateTimeOffset.Now.AddMinutes(-15);

        _dbContext.Alerts.Add(new Alert
        {
            DeviceID = device.ID,
            OrganizationID = device.OrganizationID,
            Message = $"Device is offline: {device.DeviceName}",
            CreatedOn = DateTimeOffset.Now.AddMinutes(-5),
            Recipients = new List<AlertRecipient> { new AlertRecipient { UserID = _testData.Org1Admin1.Id } }
        });
        await _dbContext.SaveChangesAsync();

        // Act
        await RunCheckMethod();

        // Assert
        using var assertContext = IoCActivator.ServiceProvider.GetRequiredService<IAppDbFactory>().GetContext();
        var alerts = assertContext.Alerts.Where(a => a.DeviceID == device.ID).ToList();
        Assert.AreEqual(1, alerts.Count, "Duplicate alert should not be created.");
    }

    [TestMethod]
    public async Task CheckDevicesOfflineStatus_MultipleDevicesOffline_BatchAlerted()
    {
        // Arrange
        var device1 = await _dbContext.Devices.FindAsync(_testData.Org1Device1.ID);
        device1!.IsOnline = false;
        device1.LastOnline = DateTimeOffset.Now.AddMinutes(-20);

        var device2 = await _dbContext.Devices.FindAsync(_testData.Org2Device1.ID);
        device2!.IsOnline = false;
        device2.LastOnline = DateTimeOffset.Now.AddMinutes(-20);

        await _dbContext.SaveChangesAsync();

        // Act
        await RunCheckMethod();

        // Assert
        using var assertContext = IoCActivator.ServiceProvider.GetRequiredService<IAppDbFactory>().GetContext();
        var alerts = assertContext.Alerts.ToList();
        Assert.AreEqual(2, alerts.Count);
        Assert.IsTrue(alerts.Any(a => a.DeviceID == _testData.Org1Device1.ID));
        Assert.IsTrue(alerts.Any(a => a.DeviceID == _testData.Org2Device1.ID));
    }

    private async Task RunCheckMethod()
    {
        // Use reflection to call the private CheckDevicesOfflineStatus method
        var methodInfo = typeof(AlertMonitoringService).GetMethod("CheckDevicesOfflineStatus", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        if (methodInfo != null)
        {
            var task = (Task)methodInfo.Invoke(_service, null)!;
            await task;
        }
    }
}
