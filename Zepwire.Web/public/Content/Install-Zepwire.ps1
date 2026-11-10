#Requires -Version 5.1
<#
.SYNOPSIS
    Zepwire Remote Management Agent - Windows Installer
    Version : 7.8.0
    Platform: Windows x64

.DESCRIPTION
    Downloads and silently installs the Zepwire Agent MSI on Windows.
    HostName and Organization are injected by the Zepwire server at download time.

.NOTES
    Run as Administrator. The server pre-fills HostName and Organization below.
#>

# ── Server-injected values (DO NOT RENAME these variables) ──────────────────────
[string]$HostName = $null
[string]$Organization = $null

# ── Script body ─────────────────────────────────────────────────────────────────
$ErrorActionPreference = "Stop"

$ZEPWIRE_VERSION = "7.8.0"
$MSI_FILENAME = "Zepwire_Agent.msi"
$EXE_FILENAME = "Zepwire_Installer.exe"

function Write-Banner {
    Write-Host ""
    Write-Host "==========================================================" -ForegroundColor Cyan
    Write-Host "  Zepwire Remote Management Agent v$ZEPWIRE_VERSION" -ForegroundColor Cyan
    Write-Host "  Platform : Windows x64" -ForegroundColor Cyan
    Write-Host "==========================================================" -ForegroundColor Cyan
    Write-Host ""
}

function Test-Administrator {
    $id = [System.Security.Principal.WindowsIdentity]::GetCurrent()
    $p = New-Object System.Security.Principal.WindowsPrincipal($id)
    return $p.IsInRole([System.Security.Principal.WindowsBuiltInRole]::Administrator)
}

function Get-FileFromUrl {
    param([string]$Url, [string]$OutPath, [string]$Label)
    Write-Host "  Downloading $Label ..." -ForegroundColor Gray
    $wc = New-Object System.Net.WebClient
    $wc.Headers.Add("User-Agent", "ZepwireInstaller/$ZEPWIRE_VERSION (Windows)")
    $wc.DownloadFile($Url, $OutPath)
    $sizeMb = [Math]::Round((Get-Item $OutPath).Length / 1MB, 1)
    Write-Host "  Downloaded $Label ($sizeMb MB)" -ForegroundColor Green
}

# ── Validate injected parameters ────────────────────────────────────────────────
if ([string]::IsNullOrWhiteSpace($HostName)) {
    Write-Host "[ERROR] HostName was not injected by the server. Download this script from your Zepwire dashboard." -ForegroundColor Red
    exit 1
}
$HostName = $HostName.TrimEnd("/")

if ([string]::IsNullOrWhiteSpace($Organization)) { $Organization = "0" }

Write-Banner

if (-not (Test-Administrator)) {
    Write-Host "[ERROR] This installer must be run as Administrator." -ForegroundColor Red
    Write-Host "        Right-click PowerShell and choose 'Run as Administrator'." -ForegroundColor Red
    exit 1
}

Write-Host "[1/5] Parameters resolved:" -ForegroundColor Yellow
Write-Host "      Server  : $HostName" -ForegroundColor Gray
Write-Host "      Org ID  : $Organization" -ForegroundColor Gray

# ── Download ────────────────────────────────────────────────────────────────────
Write-Host ""
Write-Host "[2/5] Downloading Zepwire Agent installer ..." -ForegroundColor Yellow

$tempDir = Join-Path $env:TEMP "ZepwireInstall_$(Get-Random)"
New-Item -ItemType Directory -Path $tempDir -Force | Out-Null

$msiUrl = "$HostName/Content/$MSI_FILENAME"
$msiPath = Join-Path $tempDir $MSI_FILENAME
$useMsi = $true

try {
    Get-FileFromUrl -Url $msiUrl -OutPath $msiPath -Label $MSI_FILENAME
}
catch {
    Write-Host "  [WARN] MSI unavailable ($($_.Exception.Message)). Falling back to EXE ..." -ForegroundColor Yellow
    $useMsi = $false
    $exeUrl = "$HostName/Content/$EXE_FILENAME"
    $exePath = Join-Path $tempDir $EXE_FILENAME
    Get-FileFromUrl -Url $exeUrl -OutPath $exePath -Label $EXE_FILENAME
}

# ── Install ──────────────────────────────────────────────────────────────────────
Write-Host ""
Write-Host "[3/5] Installing Zepwire Agent ..." -ForegroundColor Yellow

try {
    if ($useMsi) {
        $logPath = Join-Path $tempDir "install.log"
        $msiArgs = @(
            "/i", "`"$msiPath`"",
            "HOSTURL=`"$HostName`"",
            "ORGID=`"$Organization`"",
            "/quiet", "/norestart",
            "/l*v", "`"$logPath`""
        )
        $proc = Start-Process -FilePath "msiexec.exe" -ArgumentList $msiArgs -Wait -PassThru
        if ($proc.ExitCode -notin @(0, 1641, 3010)) {
            $tail = if (Test-Path $logPath) { Get-Content $logPath -Tail 30 | Out-String } else { "(no log)" }
            throw "msiexec exited with code $($proc.ExitCode).`nLog tail:`n$tail"
        }
        if ($proc.ExitCode -eq 3010) {
            Write-Host "  [INFO] A reboot is required to complete installation." -ForegroundColor Yellow
        }
    }
    else {
        $proc = Start-Process -FilePath $exePath -ArgumentList "--silent", "--host", $HostName, "--org", $Organization -Wait -PassThru
        if ($proc.ExitCode -ne 0) { throw "Installer exited with code $($proc.ExitCode)." }
    }
}
catch {
    Write-Host ""
    Write-Host "[ERROR] Installation failed: $($_.Exception.Message)" -ForegroundColor Red
    Write-Host "        Temp files: $tempDir" -ForegroundColor Gray
    exit 1
}

# ── Verify ───────────────────────────────────────────────────────────────────────
Write-Host ""
Write-Host "[4/5] Verifying installation ..." -ForegroundColor Yellow
$agentSvc = Get-Service -Name "Zepwire_Service" -ErrorAction SilentlyContinue
$serverSvc = Get-Service -Name "Zepwire_Server"  -ErrorAction SilentlyContinue
if ($agentSvc) { Write-Host "  Zepwire_Service : $($agentSvc.Status)"  -ForegroundColor Gray }
else { Write-Host "  [WARN] Zepwire_Service not found in SCM." -ForegroundColor Yellow }
if ($serverSvc) { Write-Host "  Zepwire_Server  : $($serverSvc.Status)"  -ForegroundColor Gray }

# ── Cleanup ──────────────────────────────────────────────────────────────────────
Write-Host ""
Write-Host "[5/5] Cleaning up temp files ..." -ForegroundColor Yellow
try { Remove-Item $tempDir -Recurse -Force -ErrorAction SilentlyContinue } catch {}

# ── Done ─────────────────────────────────────────────────────────────────────────
Write-Host ""
Write-Host "==========================================================" -ForegroundColor Green
Write-Host "  Zepwire Agent v$ZEPWIRE_VERSION installed successfully!" -ForegroundColor Green
Write-Host "  Server : $HostName"                                       -ForegroundColor Green
Write-Host "  Org ID : $Organization"                                   -ForegroundColor Green
Write-Host "==========================================================" -ForegroundColor Green
Write-Host ""
