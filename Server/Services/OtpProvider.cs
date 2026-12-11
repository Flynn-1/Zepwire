using System.Security.Cryptography;
using System.Text;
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
        if (cachedDevice is null || deviceId is null)
        {
            return false;
        }

        var cachedBytes = Encoding.UTF8.GetBytes(cachedDevice);
        var deviceBytes = Encoding.UTF8.GetBytes(deviceId);
        if (cachedBytes.Length != deviceBytes.Length)
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(cachedBytes, deviceBytes);
    }

    private static string OtpCacheKey(string otp) => $"Zepwire_Otp:{otp}";
}
