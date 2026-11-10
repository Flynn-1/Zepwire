using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Zepwire.Server.Services;
using Zepwire.Shared.Entities;
using System.Threading.Tasks;

namespace Zepwire.Server.Tests;

[TestClass]
public class SettingsCacheTests
{
    private TestData _testData = null!;
    private IDataService _dataService = null!;

    [TestInitialize]
    public async Task Init()
    {
        _testData = new TestData();
        await _testData.Init();
        _dataService = IoCActivator.ServiceProvider.GetRequiredService<IDataService>();
    }

    [TestMethod]
    public async Task GetSettings_ReturnsCachedValue()
    {
        var settings = await _dataService.GetSettings();
        Assert.IsNotNull(settings);

        var settingsAgain = await _dataService.GetSettings();
        Assert.AreSame(settings, settingsAgain, "Subsequent calls should return the same cached instance.");
    }

    [TestMethod]
    public async Task SaveSettings_InvalidatesCache()
    {
        var settings = await _dataService.GetSettings();
        Assert.IsNotNull(settings);

        settings.ServerUrl = "NewServerName";
        await _dataService.SaveSettings(settings);

        var newSettings = await _dataService.GetSettings();
        Assert.AreNotSame(settings, newSettings, "Cache should be invalidated after SaveSettings is called.");
        Assert.AreEqual("NewServerName", newSettings.ServerUrl);
    }
}
