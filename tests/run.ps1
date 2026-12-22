param([string] $Sts2Path, [string] $Sts2ExpectedVersion)

$ErrorActionPreference = 'Stop'

$repo = Split-Path -Parent $PSScriptRoot
$manifest = Get-Content -Raw -LiteralPath (Join-Path $repo 'mod_manifest.json') | ConvertFrom-Json
$projectXml = [xml](Get-Content -Raw -LiteralPath (Join-Path $repo 'BBT_STR.csproj'))
if (($manifest.dependencies | Where-Object { $_.id -eq 'STS2-RitsuLib' }) -or
    ($projectXml.SelectNodes('//PackageReference|//Reference') | Where-Object { $_.Include -match 'RitsuLib' })) {
    throw 'RitsuLib must not be required to build or run Slay the Rune.'
}
Write-Host 'PASS standalone project and manifest'

foreach ($name in @('Combat', 'Hits', 'Save', 'Seek', 'Room', 'Hunt', 'Kin', 'Prophecy')) {
    Write-Host "Running $name regression"
    $project = Join-Path $PSScriptRoot "$name/$name.csproj"
    & dotnet run --project $project --configuration Release -p:NuGetAudit=false
    if ($LASTEXITCODE -ne 0) {
        exit $LASTEXITCODE
    }
}

if ($Sts2Path) {
    Write-Host 'Running packet regression with the game serializer'
    $project = Join-Path $PSScriptRoot 'Packets/Packets.csproj'
    $properties = @("-p:Sts2Path=$Sts2Path", "-p:Sts2ExpectedVersion=$Sts2ExpectedVersion", '-p:NuGetAudit=false', '-p:DeployModOnBuild=false')
    & dotnet run --project $project --configuration Release @properties
    if ($LASTEXITCODE -ne 0) {
        exit $LASTEXITCODE
    }
}
