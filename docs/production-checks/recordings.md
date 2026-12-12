# Production check A — Legacy session recordings (v1 → v2)

Read-only verification performed 2026-12-11 on branch `main` (.NET 10).
No code was modified for this check.

## Verified code facts

Source: `Server/Services/SessionRecordingSink.cs`

| Item | Verified value |
|---|---|
| v2 magic | `Encoding.ASCII.GetBytes("ZREC_V2\0")` — 8 bytes: `5A 52 45 43 5F 56 32 00` (line 31) |
| Recordings root | `Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "AppData", "recordings")` (lines 44–45) |
| Per-org directory | `<root>/<sanitized orgId>/` via `GetOrgRecordingsDirectory` (lines 47–51); empty orgId → `default` |
| Per-date subfolder | `<orgDir>/yyyy-MM-dd/` (lines 59–61) |
| File name (new recordings) | `{yyyy-MM-dd_HH-mm-ss}_{safeDevice}_{safeTechnician}.webm.enc` (line 74) |
| Encryption (v2) | AES-256-GCM, per-frame nonce/tag, key derived via `ISecretProtectionService.DeriveSubkey("zepwire:recording:aes256gcm:v2:{orgId}")` (lines 76, 183–186); 4-byte zero-length EOF sentinel |
| Playback gate | `GetDecryptedStream` (lines 150–181): `.webm` (plain, no `.enc`) is streamed raw; first 8 bytes equal to v2 magic → AES-GCM decrypt; **anything else throws `InvalidDataException`** |

Legacy v1 handling (lines 171–177, comment in code): v1 files are **not**
decrypted. The legacy key was derived from the public organization ID with a
fixed salt and no MAC, so anyone knowing the org ID could decrypt them. The
legacy decryption/migration path has been removed entirely.

Consumers that enumerate recordings:

- `Server/API/RecordingsController.cs` — lists `.webm` and `.webm.enc` and
  classifies each file via `SessionRecordingSink.ClassifyRecordingFile`
  (header-based: plain `.webm` / v2 magic / legacy-or-unknown). The DTO
  carries `IsLegacy`/`Playable`; the web UI shows a disabled **Legacy**
  badge instead of Play/Download for legacy rows. Stream/download call
  `GetDecryptedStream`, which refuses legacy files.
- `Server/Services/DataCleanupService.cs` lines 88, 149–150 — retention
  cleanup also matches `.webm` / `.webm.enc` under the same root.

`GetDecryptedStream` additionally enforces path containment: traversal
paths resolving outside the recordings directory are refused, and the
path is rebuilt from sanitized file-name segments.

## Local filesystem findings (this workstation, 2026-12-11)

| Path | Result |
|---|---|
| `Server/bin/Debug/net10.0/AppData/recordings` | **Absent** (no `AppData` under `Server/bin/Debug/net10.0`) |
| `Server/bin/Release/net10.0/AppData/recordings` | **Absent** (no `Server/bin/Release` tree present) |
| `Server/AppData/recordings` | **Absent** (no `Server/AppData` directory) |
| Repo-wide `recordings` directories | Only under test output: `Tests/Server.Tests/bin/Debug/net10.0/AppData/recordings` (the `net8.0` trees are stale pre-upgrade artifacts) |
| Repo-wide `*.webm` / `*.webm.enc` files | 4 files, all test artifacts (below) |

Test artifacts inspected (header bytes read directly):

| File | Size | First 8 bytes | Class |
|---|---|---|---|
| `Tests/Server.Tests/bin/Debug/net10.0/AppData/recordings/org-a/2026-12-11/2026-12-11_13-14-08_test-device_tester.webm.enc` | 76 B | `5A 52 45 43 5F 56 32 00` (`ZREC_V2\0`) | v2 |
| `Tests/Server.Tests/bin/Debug/net10.0/AppData/recordings/org-test-11/2026-12-11/2026-12-11_13-14-07_test-device_tester.webm.enc` | 91 B | `5A 52 45 43 5F 56 32 00` | v2 |
| `Tests/Server.Tests/bin/Debug/net8.0/AppData/recordings/org-a/2026-12-11/2026-12-11_12-56-20_test-device_tester.webm.enc` | 76 B | `5A 52 45 43 5F 56 32 00` | v2 |
| `Tests/Server.Tests/bin/Debug/net8.0/AppData/recordings/org-test-11/2026-12-11/2026-12-11_13-14-07_test-device_tester.webm.enc` | 91 B | `5A 52 45 43 5F 56 32 00` | v2 |

Conclusion for this workstation: **no production recordings and no v1 files
present locally.** This says nothing about the deployed server — run the
inventory below against the production `AppData/recordings` volume
(in Docker: the `zepwire_appdata` volume mounted at `/app/AppData`, see
`docker-compose/docker-compose.yml`).

## How to distinguish v1 vs v2

Classification is by **content, not extension** — v1 and v2 files share the
`.webm.enc` extension:

- **v2**: first 8 bytes exactly `5A 52 45 43 5F 56 32 00` (`ZREC_V2\0`).
- **plain**: file name ends `.webm` (not `.webm.enc`) — served raw by
  `GetDecryptedStream`; treat separately from encrypted recordings.
- **v1 / legacy**: `.webm.enc` whose first 8 bytes are **not** the v2 magic.
  The new build refuses these (`InvalidDataException`).
- **unknown**: file shorter than 8 bytes, unreadable, or any other extension.

## Read-only inventory script (PowerShell)

Run on the production host against the live recordings root. It only opens
files for reading (first 8 bytes) and writes nothing.

```powershell
# Inventory-Recordings.ps1 — read-only v1/v2 classification
param(
    [string]$Root = ".\AppData\recordings"   # e.g. Server\bin\Release\net10.0\AppData\recordings, or the Docker volume mount
)

$ErrorActionPreference = "Stop"
if (-not (Test-Path -LiteralPath $Root)) {
    Write-Output "ABSENT: $Root — no recordings directory (nothing to migrate)."
    return
}

$v2Magic = [byte[]](0x5A, 0x52, 0x45, 0x43, 0x5F, 0x56, 0x32, 0x00)  # "ZREC_V2\0"
$rootFull = (Resolve-Path -LiteralPath $Root).Path

$rows = foreach ($f in (Get-ChildItem -LiteralPath $Root -Recurse -File)) {
    $rel = $f.FullName.Substring($rootFull.Length).TrimStart('\')
    $org = ($rel -split '\\')[0]
    $class = "unknown"
    try {
        $fs = [System.IO.File]::OpenRead($f.FullName)
        try {
            $buf = New-Object byte[] 8
            $n = $fs.Read($buf, 0, 8)
            if ($n -eq 8 -and [System.Linq.Enumerable]::SequenceEqual($buf, $v2Magic)) {
                $class = "v2"
            } elseif ($f.Name -like "*.webm.enc") {
                $class = "v1-legacy"          # encrypted, but not v2 magic -> new build refuses
            } elseif ($f.Name -like "*.webm") {
                $class = "plain-webm"         # served raw; not encrypted
            }
        } finally { $fs.Dispose() }
    } catch { $class = "unknown" }

    [pscustomobject]@{ Org = $org; Class = $class; Bytes = $f.Length; Path = $f.FullName }
}

$rows | Format-Table Org, Class, Bytes, Path -AutoSize

Write-Output "`n--- Counts per org / class ---"
$rows | Group-Object Org, Class | Sort-Object Name | ForEach-Object {
    $bytes = ($_.Group | Measure-Object Bytes -Sum).Sum
    Write-Output ("{0}  count={1}  bytes={2}" -f $_.Name, $_.Count, $bytes)
}

Write-Output "`n--- Totals ---"
$rows | Group-Object Class | Sort-Object Name | ForEach-Object {
    Write-Output ("{0}: {1} file(s)" -f $_.Name, $_.Count)
}
```

Expected production layout under the root:
`<orgId>/<yyyy-MM-dd>/<timestamp>_<device>_<technician>.webm.enc`.

## Decision guidance

> **Warning: the new build cannot migrate v1 recordings.** The legacy
> decryption/migration path was removed entirely
> (`SessionRecordingSink.cs` lines 171–177). Once the new build is deployed,
> v1 files can no longer be played, downloaded, or converted by the server —
> `GetDecryptedStream` throws `InvalidDataException` for every non-v2,
> non-plain file. Migration, if wanted, must happen **offline with the old
> build before** the new build is deployed.

Procedure:

1. **Stop the server** (or run against a snapshot/copy) so files are not
   being written while you inventory them.
2. **Back up** the entire `AppData/recordings` tree before touching anything.
3. Run the inventory script above against production storage.
4. Branch on the result:
   - **No `v1-legacy` files** → nothing to migrate. Deploy the new build.
   - **`v1-legacy` files exist and must be kept** → migrate **offline with
     the old (pre-upgrade) build/tooling while it is still available**:
     decrypt/re-encrypt (or export) each v1 file to v2 format, verify
     playback of a sample per org, then re-run the inventory and confirm
     zero `v1-legacy` before deploying the new build. Do not deploy first
     and plan to migrate afterwards — that path no longer exists.
   - **`v1-legacy` files exist and will not be kept** → accept the loss
     explicitly: notify affected users/technicians that pre-upgrade
     recordings will no longer be playable, agree a retention/communication
     date, then quarantine or delete the v1 files (keep the backup from
     step 2 for the agreed period). Note that until they are removed, the
     Recordings UI will still list them but stream/download will fail.
5. After deploying the new build, re-run the inventory: expect only `v2`
   (and any pre-existing `plain-webm`) files, and spot-check playback via
   `GET /api/Recordings/stream/{dateFolder}/{fileName}`.

Also check `DataRetentionInDays` (Settings, default 90): `DataCleanupService`
deletes aged `.webm`/`.webm.enc` files, so some v1 files may already have
been pruned — the inventory count is the ground truth, not the UI listing.

## Code gaps / recommendations (no code changes made)

1. **Resolved (FU6)**: `RecordingsController` now classifies each file by
   header (`ClassifyRecordingFile`) and the DTO carries `IsLegacy`/
   `Playable`; the web UI shows a disabled Legacy badge instead of a broken
   playback link. Legacy files remain listed (for inventory/retention) but
   are not playable or downloadable.
2. **No built-in inventory/migration tooling ships with the new build.**
   Recommendation: keep the old build's migration path available as a
   standalone offline tool for one release cycle, or document the exact
   old-build procedure in the upgrade runbook.
3. **Plain `.webm` bypass**: any `.webm` file placed in an org directory is
   streamed raw without encryption checks (`GetDecryptedStream` lines
   157–160). Recommendation: confirm no plain `.webm` files exist in
   production (inventory class `plain-webm`); consider restricting the raw
   path to a legacy-import scenario only.
