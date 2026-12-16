# Deploy the archive produced by PackWorkshop, without re-zipping bin or its dependencies.
param(
    [Parameter(Mandatory)][string]$BuildOutputDir,
    [string]$Configuration = 'Release',
    [string]$ModFileName = 'OpenWorkshop',
    [string]$ArtifactDir
)
$ErrorActionPreference = 'Stop'
if ($Configuration -eq 'Test') { return }

$destination = $ArtifactDir
if ([string]::IsNullOrWhiteSpace($destination)) {
    $configPath = Join-Path $PSScriptRoot 'pack.config.json'
    if (!(Test-Path -LiteralPath $configPath -PathType Leaf)) {
        Write-Host '[OpenWorkshop] No local pack.config.json. Skipping deployment.'
        return
    }
    $config = Get-Content -LiteralPath $configPath -Raw -Encoding UTF8 | ConvertFrom-Json
    $destination = $config.ModsFolder
    if ($config.ModFileName) { $ModFileName = $config.ModFileName }
}
if ([string]::IsNullOrWhiteSpace($destination)) { throw '[OpenWorkshop] Missing ModsFolder.' }
if ([string]::IsNullOrWhiteSpace($ModFileName) -or
    $ModFileName.IndexOfAny([IO.Path]::GetInvalidFileNameChars()) -ge 0 -or
    $ModFileName -match '[/\\]|\.scmod$') {
    throw '[OpenWorkshop] Use a file name without a directory or .scmod extension.'
}

$source = (Get-Item -LiteralPath (Join-Path $BuildOutputDir 'OpenWorkshop.scmod')).FullName
$folder = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($destination)
$target = Join-Path $folder "$ModFileName.scmod"
if ($source -eq $target) { return }
[IO.Directory]::CreateDirectory($folder) | Out-Null

# Stage on the destination volume so a failed copy or locked target keeps the previous mod.
$pending = Join-Path $folder ("OpenWorkshop-{0}.tmp" -f [Guid]::NewGuid())
try {
    [IO.File]::Copy($source, $pending)
    if ([IO.File]::Exists($target)) {
        [IO.File]::Replace($pending, $target, [System.Management.Automation.Language.NullString]::Value)
    } else {
        [IO.File]::Move($pending, $target)
    }
} finally {
    if ([IO.File]::Exists($pending)) { Remove-Item -LiteralPath $pending -Force }
}
Write-Host "[OpenWorkshop] $Configuration deployed to $target"
