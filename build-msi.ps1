# build-msi.ps1
# Builds Zepwire_Agent.exe and the Agent + Unified MSI installers.
# Requires: .NET 8 SDK, WiX Toolset v3.x (candle.exe / light.exe / heat.exe)

$ErrorActionPreference = "Stop"

# ─── Directories ────────────────────────────────────────────────────────────
$buildDir       = "$PSScriptRoot\build_output"
$publishServer  = "$buildDir\Server"
$publishAgent   = "$buildDir\Agent"

$msiOut                     = "$PSScriptRoot\Zepwire.msi"
$agentMsiOut                = "$buildDir\Zepwire_Agent.msi"
$localAgentMsiContentPath   = "$PSScriptRoot\Server\wwwroot\Content\Zepwire_Agent.msi"
$localUnifiedMsiContentPath = "$PSScriptRoot\Server\wwwroot\Content\Zepwire.msi"

# ─── Version ────────────────────────────────────────────────────────────────
[xml]$props   = Get-Content "$PSScriptRoot\Directory.Build.props"
$appVersion   = $props.Project.PropertyGroup.Version
if ([string]::IsNullOrWhiteSpace($appVersion)) { $appVersion = "1.0.0" }
Write-Host "Building version $appVersion based on Directory.Build.props..." -ForegroundColor Cyan

# ─── Clean stale MSIs ───────────────────────────────────────────────────────
foreach ($path in @($localAgentMsiContentPath, $localUnifiedMsiContentPath)) {
    if (Test-Path $path) {
        Write-Host "Removing $path..." -ForegroundColor Yellow
        Remove-Item $path -Force
    }
}

# ─── Clean and recreate build directories ───────────────────────────────────
Write-Host "Creating clean build directories..." -ForegroundColor Cyan
if (Test-Path $buildDir) { Remove-Item $buildDir -Recurse -Force -ErrorAction SilentlyContinue }
New-Item -ItemType Directory -Path $publishServer -Force | Out-Null
New-Item -ItemType Directory -Path $publishAgent -Force | Out-Null

# ─── Locate WiX tools ────────────────────────────────────────────────────────
$candlePath = "candle.exe"
$lightPath  = "light.exe"
$heatPath   = "heat.exe"
$wixBinDir  = "C:\Program Files (x86)\WiX Toolset v3.14\bin"

$hasCandle = Get-Command $candlePath -ErrorAction SilentlyContinue
$hasLight  = Get-Command $lightPath  -ErrorAction SilentlyContinue
$hasHeat   = Get-Command $heatPath   -ErrorAction SilentlyContinue

if (-not $hasCandle -or -not $hasLight -or -not $hasHeat) {
    if ((Test-Path "$wixBinDir\candle.exe") -and
        (Test-Path "$wixBinDir\light.exe")  -and
        (Test-Path "$wixBinDir\heat.exe")) {
        $candlePath = "$wixBinDir\candle.exe"
        $lightPath  = "$wixBinDir\light.exe"
        $heatPath   = "$wixBinDir\heat.exe"
    } else {
        Write-Warning "`n[WARNING] WiX Toolset (candle.exe / light.exe / heat.exe) was not found."
        Write-Warning "Install from https://wixtoolset.org/ to compile the final MSI."
        Write-Host "Compiled binaries are ready under $buildDir" -ForegroundColor Cyan
        Exit 0
    }
}

# ─── Publish: Zepwire_Agent.exe (Single unified binary) ──────────────────────
Write-Host "`nPublishing Zepwire_Agent.exe..." -ForegroundColor Green
dotnet publish Agent/Agent.csproj `
    -c Release -r win-x64 -f net10.0-windows `
    -o $publishAgent `
    --self-contained true `
    -p:PublishSingleFile=true `
    -nodeReuse:false `
    -p:UseSharedCompilation=false
if ($LASTEXITCODE -ne 0) { Write-Error "Agent publish FAILED!"; Exit 1 }

# ─── Publish: Zepwire_Updater.exe (required by Agent's preferred update path) ─
Write-Host "`nPublishing Zepwire_Updater.exe..." -ForegroundColor Green
dotnet publish Updater/Updater.csproj `
    -c Release -r win-x64 `
    -o $publishAgent `
    --self-contained true `
    -p:PublishSingleFile=true `
    -nodeReuse:false `
    -p:UseSharedCompilation=false
if ($LASTEXITCODE -ne 0) { Write-Error "Updater publish FAILED!"; Exit 1 }

# ─── Verify required binary exists before WiX ────────────────────────────────
if (-not (Test-Path "$publishAgent\Zepwire_Agent.exe")) {
    Write-Error "Required binary not found after publish: $publishAgent\Zepwire_Agent.exe"
    Exit 1
}
if (-not (Test-Path "$publishAgent\Zepwire_Updater.exe")) {
    Write-Error "Required binary not found after publish: $publishAgent\Zepwire_Updater.exe"
    Exit 1
}
Write-Host "Zepwire_Agent.exe verified." -ForegroundColor Green

# ─── WiX: Compile Agent-only MSI ─────────────────────────────────────────────
Write-Host "`nCompiling Agent MSI (candle)..." -ForegroundColor Green
& $candlePath -arch x64 -ext WixUtilExtension `
    Setup/AgentProduct.wxs `
    -dAgentPublishDir="$publishAgent" `
    -dVersion="$appVersion" `
    -o "$buildDir\"
if ($LASTEXITCODE -ne 0) { Write-Error "WiX candle (Agent MSI) FAILED!"; Exit 1 }

Write-Host "Linking Agent MSI (light)..." -ForegroundColor Green
& $lightPath -ext WixUtilExtension -ext WixUIExtension `
    "$buildDir\AgentProduct.wixobj" `
    -out $agentMsiOut
if ($LASTEXITCODE -ne 0) { Write-Error "WiX light (Agent MSI) FAILED!"; Exit 1 }

# ─── Copy Agent MSI to server content directories ────────────────────────────
Write-Host "Copying Agent MSI to server content..." -ForegroundColor Green
New-Item -ItemType Directory -Path "$PSScriptRoot\Server\wwwroot\Content"       -Force | Out-Null
New-Item -ItemType Directory -Path "$PSScriptRoot\Zepwire.Web\public\Content"   -Force | Out-Null
Copy-Item $agentMsiOut $localAgentMsiContentPath                                           -Force
Copy-Item $agentMsiOut "$PSScriptRoot\Zepwire.Web\public\Content\Zepwire_Agent.msi"       -Force

# ─── Publish: Zepwire Server ─────────────────────────────────────────────────
Write-Host "`nPublishing Zepwire Server..." -ForegroundColor Green
dotnet publish Server/Server.csproj `
    -c Release -r win-x64 `
    -o $publishServer `
    --self-contained true `
    -p:PublishSingleFile=true `
    -nodeReuse:false `
    -p:UseSharedCompilation=false
if ($LASTEXITCODE -ne 0) { Write-Error "Server publish FAILED!"; Exit 1 }

# ─── WiX: Harvest server static files ────────────────────────────────────────
Write-Host "`nHarvesting server web files (heat)..." -ForegroundColor Green
& $heatPath dir "$publishServer\wwwroot" `
    -cg ServerWebFiles -dr ServerWebFolder -srd -ke -sreg -sfrag -ag `
    -var var.ServerWebDir -out "$PSScriptRoot\Setup\ServerWebFiles.wxs"
if ($LASTEXITCODE -ne 0) { Write-Error "WiX heat FAILED!"; Exit 1 }

# ─── WiX: Compile Unified MSI ────────────────────────────────────────────────
Write-Host "Compiling Unified MSI (candle)..." -ForegroundColor Green
& $candlePath -arch x64 -ext WixUtilExtension `
    Setup/Product.wxs `
    Setup/ServerWebFiles.wxs `
    -dServerPublishDir="$publishServer" `
    -dServerWebDir="$publishServer\wwwroot" `
    -dAgentPublishDir="$publishAgent" `
    -dVersion="$appVersion" `
    -o "$buildDir\"
if ($LASTEXITCODE -ne 0) { Write-Error "WiX candle (Unified MSI) FAILED!"; Exit 1 }

Write-Host "Linking Unified MSI (light)..." -ForegroundColor Green
& $lightPath -ext WixUtilExtension -ext WixUIExtension `
    "$buildDir\Product.wixobj" `
    "$buildDir\ServerWebFiles.wixobj" `
    -out $msiOut
if ($LASTEXITCODE -ne 0) { Write-Error "WiX light (Unified MSI) FAILED!"; Exit 1 }

Copy-Item $msiOut $localUnifiedMsiContentPath -Force

# ─── Summary ──────────────────────────────────────────────────────────────────
$agentMB   = [math]::Round((Get-Item $localAgentMsiContentPath).Length   / 1MB, 1)
$unifiedMB = [math]::Round((Get-Item $localUnifiedMsiContentPath).Length / 1MB, 1)

Write-Host "`n=========================================" -ForegroundColor Green
Write-Host "  Build complete!" -ForegroundColor Green
Write-Host "=========================================" -ForegroundColor Green
Write-Host "  Agent MSI:   $localAgentMsiContentPath ($agentMB MB)"
Write-Host "  Unified MSI: $localUnifiedMsiContentPath ($unifiedMB MB)"
Write-Host ""
Write-Host "Silent install test command (MSI):" -ForegroundColor Cyan
Write-Host "  msiexec /i build_output\Zepwire_Agent.msi HOSTURL=`"http://yourserver`" ORGID=`"your-org-id`" /quiet /norestart"
Write-Host ""
