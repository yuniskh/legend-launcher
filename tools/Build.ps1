#requires -Version 7.2
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$build = Join-Path $root '.build'
$sdk = Join-Path $build 'sdk'
$stage = Join-Path $build ('runs/' + [guid]::NewGuid().ToString('N'))
$dist = Join-Path $root 'dist'
[void][IO.Directory]::CreateDirectory((Join-Path $stage 'Legend'))
[void][IO.Directory]::CreateDirectory($dist)
$version = [IO.File]::ReadAllText((Join-Path $root 'Legend/VERSION')).Trim()
if ($version -cnotmatch '^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)$') { throw 'Invalid Legend version.' }

# Preserve the official include hierarchy. Verify cached and downloaded headers before compilation.
$dependencies = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'sdk-headers.json') -Raw | ConvertFrom-Json
foreach ($dependency in $dependencies) {
    foreach ($header in $dependency.headers.PSObject.Properties) {
        $path = Join-Path $sdk ($dependency.name + '/' + $header.Name)
        [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path))
        if (![IO.File]::Exists($path) -or (& git hash-object --no-filters -- $path) -cne $header.Value) {
            $uri = 'https://raw.githubusercontent.com/{0}/{1}/{2}' -f $dependency.repository,$dependency.revision,$header.Name
            Invoke-WebRequest -Uri $uri -OutFile $path -TimeoutSec 30 -MaximumRetryCount 2
        }
        if ((& git hash-object --no-filters -- $path) -cne $header.Value) { throw "SDK header failed verification: $($header.Name)" }
    }
}

$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/Installer/vswhere.exe'
$vsPath = & $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (!$vsPath) { throw 'Install the Visual Studio C++ x64 build tools and a Windows SDK.' }
Import-Module (Join-Path $vsPath 'Common7/Tools/Microsoft.VisualStudio.DevShell.dll')
Enter-VsDevShell -VsInstallPath $vsPath -SkipAutomaticLocation -DevCmdArguments '-arch=x64 -host_arch=x64' | Out-Null
$framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$metadata = Join-Path $stage 'VersionInfo.cs'
[IO.File]::WriteAllText($metadata, ('[assembly: System.Reflection.AssemblyVersion("{0}.0")]' -f $version))
& $framework /nologo /target:winexe /optimize+ /debug- /platform:x64 /reference:System.Windows.Forms.dll `
    "/win32icon:$root\Legend\Legend.ico" "/out:$stage\Legend.exe" "$root\Legend\LegendApp.cs" $metadata
if ($LASTEXITCODE) { throw 'The Legend application failed to compile.' }

$amd = Join-Path $sdk 'fidelityfx/Kits/FidelityFX'
& cl.exe /nologo /std:c++17 /EHsc /O2 /MT /DLEGEND_STREAMLINE /DLEGEND_FIDELITYFX `
    "/I$sdk\streamline\include" "/I$amd\api\include" "/I$amd\framegeneration\include" `
    "/Fo$stage\LegendGpu.obj" "/Fe$stage\Legend\LegendGpu.exe" "$root\Legend\LegendGpu.cpp" `
    d3d12.lib dxgi.lib user32.lib /link /INCREMENTAL:NO /Brepro
if ($LASTEXITCODE) { throw 'The graphics probe failed to compile.' }

$files = @(Get-Content -LiteralPath (Join-Path $PSScriptRoot 'package-files.txt'))
$zipName = 'Legend-Launcher-win-x64.zip'
$tempZip = Join-Path $stage $zipName
$zip = [IO.Compression.ZipFile]::Open($tempZip, [IO.Compression.ZipArchiveMode]::Create)
try {
    foreach ($relative in $files) {
        $source = if ($relative -in 'Legend.exe','Legend/LegendGpu.exe') { Join-Path $stage $relative } else { Join-Path $root $relative }
        $entry = $zip.CreateEntry($relative, [IO.Compression.CompressionLevel]::Optimal)
        $entry.LastWriteTime = [DateTimeOffset]::new(2000,1,1,0,0,0,[TimeSpan]::Zero)
        $inputFile = [IO.File]::OpenRead($source)
        try {
            $outputFile = $entry.Open()
            try { $inputFile.CopyTo($outputFile) } finally { $outputFile.Dispose() }
        } finally { $inputFile.Dispose() }
    }
} finally { $zip.Dispose() }
$archive = Join-Path $dist $zipName
[IO.File]::Copy($tempZip, $archive, $true)
$hash = (Get-FileHash -Algorithm SHA256 -LiteralPath $archive).Hash.ToLowerInvariant()
[IO.File]::WriteAllText((Join-Path $dist 'SHA256SUMS.txt'), "$hash  $zipName" + [char]10, [Text.Encoding]::ASCII)
Write-Output "Built Legend $version ($($files.Count) files). SHA-256 $hash"
