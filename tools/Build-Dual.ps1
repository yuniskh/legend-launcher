#requires -Version 7.2
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$dist = Join-Path $root 'dist'
$archive = Join-Path $dist 'Legend-Launcher-win-x64.zip'
$files = [ordered]@{
    'Legends Launcher.exe' = Join-Path $root 'Launcher/Share/Legends Launcher.exe'
    'LICENSE'              = Join-Path $root 'LICENSE'
    'QUICKSTART.txt'       = Join-Path $root 'QUICKSTART.txt'
}

Push-Location -LiteralPath $root
try {
    & (Join-Path $root 'Launcher/build.ps1') | Out-Host
    if ($LASTEXITCODE) { throw 'Launcher build failed.' }
} finally { Pop-Location }

# An explicit file list excludes user profiles, logs and staged runtime packages.
$buffer = [IO.MemoryStream]::new()
try {
    $zip = [IO.Compression.ZipArchive]::new($buffer, [IO.Compression.ZipArchiveMode]::Create, $true)
    try {
        foreach ($item in $files.GetEnumerator()) {
            $entry = $zip.CreateEntry($item.Key, [IO.Compression.CompressionLevel]::Optimal)
            $entry.LastWriteTime = [DateTimeOffset]::new(2000,1,1,0,0,0,[TimeSpan]::Zero)
            $source = [IO.File]::OpenRead($item.Value)
            try {
                if (!$source.Length) { throw "Empty package input $($item.Key)" }
                $output = $entry.Open()
                try { $source.CopyTo($output) } finally { $output.Dispose() }
            } finally { $source.Dispose() }
        }
    } finally { $zip.Dispose() }
    [void][IO.Directory]::CreateDirectory($dist)
    [IO.File]::WriteAllBytes($archive,$buffer.ToArray())
} finally { $buffer.Dispose() }

$sha = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant()
$line = $sha + '  ' + [IO.Path]::GetFileName($archive) + [char]10
[IO.File]::WriteAllText((Join-Path $dist 'SHA256SUMS.txt'),$line,[Text.UTF8Encoding]::new($false))
Write-Output "Packaged $($files.Count) files, SHA-256 $sha"
