#requires -Version 7.2
[CmdletBinding()]
param([string]$Archive = (Join-Path (Split-Path -Parent $PSScriptRoot) 'dist/Legend-Launcher-win-x64.zip'))
$ErrorActionPreference = 'Stop'
$zipPath = (Resolve-Path -LiteralPath $Archive).Path
$checksumFile = Join-Path ([IO.Path]::GetDirectoryName($zipPath)) 'SHA256SUMS.txt'
$checksum = [IO.File]::ReadAllText($checksumFile).Trim()
$digest = (Get-FileHash -LiteralPath $zipPath -Algorithm SHA256).Hash.ToLowerInvariant()
if ($checksum -cne ($digest + '  ' + [IO.Path]::GetFileName($zipPath))) { throw 'Archive checksum mismatch.' }
$expected = @(Get-Content -LiteralPath (Join-Path $PSScriptRoot 'package-files.txt') | Sort-Object)
$zip = [IO.Compression.ZipFile]::OpenRead($zipPath)
try {
    $actual = @($zip.Entries.FullName | Sort-Object)
    if ($actual.Count -ne $expected.Count -or (Compare-Object $expected $actual -CaseSensitive)) { throw 'Archive contents differ from the release manifest.' }
    foreach ($entry in $zip.Entries) {
        if ($entry.Length -eq 0 -or $entry.FullName -notmatch '^[A-Za-z0-9_-]+(?:[./][A-Za-z0-9_-]+)*$') { throw "Invalid archive entry $($entry.FullName)" }
    }
} finally { $zip.Dispose() }

$testRoot = Join-Path ([IO.Path]::GetTempPath()) ('LegendPackage-' + [guid]::NewGuid().ToString('N'))
[IO.Compression.ZipFile]::ExtractToDirectory($zipPath, $testRoot)
try {
    foreach ($file in 'Legend.exe','Legend/LegendGpu.exe') {
        $stream = [IO.File]::OpenRead((Join-Path $testRoot $file))
        $pe = [IO.BinaryReader]::new($stream)
        try {
            if ($pe.ReadUInt16() -ne 0x5a4d) { throw "$file is missing its DOS header." }
            $stream.Position = 0x3c
            $stream.Position = $pe.ReadInt32()
            if ($pe.ReadUInt32() -ne 0x4550 -or $pe.ReadUInt16() -ne 0x8664) { throw "$file is not an x64 executable." }
        } finally { $pe.Dispose() }
    }
    $probe = Join-Path $testRoot 'Legend/LegendGpu.exe'
    $probeOutput = & $probe
    if ($LASTEXITCODE) { throw 'GPU probe failed to exit cleanly.' }
    $adapter = $probeOutput | ConvertFrom-Json
    if (!$adapter.Name -and !$adapter.Error) { throw 'GPU probe returned no adapter or diagnostic.' }

    . (Join-Path $testRoot 'Legend/LegendUpdates.ps1')
    $stable = @{tag_name='v1.10.0'; draft=$false; prerelease=$false}
    if ((Get-LegendReleaseVersion $stable) -le [version]'1.9.9') { throw 'Numeric release ordering failed.' }
    $current = [Version]([IO.File]::ReadAllText((Join-Path $testRoot 'Legend/VERSION')).Trim())
    $stable.tag_name = 'v' + $current.ToString()
    if ((Get-LegendReleaseVersion $stable) -ne $current) { throw 'Current release comparison failed.' }
    foreach ($invalid in @(
        @{tag_name='v2.0.0-rc1'; draft=$false; prerelease=$true},
        @{tag_name='v2.0.0'; draft=$true; prerelease=$false},
        @{tag_name='v2-url'; draft=$false; prerelease=$false},
        @{tag_name='v2.0.0'}
    )) {
        $accepted = $true
        try { $null = Get-LegendReleaseVersion $invalid } catch { $accepted = $false }
        if ($accepted) { throw 'Accepted an invalid release.' }
    }
    $client = New-LegendReleaseClient
    try { if ($client.Timeout.TotalSeconds -gt 10) { throw 'Unbounded update timeout.' } } finally { $client.Dispose() }

    $start = [Diagnostics.ProcessStartInfo]::new((Join-Path $testRoot 'Legend.exe'))
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.Arguments = '--smoke-test'
    $app = [Diagnostics.Process]::Start($start)
    try {
        if (!$app.WaitForExit(90000)) { $app.Kill($true); throw 'Launcher smoke test timed out.' }
        if ($app.ExitCode) { throw "The packaged launcher failed its WPF smoke test ($($app.ExitCode))." }
    } finally { $app.Dispose() }
    if (Test-Path -LiteralPath (Join-Path $testRoot 'Data')) { throw 'The smoke test wrote game data.' }
    Write-Output "Verified Legend $current, $($actual.Count) package entries, x64 executables, GPU response, update checks and a clean launcher startup."
} finally {
    $verified = [IO.Path]::GetFullPath($testRoot)
    $tempParent = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\','/')
    if ([IO.Path]::GetDirectoryName($verified) -eq $tempParent -and [IO.Path]::GetFileName($verified) -match '^LegendPackage-[a-f0-9]{32}$' -and
        !((Get-Item -LiteralPath $verified).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        Remove-Item -LiteralPath $verified -Recurse -Force
    }
}
