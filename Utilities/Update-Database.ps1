param(
    [string]$MigrationName
)

if (!$MigrationName) {
    exit 1
}

$ErrorActionPreference = "Stop"


function Update-LineInFile($FilePath, $MatchPattern, $ReplaceLineWith, $MaxCount = -1) {
    $FullPath = (Get-Item -Path $FilePath).FullName
    [string[]]$Content = Get-Content -Path $FullPath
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
    [System.IO.File]::WriteAllLines($FullPath, $Content)
}


if ($PSScriptRoot) {
    $Root = (Get-Item -Path $PSScriptRoot).Parent.FullName + "\Server"
}
else {
    $Root = (Get-Item -Path (Get-Location).Path).Parent.FullName + "\Server"
}

Push-Location "$Root"

Update-LineInFile -FilePath "$Root\appsettings.json" -MatchPattern '"DBProvider":' -ReplaceLineWith '    "DBProvider": "SQLite",' -MaxCount 1

dotnet ef database update $MigrationName --context "SqliteDbContext"

Update-LineInFile -FilePath "$Root\appsettings.json" -MatchPattern '"DBProvider":' -ReplaceLineWith '    "DBProvider": "SQLServer",' -MaxCount 1

dotnet ef database update $MigrationName --context "SqlServerDbContext"

Update-LineInFile -FilePath "$Root\appsettings.json" -MatchPattern '"DBProvider":' -ReplaceLineWith '    "DBProvider": "PostgreSQL",' -MaxCount 1

dotnet ef database update $MigrationName --context "PostgreSqlDbContext"

Update-LineInFile -FilePath "$Root\appsettings.json" -MatchPattern '"DBProvider":' -ReplaceLineWith '    "DBProvider": "SQLite",' -MaxCount 1

Pop-Location