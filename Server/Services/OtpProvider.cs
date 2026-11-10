using Zepwire.Shared.Helpers;
using Microsoft.Extensions.Caching.Distributed;

namespace Zepwire.Server.Services;

public interface IOtpProvider
{
    bool Exists(string otp);
    string GetOtp(string deviceId);
    bool OtpMatchesDevice(string otp, string deviceId);
}

public class OtpProvider : IOtpProvider
{
    private readonly IDistributedCache _cache;

    public OtpProvider(IDistributedCache cache)
    {
        _cache = cache;
    }

    public bool Exists(string otp)
    {
        return _cache.GetStringAsync(OtpCacheKey(otp)).GetAwaiter().GetResult() is not null;
    }

    public string GetOtp(string deviceId)
    {
        var otp = RandomGenerator.GenerateString(16);
        _cache.SetStringAsync(
                OtpCacheKey(otp),
                deviceId,
                new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(1) })
            .GetAwaiter()
            .GetResult();
        return otp;
    }

    public bool OtpMatchesDevice(string otp, string deviceId)
    {
        var cachedDevice = _cache.GetStringAsync(OtpCacheKey(otp)).GetAwaiter().GetResult();
        return cachedDevice == deviceId;
    }

    private static string OtpCacheKey(string otp) => $"Zepwire_Otp:{otp}";
}
