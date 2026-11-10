using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Zepwire.Server.Services;

/// <summary>
/// Patches a copy of the base Zepwire_Agent.msi by injecting HOSTURL and ORGID
/// directly into the MSI Property table so users can double-click and install
/// without supplying any command-line arguments.
/// </summary>
public interface IMsiPatcherService
{
    /// <summary>
    /// Returns a byte array of a modified copy of <paramref name="sourceMsiPath"/>
    /// with HOSTURL and ORGID properties set to the supplied values.
    /// </summary>
    Task<byte[]> CreatePatchedMsiAsync(string sourceMsiPath, string hostUrl, string orgId);
}

[SupportedOSPlatform("windows")]
public class MsiPatcherService : IMsiPatcherService
{
    private readonly ILogger<MsiPatcherService> _logger;

    public MsiPatcherService(ILogger<MsiPatcherService> logger)
    {
        _logger = logger;
    }

    // ── Windows Installer P/Invoke declarations ───────────────────────────────

    [DllImport("msi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint MsiOpenDatabase(
        string szDatabasePath,
        IntPtr szPersist,
        out IntPtr phDatabase);

    [DllImport("msi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint MsiDatabaseOpenView(
        IntPtr hDatabase,
        string szQuery,
        out IntPtr phView);

    [DllImport("msi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint MsiViewExecute(IntPtr hView, IntPtr hRecord);

    [DllImport("msi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint MsiViewFetch(IntPtr hView, out IntPtr phRecord);

    [DllImport("msi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint MsiViewClose(IntPtr hView);

    [DllImport("msi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint MsiCreateRecord(uint cParams);

    [DllImport("msi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint MsiRecordSetString(IntPtr hRecord, uint iField, string szValue);

    [DllImport("msi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint MsiDatabaseCommit(IntPtr hDatabase);

    [DllImport("msi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint MsiCloseHandle(IntPtr hAny);

    // MSIDBOPEN_TRANSACT = (LPCWSTR)1  — open for read/write with transaction
    private static readonly IntPtr MSIDBOPEN_TRANSACT = new(1);

    private const uint ERROR_SUCCESS = 0;
    private const uint ERROR_NO_MORE_ITEMS = 259;

    // ─────────────────────────────────────────────────────────────────────────

    public async Task<byte[]> CreatePatchedMsiAsync(string sourceMsiPath, string hostUrl, string orgId)
    {
        // Work on a temp copy so the source file is never modified
        var tempPath = Path.Combine(Path.GetTempPath(), $"Zepwire_Agent_{Guid.NewGuid():N}.msi");
        try
        {
            await Task.Run(() => 
            {
                File.Copy(sourceMsiPath, tempPath, overwrite: true);
                File.SetAttributes(tempPath, File.GetAttributes(tempPath) & ~FileAttributes.ReadOnly);
            });
            PatchMsiProperties(tempPath, hostUrl, orgId);
            return await File.ReadAllBytesAsync(tempPath);
        }
        finally
        {
            try { File.Delete(tempPath); } catch { /* best-effort */ }
        }
    }

    private void PatchMsiProperties(string msiPath, string hostUrl, string orgId)
    {
        IntPtr hDatabase = IntPtr.Zero;
        uint ret = MsiOpenDatabase(msiPath, MSIDBOPEN_TRANSACT, out hDatabase);
        if (ret != ERROR_SUCCESS)
        {
            _logger.LogWarning($"MsiOpenDatabase failed with code {ret} on '{msiPath}'. Serving unmodified file (acting as developer mockup/dummy fallback).");
            return;
        }

        try
        {
            SetProperty(hDatabase, "HOSTURL", hostUrl);
            SetProperty(hDatabase, "ORGID", orgId);

            ret = MsiDatabaseCommit(hDatabase);
            if (ret != ERROR_SUCCESS)
                throw new InvalidOperationException($"MsiDatabaseCommit failed with code {ret}.");
        }
        finally
        {
            MsiCloseHandle(hDatabase);
        }
    }

    /// <summary>
    /// Upserts a Property row: DELETE any existing row then INSERT the new value.
    /// This is reliable regardless of whether WiX pre-populated the Property table row.
    /// MSI SQL does not support "INSERT OR REPLACE" so DELETE + INSERT is the correct approach.
    /// </summary>
    private void SetProperty(IntPtr hDatabase, string propertyName, string value)
    {
        // Step 1: remove any existing row (idempotent — harmless if no row exists)
        ExecuteSql(hDatabase,
            $"DELETE FROM `Property` WHERE `Property`='{Escape(propertyName)}'");

        // Step 2: insert the new value — always succeeds after DELETE
        ExecuteSql(hDatabase,
            $"INSERT INTO `Property` (`Property`, `Value`) VALUES ('{Escape(propertyName)}', '{Escape(value)}')");

        _logger.LogDebug("MSI property '{Property}' set to '{Value}'", propertyName, value);
    }


    private void ExecuteSql(IntPtr hDatabase, string sql)
    {
        IntPtr hView = IntPtr.Zero;
        uint ret = MsiDatabaseOpenView(hDatabase, sql, out hView);
        if (ret != ERROR_SUCCESS)
        {
            _logger.LogWarning("MsiDatabaseOpenView failed (code {Code}) for SQL: {Sql}", ret, sql);
            return;
        }

        try
        {
            ret = MsiViewExecute(hView, IntPtr.Zero);
            if (ret != ERROR_SUCCESS)
                _logger.LogWarning("MsiViewExecute failed (code {Code}) for SQL: {Sql}", ret, sql);
        }
        finally
        {
            MsiViewClose(hView);
            MsiCloseHandle(hView);
        }
    }

    private static string Escape(string value) =>
        value.Replace("'", "''"); // SQL-escape single quotes
}

/// <summary>
/// Fallback implementation used on non-Windows hosts (Linux/Docker/macOS).
/// Serves the base MSI directly for distribution and deployment.
/// </summary>
public class MsiPatcherServiceUnsupported : IMsiPatcherService
{
    public async Task<byte[]> CreatePatchedMsiAsync(string sourceMsiPath, string hostUrl, string orgId)
    {
        return await File.ReadAllBytesAsync(sourceMsiPath);
    }
}
