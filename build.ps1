param(
    [string]$Configuration = "Debug",
    [switch]$NoRun
)
$ErrorActionPreference = "Stop"
$root = $PSScriptRoot

Get-ChildItem -Path $root -Recurse -File | Where-Object {
    $_.FullName -notmatch '\\(\.git|bin|obj|\.vs)\\' -and $_.Extension -in @('.axaml', '.csproj', '.props', '.xml')
} | ForEach-Object { [void][xml](Get-Content $_.FullName -Raw -Encoding UTF8) }

& dotnet build (Join-Path $root "NeutrinoUI.Desktop\NeutrinoUI.Desktop.csproj") -c $Configuration
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

if (-not $NoRun) {
    $outDir = Join-Path $root "NeutrinoUI.Desktop\bin\$Configuration\net10.0"
    $exe = if ($IsLinux -or $IsMacOS) { Join-Path $outDir "NeutrinoUI" } else { Join-Path $outDir "NeutrinoUI.exe" }
    Start-Process -FilePath $exe -WorkingDirectory $outDir
}