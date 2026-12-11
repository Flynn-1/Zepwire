using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Options;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Zepwire.Server.Services;

namespace Zepwire.Server.Tests;

[TestClass]
public class OtpProviderTests
{
    private sealed class InMemoryDistributedCache : IDistributedCache
    {
        private readonly Dictionary<string, byte[]> _store = new();

        public byte[]? Get(string key) => _store.TryGetValue(key, out var value) ? value : null;

        public Task<byte[]?> GetAsync(string key, CancellationToken token = default)
            => Task.FromResult(Get(key));

        public void Refresh(string key) { }

        public Task RefreshAsync(string key, CancellationToken token = default) => Task.CompletedTask;

        public void Remove(string key) => _store.Remove(key);

        public Task RemoveAsync(string key, CancellationToken token = default)
        {
            _store.Remove(key);
            return Task.CompletedTask;
        }

        public void Set(string key, byte[] value, DistributedCacheEntryOptions options) => _store[key] = value;

        public Task SetAsync(string key, byte[] value, DistributedCacheEntryOptions options, CancellationToken token = default)
        {
            _store[key] = value;
            return Task.CompletedTask;
        }
    }

    private static OtpProvider CreateProvider(out InMemoryDistributedCache cache)
    {
        cache = new InMemoryDistributedCache();
        return new OtpProvider(cache);
    }

    [TestMethod]
    public void OtpMatchesDevice_MatchingDevice_ReturnsTrue()
    {
        var provider = CreateProvider(out _);
        var otp = provider.GetOtp("device-123");

        Assert.IsTrue(provider.OtpMatchesDevice(otp, "device-123"));
    }

    [TestMethod]
    public void OtpMatchesDevice_DifferentDeviceSameLength_ReturnsFalse()
    {
        var provider = CreateProvider(out _);
        var otp = provider.GetOtp("device-123");

        Assert.IsFalse(provider.OtpMatchesDevice(otp, "device-124"));
    }

    [TestMethod]
    public void OtpMatchesDevice_DifferentLength_ReturnsFalse()
    {
        var provider = CreateProvider(out _);
        var otp = provider.GetOtp("device-123");

        Assert.IsFalse(provider.OtpMatchesDevice(otp, "device-1234"));
        Assert.IsFalse(provider.OtpMatchesDevice(otp, "device-12"));
    }

    [TestMethod]
    public void OtpMatchesDevice_UnknownOtp_ReturnsFalse()
    {
        var provider = CreateProvider(out _);

        Assert.IsFalse(provider.OtpMatchesDevice("no-such-otp", "device-123"));
    }

    [TestMethod]
    public void OtpMatchesDevice_NullDeviceId_ReturnsFalse()
    {
        var provider = CreateProvider(out _);
        var otp = provider.GetOtp("device-123");

        Assert.IsFalse(provider.OtpMatchesDevice(otp, null!));
    }
}
