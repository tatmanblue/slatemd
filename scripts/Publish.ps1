[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string[]] $Runtime
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'src/SlateMD/SlateMD.csproj'

foreach ($target in $Runtime) {
    if ($target -notmatch '^[a-z0-9]+(-[a-z0-9]+)+$') {
        throw "Invalid .NET runtime identifier '$target'."
    }

    $output = Join-Path $root "artifacts/$target"
    dotnet publish $project --configuration Release --runtime $target --self-contained true --output $output
    if ($LASTEXITCODE -ne 0) {
        throw "Publishing failed for $target."
    }
}
