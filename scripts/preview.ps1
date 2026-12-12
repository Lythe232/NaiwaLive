param([string]$OutputPath, [switch]$Outfits)
$ErrorActionPreference = 'Stop'
$project = Split-Path $PSScriptRoot -Parent
$app = Join-Path $project 'dist\NaiwaPet.exe'
if (-not $OutputPath) { $OutputPath = Join-Path $project 'preview' }
if (-not (Test-Path -LiteralPath $app)) { & (Join-Path $project 'build.ps1') }
$argument = '--self-check "' + [IO.Path]::GetFullPath($OutputPath) + '"'
if ($Outfits) { $argument += ' --outfits' }
$render = Start-Process -FilePath $app -ArgumentList $argument -WindowStyle Hidden -PassThru -Wait
if ($render.ExitCode -ne 0) { throw "Preview failed: $($render.ExitCode)" }
Get-ChildItem -LiteralPath $OutputPath -Filter '*.png' | Select-Object Name,Length
