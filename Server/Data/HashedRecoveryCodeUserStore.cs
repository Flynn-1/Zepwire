using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Zepwire.Shared.Entities;

namespace Zepwire.Server.Data;

/// <summary>
/// EF user store that persists two-factor recovery codes as SHA-256 hashes
/// instead of the stock Identity behaviour of storing them in plain text in
/// AspNetUserTokens. Codes are normalized (dashes/spaces removed, upper-cased)
/// before hashing so users can type them with or without formatting.
/// Legacy plain-text rows still redeem once; remaining codes are re-hashed
/// immediately after a successful legacy redemption.
/// </summary>
public class HashedRecoveryCodeUserStore
    : UserStore<ZepwireUser, IdentityRole, AppDb, string, IdentityUserClaim<string>, IdentityUserRole<string>, IdentityUserLogin<string>, IdentityUserToken<string>, IdentityRoleClaim<string>>,
      IUserTwoFactorRecoveryCodeStore<ZepwireUser>
{
    private const string RecoveryCodeTokenName = "RecoveryCodes";

    public HashedRecoveryCodeUserStore(AppDb context, IdentityErrorDescriber describer)
        : base(context, describer)
    {
    }

    public override async Task ReplaceCodesAsync(ZepwireUser user, IEnumerable<string> recoveryCodes, CancellationToken cancellationToken = default)
    {
        var hashed = recoveryCodes.Select(HashCode);
        await base.ReplaceCodesAsync(user, hashed, cancellationToken);
        await Context.SaveChangesAsync(cancellationToken);
    }

    public override async Task<bool> RedeemCodeAsync(ZepwireUser user, string code, CancellationToken cancellationToken = default)
    {
        var normalized = NormalizeCode(code);
        if (await base.RedeemCodeAsync(user, HashNormalized(normalized), cancellationToken))
        {
            await Context.SaveChangesAsync(cancellationToken);
            return true;
        }

        // Legacy fallback: rows written before hashing was enabled hold plain codes.
        if (await base.RedeemCodeAsync(user, code, cancellationToken))
        {
            await HashRemainingCodesAsync(user, cancellationToken);
            return true;
        }

        return false;
    }

    public override Task<int> CountCodesAsync(ZepwireUser user, CancellationToken cancellationToken = default)
        => base.CountCodesAsync(user, cancellationToken);

    internal static string NormalizeCode(string code)
        => code.Replace("-", string.Empty).Replace(" ", string.Empty).ToUpperInvariant();

    internal static string HashCode(string code)
        => HashNormalized(NormalizeCode(code));

    private static string HashNormalized(string normalizedCode)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalizedCode))).ToLowerInvariant();

    internal static bool IsHashed(string value)
        => value.Length == 64 && value.All(Uri.IsHexDigit);

    private async Task HashRemainingCodesAsync(ZepwireUser user, CancellationToken cancellationToken)
    {
        var token = await FindTokenAsync(user, "[AspNetUserStore]", RecoveryCodeTokenName, cancellationToken);
        if (token == null || string.IsNullOrEmpty(token.Value))
        {
            return;
        }

        var segments = token.Value.Split(';', StringSplitOptions.RemoveEmptyEntries);
        if (segments.All(IsHashed))
        {
            return;
        }

        token.Value = string.Join(";", segments.Select(s => IsHashed(s) ? s : HashCode(s)));
        Context.Update(token);
        await Context.SaveChangesAsync(cancellationToken);
    }
}
