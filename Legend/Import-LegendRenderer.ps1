[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$ExecutablePath,
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'LegendRuntime.ps1')
$file = Get-Item -LiteralPath $ExecutablePath
if ($file.PSIsContainer -or $file.Name -ine 'victory.exe' -or $file.Length -lt 1024 -or $file.Length -gt 134217728) {
    throw 'Choose the 64-bit victory.exe from your installed compatible renderer.'
}
$folder = Join-Path (Resolve-Path -LiteralPath $Root).Path 'Runtimes\Installed'
[void][IO.Directory]::CreateDirectory($folder)
$temp = Join-Path $folder ([Guid]::NewGuid().ToString('N') + '.tmp')
$newReceipt = $temp + '.sha256'
try {
    [IO.File]::Copy($file.FullName, $temp)
    $bytes = [IO.File]::ReadAllBytes($temp)
    if ($bytes[0] -ne 77 -or $bytes[1] -ne 90) { throw 'This file is not a Windows application.' }
    $pe = [BitConverter]::ToInt32($bytes, 60)
    if ($pe -lt 64 -or $pe -gt $bytes.Length - 26 -or [BitConverter]::ToUInt32($bytes,$pe) -ne 17744 -or
        [BitConverter]::ToUInt16($bytes,$pe + 4) -ne 0x8664 -or [BitConverter]::ToUInt16($bytes,$pe + 24) -ne 0x20b) {
        throw 'Legend needs a Windows x64 renderer.'
    }
    # Read the option names without loading the selected executable.
    $text = [Text.Encoding]::ASCII.GetString($bytes)
    foreach ($marker in @('victory_gpu','VICTORY_DATA_DIR','VICTORY_CACHE_DIR','VICTORY_WINDOW_MODE','VICTORY_RESOLUTION',
                           'VICTORY_OUTPUT','VICTORY_PLAY_FPS','VICTORY_FRAME_GEN','VICTORY_UPSCALE','VICTORY_RAY_TRACING',
                           'VICTORY_ANISOTROPY_16X','VICTORY_BAKE_FRESH')) {
        if ($text.IndexOf($marker,[StringComparison]::Ordinal) -lt 0) {
            throw "This renderer lacks the required profile setting $marker."
        }
    }
    $digest = (Get-FileHash -LiteralPath $temp -Algorithm SHA256).Hash
    $build = 'Installed'
    foreach ($known in $script:LegendBuildHashes.Keys) {
        if ($script:LegendBuildHashes[$known] -eq $digest) { $build = $known; break }
    }
    # Keep the directory short on Windows PowerShell 5.1. Verification still uses all 256 bits.
    $version = if ($build -eq 'Installed') { Join-Path $folder $digest.Substring(0,16) } else { Join-Path $Root "Runtimes/$build" }
    [void][IO.Directory]::CreateDirectory($version)
    $binary = Join-Path $version 'victory.exe'
    try { [IO.File]::Move($temp,$binary) }
    catch [IO.IOException] {
        if (!(Test-Path -LiteralPath $binary -PathType Leaf)) { throw }
    }
    if ((Get-FileHash -LiteralPath $binary -Algorithm SHA256).Hash -cne $digest) { throw 'The imported binary changed on disk.' }
    if ($build -ne 'Installed') { return [pscustomobject]@{ Build=$build; SHA256=$digest; Path=$binary } }
    $checks = [ordered]@{
        DLSS=@('DLSS: feature made','VICTORY_DLSS_QUALITY','VICTORY_UPSCALER','VICTORY_FFX_SCALE','VICTORY_UPSCALE_QUALITY')
        DLSS2x=@('slDLSSGGetState','slDLSSGSetOptions','DLSS-G: Streamline proxy swap chain','VICTORY_DLSSG_FRAMES','VICTORY_STREAMLINE_DIR','VICTORY_DLSSG_EVERY_FRAME')
        NegotiatedMFG=@('slDLSSGGetState','slDLSSGSetOptions','maximum_generated_frames','additional frames; the adapter reports a maximum of','DLSS-G: mode change was refused')
        FSR2x=@('VICTORY_FSR_FG_DIR','amd_fidelityfx_framegeneration_dx12.dll','ffxCreateContext','frame generation: context made')
    }
    $features = [ordered]@{ SHA256=$digest }
    foreach ($key in $checks.Keys) {
        $features[$key] = $true
        foreach ($marker in $checks[$key]) {
            if ($text.IndexOf($marker,[StringComparison]::Ordinal) -lt 0) { $features[$key]=$false; break }
        }
    }
    $featureFile = Join-Path $version 'features.json'
    [IO.File]::WriteAllText($temp,($features | ConvertTo-Json -Compress),[Text.Encoding]::ASCII)
    if (![IO.File]::Exists($featureFile)) {
        try { [IO.File]::Move($temp,$featureFile) }
        catch [IO.IOException] { if (![IO.File]::Exists($featureFile)) { throw } }
    }
    if ([IO.File]::Exists($temp)) { [IO.File]::Replace($temp,$featureFile,[System.Management.Automation.Language.NullString]::Value) }
    $receipt = Join-Path $folder 'renderer.sha256'
    [IO.File]::WriteAllText($newReceipt,$digest,[Text.Encoding]::ASCII)
    if (![IO.File]::Exists($receipt)) {
        try { [IO.File]::Move($newReceipt,$receipt) }
        catch [IO.IOException] { if (![IO.File]::Exists($receipt)) { throw } }
    }
    if ([IO.File]::Exists($newReceipt)) {
        [IO.File]::Replace($newReceipt,$receipt,[System.Management.Automation.Language.NullString]::Value)
    }
    [pscustomobject]@{ Build='Installed'; SHA256=$digest; Path=$binary }
} finally {
    if ([IO.File]::Exists($temp)) { [IO.File]::Delete($temp) }
    if ([IO.File]::Exists($newReceipt)) { [IO.File]::Delete($newReceipt) }
}
