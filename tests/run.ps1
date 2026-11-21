param([string] $Sts2Path)

$ErrorActionPreference = 'Stop'

foreach ($name in @('Combat', 'Hits', 'Save', 'Seek', 'Room')) {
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
    & dotnet run --project $project --configuration Release "-p:Sts2Path=$Sts2Path" -p:NuGetAudit=false -p:DeployModOnBuild=false
    if ($LASTEXITCODE -ne 0) {
        exit $LASTEXITCODE
    }
}
