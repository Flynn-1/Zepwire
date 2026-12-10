using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Zepwire.Server.Data;
using Zepwire.Shared;
using System.Security.Cryptography;
using System.Text;

namespace Zepwire.Server.Auth;

/// <summary>
/// Validates the agent device verification token presented in the
/// <see cref="AppConstants.DeviceVerificationTokenHeaderName"/> header
/// (F-03). Used by unauthenticated-by-design download endpoints so only
/// enrolled devices can fetch update packages/hashes. When an organization
/// is supplied, the token-owning device must belong to it.
/// </summary>
public static class DeviceTokenValidation
{
    public static bool FixedTimeEquals(string? a, string? b)
    {
        if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b))
        {
            return false;
        }

        var bytesA = Encoding.UTF8.GetBytes(a);
        var bytesB = Encoding.UTF8.GetBytes(b);
        return bytesA.Length == bytesB.Length && CryptographicOperations.FixedTimeEquals(bytesA, bytesB);
    }

    public static async Task<bool> IsValidDeviceTokenAsync(
        AppDb db, HttpRequest request, string? expectedOrganizationId = null)
    {
        var token = request.Headers[AppConstants.DeviceVerificationTokenHeaderName].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(token))
        {
            return false;
        }

        // Constant-time-ish lookup by token value, then fixed-time confirm.
        var device = await db.Devices.FirstOrDefaultAsync(d => d.ServerVerificationToken == token);
        if (device is null || !FixedTimeEquals(device.ServerVerificationToken, token))
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(expectedOrganizationId) &&
            !string.Equals(device.OrganizationID, expectedOrganizationId, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return true;
    }
}
