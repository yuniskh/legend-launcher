#requires -Version 7.2
[CmdletBinding()]
param([string]$Archive)
$ErrorActionPreference = 'Stop'
$project=Split-Path -Parent $PSScriptRoot
if(!$Archive){$Archive=Join-Path $project 'dist\Legend-Launcher-win-x64.zip'}
$archivePath=(Resolve-Path -LiteralPath $Archive).ProviderPath
$checksum=[IO.File]::ReadAllText((Join-Path (Split-Path $archivePath -Parent) 'SHA256SUMS.txt')).Trim()
$actual=(Get-FileHash -LiteralPath $archivePath -Algorithm SHA256).Hash.ToLowerInvariant()
if($checksum -cne "$actual  Legend-Launcher-win-x64.zip"){throw 'Checksum mismatch.'}
$build=Join-Path $project '.build'
$work=Join-Path $build ('test-'+[guid]::NewGuid().ToString('N'))
if(Test-Path -LiteralPath $work){throw 'Test destination exists.'}
[void][IO.Directory]::CreateDirectory($work)
try {
    $zip=[IO.Compression.ZipFile]::OpenRead($archivePath)
    try {
        if ($zip.Entries.Count -ne 3 -or (Compare-Object @('Legends Launcher.exe','LICENSE','QUICKSTART.txt') @($zip.Entries.FullName) -CaseSensitive)){throw 'Unexpected package contents.'}
        foreach($item in $zip.Entries){
            if($item.Length -gt 5MB){throw 'Unexpected file size.'}
            [IO.Compression.ZipFileExtensions]::ExtractToFile($item,(Join-Path $work $item.Name))
        }
    } finally {$zip.Dispose()}
    $exe=Join-Path $work 'Legends Launcher.exe'
    $version=[IO.File]::ReadAllText("$project\Legend\VERSION").Trim()
    if([Reflection.AssemblyName]::GetAssemblyName($exe).Version.ToString(3) -cne $version){throw 'Version mismatch.'}
    foreach($file in 'LICENSE','QUICKSTART.txt'){
        if((Get-FileHash -LiteralPath "$project\$file").Hash -ne (Get-FileHash -LiteralPath "$work\$file").Hash){throw "Invalid $file"}
    }
    $compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    & $compiler /nologo /platform:x64 /codepage:65001 "/out:$work\CoreTests.exe" /r:System.Web.Extensions.dll "/r:$exe" "$project\Tests\CoreTests.cs"
    if($LASTEXITCODE){throw 'Could not compile tests.'}
    & "$work\CoreTests.exe" $work
    if($LASTEXITCODE){throw 'Profile tests failed.'}
    $hostExe=Join-Path $env:WINDIR 'System32\WindowsPowerShell\v1.0\powershell.exe'
    & $hostExe -NoLogo -NonInteractive -NoProfile -STA -File "$project\Tests\Window.ps1" -Folder $work
    if($LASTEXITCODE){throw 'Interface tests failed.'}
    "Legend $version package verified offline."
} finally {
    if((Resolve-Path -LiteralPath $work).ProviderPath -ceq $work -and
       [IO.Path]::GetDirectoryName($work) -ceq $build -and
       [IO.Path]::GetFileName($work) -cmatch '^test-[0-9a-f]{32}$' -and
       !((Get-Item -LiteralPath $build -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) -and
       !((Get-Item -LiteralPath $work -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) -and
       !(Get-ChildItem -LiteralPath $work -Force -Recurse -Attributes ReparsePoint)) {
        Remove-Item -LiteralPath $work -Recurse -Force
    }
}
