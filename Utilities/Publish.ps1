<#
.SYNOPSIS
   Publishes the Zepwire clients.
.DESCRIPTION
   Publishes the Zepwire clients.
   To deploy the server, supply the following arguments: -rid win-x64 -outdir path\to\dir -hostname https://mysite.mydomain.com
.COPYRIGHT
   Copyright 2023 Zepwire Networks.  All rights reserved.
.EXAMPLE
   Run it from the Utilities folder (located in the solution directory).
   Or run "powershell -f Publish.ps1 -rid win-x64 -outdir path\to\dir -hostname https://mysite.mydomain.com
#>

[System.Diagnostics.CodeAnalysis.SuppressMessageAttribute("PSAvoidUsingPlainTextForSharedSecrets", "CertificatePassword")]
param (
    [string]$OutDir = "",
    # RIDs are described here: https://docs.microsoft.com/en-us/dotnet/core/rid-catalog
    [string]$RID = "",
    [string]$CertificatePath = "",
    [System.Security.SecureString]$CertificatePassword = $null,
    [string]$CurrentVersion = ""
)



$ErrorActionPreference = "Stop"
$InstallerDir = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer"
$VsWhere = "$InstallerDir\vswhere.exe"
$MSBuildPath = (&"$VsWhere" -latest -products * -find "\MSBuild\Current\Bin\MSBuild.exe").Trim()
$Root = (Get-Item -Path $PSScriptRoot).Parent.FullName
$SignAssemblies = $false

if (!$CurrentVersion) {
    Push-Location -Path $Root

    $VersionString = git show -s --format=%ci
    $VersionDate = [DateTimeOffset]::Parse($VersionString)

    $CurrentVersion = $VersionDate.ToString("yyyy.MM.dd.HHmm")

    Pop-Location
}

if ($CertificatePath.Length -gt 0 -and 
    (Test-Path -Path $CertificatePath) -eq $true -and 
    $null -ne $CertificatePassword) {
    $SignAssemblies = $true
}



Set-Location -Path $Root

#region Functions

function Update-LineInFile($FilePath, $MatchPattern, $ReplaceLineWith, $MaxCount = -1) {
    [string[]]$Content = Get-Content -Path $FilePath
    $Count = 0
    for ($i = 0; $i -lt $Content.Length; $i++) {
        if ($null -ne $Content[$i] -and $Content[$i].Contains($MatchPattern)) {
            $Content[$i] = $ReplaceLineWith
            $Count++
        }
        if ($MaxCount -gt 0 -and $Count -ge $MaxCount) {
            break
        }
    }
    ($Content | Out-String).Trim() | Out-File -FilePath $FilePath -Force -Encoding utf8
}

function Wait-ForExists($FilePath) {
    while ((Test-Path -Path $FilePath) -eq $false) {
        Write-Host "Waiting for file: $FilePath"
        Start-Sleep -Seconds 3
    }
}
#endregion

if ([string]::IsNullOrWhiteSpace($MSBuildPath) -or !(Test-Path -Path $MSBuildPath)) {
    Write-Host
    Write-Host "ERROR: Unable to find the path to MSBuild.exe." -ForegroundColor Red
    Write-Host
    pause
    return
}

    
# Clear publish folders.
if ((Test-Path -Path "$Root\Agent\bin\publish\win-x64") -eq $true) {
    Get-ChildItem -Path "$Root\Agent\bin\publish\win-x64" | Remove-Item -Force -Recurse
}
if ((Test-Path -Path  "$Root\Agent\bin\publish\win-x86" ) -eq $true) {
    Get-ChildItem -Path  "$Root\Agent\bin\publish\win-x86" | Remove-Item -Force -Recurse
}
if ((Test-Path -Path "$Root\Agent\bin\publish\linux-x64") -eq $true) {
    Get-ChildItem -Path "$Root\Agent\bin\publish\linux-x64" | Remove-Item -Force -Recurse
}


# Publish agents.
dotnet publish /p:Version=$CurrentVersion /p:FileVersion=$CurrentVersion /p:PublishSingleFile=true --runtime win-x64 -f net10.0-windows --self-contained --configuration Release --output "$Root\Agent\bin\publish\win-x64" "$Root\Agent"
dotnet publish /p:Version=$CurrentVersion /p:FileVersion=$CurrentVersion /p:PublishSingleFile=true --runtime linux-x64 -f net10.0 --self-contained --configuration Release --output "$Root\Agent\bin\publish\linux-x64" "$Root\Agent"
dotnet publish /p:Version=$CurrentVersion /p:FileVersion=$CurrentVersion /p:PublishSingleFile=true --runtime win-x86 -f net10.0-windows --self-contained --configuration Release --output "$Root\Agent\bin\publish\win-x86" "$Root\Agent"
dotnet publish /p:Version=$CurrentVersion /p:FileVersion=$CurrentVersion /p:PublishSingleFile=true --runtime osx-x64 -f net10.0 --self-contained --configuration Release --output "$Root\Agent\bin\publish\osx-x64" "$Root\Agent"
dotnet publish /p:Version=$CurrentVersion /p:FileVersion=$CurrentVersion /p:PublishSingleFile=true --runtime osx-arm64 -f net10.0 --self-contained --configuration Release --output "$Root\Agent\bin\publish\osx-arm64" "$Root\Agent"

New-Item -Path "$Root\Agent\bin\publish\win-x64\Desktop\" -ItemType Directory -Force
New-Item -Path "$Root\Agent\bin\publish\win-x86\Desktop\" -ItemType Directory -Force
New-Item -Path "$Root\Agent\bin\publish\linux-x64\Desktop\" -ItemType Directory -Force


# Publish Linux ScreenCaster
dotnet publish /p:Version=$CurrentVersion /p:FileVersion=$CurrentVersion -p:PublishProfile=packaged-linux-x64 --configuration Release "$Root\Desktop.Linux\"

# Publish Linux GUI App
dotnet publish /p:Version=$CurrentVersion /p:FileVersion=$CurrentVersion -p:PublishProfile=desktop-linux-x64 --configuration Release "$Root\Desktop.Linux\"

# Publish Windows ScreenCaster (32-bit)
dotnet publish /p:Version=$CurrentVersion /p:FileVersion=$CurrentVersion -p:PublishProfile=packaged-win-x86 --configuration Release "$Root\Desktop.Win"

# Publish Windows ScreenCaster (64-bit)
dotnet publish /p:Version=$CurrentVersion /p:FileVersion=$CurrentVersion -p:PublishProfile=packaged-win-x64 --configuration Release "$Root\Desktop.Win"


$SignToolPath = (Get-ChildItem -Path "${env:ProgramFiles(x86)}\Windows Kits\10\bin" -Recurse -Filter "signtool.exe" -ErrorAction SilentlyContinue | Where-Object { $_.FullName -match "x64" } | Sort-Object FullName -Descending | Select-Object -First 1).FullName

function Invoke-CodeSign([string]$TargetBinary) {
    if (-not $SignAssemblies) { return }
    if ([string]::IsNullOrWhiteSpace($SignToolPath) -or -not (Test-Path $SignToolPath)) {
        throw "SignAssemblies was requested, but signtool.exe was not found in the Windows SDK."
    }
    $BSTR = [System.Runtime.InteropServices.Marshal]::SecureStringToBSTR($CertificatePassword)
    try {
        $env:ZEPWIRE_SIGN_PASS = [System.Runtime.InteropServices.Marshal]::PtrToStringBSTR($BSTR)
        &"$SignToolPath" sign /fd SHA256 /tr "https://timestamp.digicert.com" /td SHA256 /f "$CertificatePath" /p "$env:ZEPWIRE_SIGN_PASS" "$TargetBinary"
        if ($LASTEXITCODE -ne 0) { throw "Code signing failed for $TargetBinary" }
    }
    finally {
        Remove-Item Env:ZEPWIRE_SIGN_PASS -ErrorAction SilentlyContinue
        [System.Runtime.InteropServices.Marshal]::ZeroFreeBSTR($BSTR)
    }
}

function Write-Sha256Sidecar([string]$ArchivePath) {
    $hash = (Get-FileHash -Path $ArchivePath -Algorithm SHA256).Hash.ToLowerInvariant()
    Set-Content -Path "$ArchivePath.sha256" -Value $hash -NoNewline -Encoding ascii
}

# Publish Windows GUI App (64-bit)
dotnet publish /p:Version=$CurrentVersion /p:FileVersion=$CurrentVersion -p:PublishProfile=desktop-win-x64 --configuration Release "$Root\Desktop.Win"
Invoke-CodeSign "$Root\Server\wwwroot\Content\Win-x64\Zepwire_Desktop.exe"
Invoke-CodeSign "$Root\Agent\bin\publish\win-x64\Zepwire_Agent.exe"

# Publish Windows GUI App (32-bit)
dotnet publish /p:Version=$CurrentVersion /p:FileVersion=$CurrentVersion -p:PublishProfile=desktop-win-x86 --configuration Release "$Root\Desktop.Win"
Invoke-CodeSign "$Root\Server\wwwroot\Content\Win-x86\Zepwire_Desktop.exe"
Invoke-CodeSign "$Root\Agent\bin\publish\win-x86\Zepwire_Agent.exe"

# Compress Agents & emit SHA-256 sidecars.
$PublishDir = "$Root\Agent\bin\publish\win-x64"
Compress-Archive -Path "$PublishDir\*" -DestinationPath "$PublishDir\Zepwire-Win-x64.zip" -Force
Wait-ForExists -FilePath "$PublishDir\Zepwire-Win-x64.zip"
Move-Item -Path "$PublishDir\Zepwire-Win-x64.zip" -Destination "$Root\Server\wwwroot\Content\Zepwire-Win-x64.zip" -Force
Write-Sha256Sidecar "$Root\Server\wwwroot\Content\Zepwire-Win-x64.zip"

$PublishDir = "$Root\Agent\bin\publish\win-x86"
Compress-Archive -Path "$PublishDir\*" -DestinationPath "$PublishDir\Zepwire-Win-x86.zip" -Force
Wait-ForExists -FilePath "$PublishDir\Zepwire-Win-x86.zip"
Move-Item -Path "$PublishDir\Zepwire-Win-x86.zip" -Destination "$Root\Server\wwwroot\Content\Zepwire-Win-x86.zip" -Force
Write-Sha256Sidecar "$Root\Server\wwwroot\Content\Zepwire-Win-x86.zip"

$PublishDir = "$Root\Agent\bin\publish\linux-x64"
Compress-Archive -Path "$PublishDir\*" -DestinationPath "$PublishDir\Zepwire-Linux.zip" -Force
Wait-ForExists -FilePath "$PublishDir\Zepwire-Linux.zip"
Move-Item -Path "$PublishDir\Zepwire-Linux.zip" -Destination "$Root\Server\wwwroot\Content\Zepwire-Linux.zip" -Force
Write-Sha256Sidecar "$Root\Server\wwwroot\Content\Zepwire-Linux.zip"

$PublishDir = "$Root\Agent\bin\publish\osx-x64"
Compress-Archive -Path "$PublishDir\*" -DestinationPath "$PublishDir\Zepwire-MacOS-x64.zip" -Force
Wait-ForExists -FilePath "$PublishDir\Zepwire-MacOS-x64.zip"
Move-Item -Path "$PublishDir\Zepwire-MacOS-x64.zip" -Destination "$Root\Server\wwwroot\Content\Zepwire-MacOS-x64.zip" -Force
Write-Sha256Sidecar "$Root\Server\wwwroot\Content\Zepwire-MacOS-x64.zip"

$PublishDir = "$Root\Agent\bin\publish\osx-arm64"
Compress-Archive -Path "$PublishDir\*" -DestinationPath "$PublishDir\Zepwire-MacOS-arm64.zip" -Force
Wait-ForExists -FilePath "$PublishDir\Zepwire-MacOS-arm64.zip"
Move-Item -Path "$PublishDir\Zepwire-MacOS-arm64.zip" -Destination "$Root\Server\wwwroot\Content\Zepwire-MacOS-arm64.zip" -Force
Write-Sha256Sidecar "$Root\Server\wwwroot\Content\Zepwire-MacOS-arm64.zip"


if ($RID.Length -gt 0 -and $OutDir.Length -gt 0) {
    if ((Test-Path -Path $OutDir) -eq $false) {
        New-Item -Path $OutDir -ItemType Directory
    }

    dotnet publish /p:Version=$CurrentVersion /p:FileVersion=$CurrentVersion --runtime $RID --self-contained --configuration Release --output $OutDir "$Root\Server\"
}
else {
    Write-Host "`nSkipping server deployment.  Params -outdir and -rid not specified." -ForegroundColor DarkYellow
}
