param([Parameter(Mandatory=$true)][string]$GameDir, [switch]$LineShaft, [switch]$Transmission, [switch]$Factory, [switch]$Control, [switch]$Ponder, [switch]$Settings, [switch]$Motion, [switch]$Stills)
$ErrorActionPreference = 'Stop'
if (([int]$LineShaft.IsPresent + [int]$Transmission.IsPresent + [int]$Factory.IsPresent + [int]$Control.IsPresent + [int]$Ponder.IsPresent + [int]$Settings.IsPresent + [int]$Motion.IsPresent) -gt 1) { throw 'Choose one preview fixture.' }
$root = [IO.Path]::GetFullPath("$PSScriptRoot/../../../..")
$package = [IO.Path]::GetFullPath("$PSScriptRoot/../../bin/Debug/net10.0/OpenWorkshop.scmod")
if (!(Test-Path -LiteralPath $package)) { throw 'Build OpenWorkshop in Debug first.' }
dotnet build "$PSScriptRoot/WorkshopPreview.csproj" -c Test --nologo -v:q "-p:WorkshopPonder=$($Ponder.IsPresent)"
if ($LASTEXITCODE) { throw 'Preview build failed.' }
$bin = Join-Path $PSScriptRoot 'bin/Test/net10.0'
foreach ($file in 'Content.zip','glfw3.dll','openal32.dll','wrap_oal.dll','openxr_loader.dll') {
    $source = Join-Path $GameDir "bin/Debug/$file"
    if (Test-Path -LiteralPath $source) { Copy-Item -LiteralPath $source -Destination (Join-Path $bin $file) }
}
$out = [IO.Path]::GetFullPath("$PSScriptRoot/../../bin/Preview")
if ($LineShaft) { $out = Join-Path $out 'Linkage' }
if ($Transmission) { $out = Join-Path $out 'Transmission' }
if ($Factory) { $out = Join-Path $out 'Factory' }
if ($Ponder) { $out = Join-Path $out 'Ponder' }
if ($Motion) { $out = Join-Path $out 'Motion' }
if ($Settings) { $out = Join-Path $out 'Settings' }
if ($Control) { $out = Join-Path $out 'Control' }
New-Item -ItemType Directory -Force -Path $out | Out-Null
$arguments = '"{0}" "{1}" "{2}"' -f $root,$package,$out
if ($LineShaft) { $arguments += ' shaft' }
if ($Transmission) { $arguments += ' transmission' }
if ($Factory) { $arguments += ' factory' }
if ($Ponder) { $arguments += ' ponder' }
if ($Motion) { $arguments += ' motion' }
if ($Settings) { $arguments += ' settings' }
if ($Control) { $arguments += ' control' }
if ($Stills -and ($Factory -or $Control)) { $arguments += ' stills' }
$process = Start-Process -FilePath (Join-Path $bin 'WorkshopPreview.exe') -ArgumentList $arguments -WorkingDirectory $bin -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $out 'preview.log') -RedirectStandardError (Join-Path $out 'errors.log')
$handle = $process.Handle
if (!$process.WaitForExit(300000)) { throw "Preview is still running with PID $($process.Id)" }
$process.Refresh()
Get-Content -Encoding UTF8 (Join-Path $out 'preview.log')
Get-Content -Encoding UTF8 (Join-Path $out 'errors.log')
if ($process.ExitCode -ne 0) { throw "Preview failed with code $($process.ExitCode)" }
