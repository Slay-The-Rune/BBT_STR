$ErrorActionPreference = 'Stop'

foreach ($name in @('Combat', 'Hits', 'Save', 'Seek', 'Room')) {
    Write-Host "Running $name regression"
    $project = Join-Path $PSScriptRoot "$name/$name.csproj"
    & dotnet run --project $project --configuration Release -p:NuGetAudit=false
    if ($LASTEXITCODE -ne 0) {
        exit $LASTEXITCODE
    }
}
