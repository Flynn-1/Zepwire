using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Zepwire.Server.Services;
using Zepwire.Shared.Dtos;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Zepwire.Server.Tests;

[TestClass]
public class TelemetryBatchTests
{
    private IDataService _dataService = null!;
    private TestData _testData = null!;

    [TestInitialize]
    public async Task TestInit()
    {
        _testData = new TestData();
        await _testData.Init();
        _dataService = IoCActivator.ServiceProvider.GetRequiredService<IDataService>();
    }

    private DeviceClientDto HeartbeatFor(string deviceId, string? deviceName, double cpu = 10)
    {
        return new DeviceClientDto
        {
            ID = deviceId,
            OrganizationID = _testData.Org1Id,
            DeviceName = deviceName ?? string.Empty,
            CpuUtilization = cpu,
            Is64Bit = true
        };
    }

    [TestMethod]
    public async Task Batch_AppliesFieldsToKnownDevices()
    {
        var updated = await _dataService.AddOrUpdateDevicesBatchAsync(new List<DeviceClientDto>
        {
            HeartbeatFor(_testData.Org1Device1.ID, "Renamed-One", cpu: 42),
            HeartbeatFor(_testData.Org1Device2.ID, "Renamed-Two", cpu: 7)
        });

        Assert.AreEqual(2, updated);

        var device1 = (await _dataService.GetDevice(_testData.Org1Device1.ID)).Value;
        Assert.AreEqual("Renamed-One", device1!.DeviceName);
        Assert.AreEqual(42, device1.CpuUtilization);
        Assert.IsTrue(device1.IsOnline);

        var device2 = (await _dataService.GetDevice(_testData.Org1Device2.ID)).Value;
        Assert.AreEqual("Renamed-Two", device2!.DeviceName);
    }

    [TestMethod]
    public async Task Batch_SkipsUnknownDevices_AndNeverCreates()
    {
        var updated = await _dataService.AddOrUpdateDevicesBatchAsync(new List<DeviceClientDto>
        {
            HeartbeatFor("NoSuchDevice", "Ghost"),
            HeartbeatFor(_testData.Org1Device1.ID, "Still-Here")
        });

        Assert.AreEqual(1, updated);
        Assert.IsNull((await _dataService.GetDevice("NoSuchDevice")).Value);
    }

    [TestMethod]
    public async Task Batch_EmptyInput_ReturnsZero()
    {
        Assert.AreEqual(0, await _dataService.AddOrUpdateDevicesBatchAsync(new List<DeviceClientDto>()));
        Assert.AreEqual(0, await _dataService.AddOrUpdateDevicesBatchAsync(null!));
    }

    [TestMethod]
    public async Task Batch_DuplicateDeviceIds_LatestWins()
    {
        var updated = await _dataService.AddOrUpdateDevicesBatchAsync(new List<DeviceClientDto>
        {
            HeartbeatFor(_testData.Org1Device1.ID, "First-Name", cpu: 11),
            HeartbeatFor(_testData.Org1Device1.ID, "Second-Name", cpu: 22)
        });

        // Both DTOs are applied in order; the last one wins.
        Assert.AreEqual(2, updated);

        var device = (await _dataService.GetDevice(_testData.Org1Device1.ID)).Value;
        Assert.AreEqual("Second-Name", device!.DeviceName);
        Assert.AreEqual(22, device.CpuUtilization);
    }

    [TestMethod]
    public async Task Batch_CpuThreshold_CreatesAlertOnce()
    {
        var settings = await _dataService.GetSettings();
        var overThreshold = settings.CpuThreshold + 5;

        await _dataService.AddOrUpdateDevicesBatchAsync(new List<DeviceClientDto>
        {
            HeartbeatFor(_testData.Org1Device1.ID, _testData.Org1Device1.DeviceName, cpu: overThreshold)
        });

        var alerts = _dataService.GetAlerts(_testData.Org1Admin1.Id)
            .Where(a => a.Message != null && a.Message.Contains("CPU utilization exceeded threshold"))
            .ToList();
        Assert.AreEqual(1, alerts.Count);

        // Second over-threshold heartbeat must not duplicate the alert.
        await _dataService.AddOrUpdateDevicesBatchAsync(new List<DeviceClientDto>
        {
            HeartbeatFor(_testData.Org1Device1.ID, _testData.Org1Device1.DeviceName, cpu: overThreshold)
        });

        alerts = _dataService.GetAlerts(_testData.Org1Admin1.Id)
            .Where(a => a.Message != null && a.Message.Contains("CPU utilization exceeded threshold"))
            .ToList();
        Assert.AreEqual(1, alerts.Count);

        // Dropping below threshold clears it.
        await _dataService.AddOrUpdateDevicesBatchAsync(new List<DeviceClientDto>
        {
            HeartbeatFor(_testData.Org1Device1.ID, _testData.Org1Device1.DeviceName, cpu: 1)
        });

        alerts = _dataService.GetAlerts(_testData.Org1Admin1.Id)
            .Where(a => a.Message != null && a.Message.Contains("CPU utilization exceeded threshold"))
            .ToList();
        Assert.AreEqual(0, alerts.Count);
    }
}
