param([string] $Sts2Path, [string] $Sts2ExpectedVersion)

$ErrorActionPreference = 'Stop'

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
