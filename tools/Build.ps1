#requires -Version 7.2
$ErrorActionPreference='Stop'
$project = Split-Path -Parent $PSScriptRoot
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$build = Join-Path $project '.build'
$output = Join-Path $project 'dist'
foreach ($folder in $build,$output) {
    [void][IO.Directory]::CreateDirectory($folder)
    if((Get-Item -LiteralPath $folder -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Unexpected build path.'}
}
$app = Join-Path $build 'Legends Launcher.exe'
$references = 'PresentationFramework','PresentationCore','WindowsBase' | ForEach-Object { "/reference:$framework\WPF\$_.dll" }
Push-Location $project
try {
    & "$framework\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /debug- /codepage:65001 /warnaserror+ "/out:$app" $references /reference:System.Xaml.dll /reference:System.Web.Extensions.dll /win32icon:App\Mark.ico /win32manifest:App\app.manifest /resource:App\Window.xaml,Window.xaml /resource:App\Vista.xaml,Vista.xaml App\Library.cs App\Legend.cs
    if ($LASTEXITCODE -or !(Test-Path -LiteralPath $app)) { throw 'Build failed.' }
    $version = (Get-Content -LiteralPath Legend\VERSION -Raw).Trim()
    if ([Reflection.AssemblyName]::GetAssemblyName($app).Version.ToString(3) -cne $version) {throw 'Version mismatch.'}
    $package = 'Legend-Launcher-win-x64.zip'
    $archive = Join-Path $output $package
    $stream = [IO.File]::Open($archive,'Create','Write','None')
    try {
        $zip = [IO.Compression.ZipArchive]::new($stream,'Create')
        try {
            foreach ($path in $app,"$project\LICENSE","$project\QUICKSTART.txt") {
                [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,$path,[IO.Path]::GetFileName($path))
            }
        } finally { $zip.Dispose() }
    } finally { $stream.Dispose() }
    $sha = (Get-FileHash -Algorithm SHA256 -LiteralPath $archive).Hash.ToLowerInvariant()
    Set-Content -LiteralPath "$output\SHA256SUMS.txt" -Value "$sha  $package" -Encoding ascii
    "Built Legend $version for Windows x64. SHA-256 $sha"
} finally { Pop-Location }
