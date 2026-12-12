param(
    [string]$OutputDirectory
)

$ErrorActionPreference = 'Stop'
$projectRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $projectRoot 'publish\deepseek-harness-gui'
}
$output = [IO.Path]::GetFullPath($OutputDirectory)

if (Test-Path $output) {
    throw "Output directory already exists: $output. Choose a new directory."
}
foreach ($manifest in @('package.json', 'package-lock.json')) {
    if (-not (Test-Path (Join-Path $projectRoot "runtime\$manifest"))) {
        throw "runtime\$manifest is missing."
    }
}

& dotnet publish (Join-Path $projectRoot 'deepseek-harness-gui.csproj') -c Release -r win-x64 --self-contained true -o $output
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed.' }
$files = @(Get-ChildItem -LiteralPath $output -Force)
if ($files.Count -ne 1 -or $files[0].Name -ne 'deepseek-harness-gui.exe' -or $files[0].PSIsContainer) {
    throw "Expected a single deepseek-harness-gui.exe in $output."
}
Write-Host "Portable application: $output"
