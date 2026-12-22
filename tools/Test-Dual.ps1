#requires -Version 5.1
[CmdletBinding()]
param([string]$Archive,
      [Parameter(DontShow)][string]$StageName)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (!$Archive) { $Archive = Join-Path $root 'dist/Legend-Launcher-win-x64.zip' }
$archivePath = (Resolve-Path -LiteralPath $Archive).ProviderPath
$stageParent = [IO.Path]::GetFullPath((Join-Path $root '.build'))

# Test the packaged WPF code on its target framework, even when CI invokes pwsh.
if (!$StageName) {
    $winPS = Join-Path $env:WINDIR 'System32\WindowsPowerShell\v1.0\powershell.exe'
    $StageName = 'offline-' + [guid]::NewGuid().ToString('N')
    $stage = Join-Path $stageParent $StageName
    if (Test-Path -LiteralPath $stage) { throw 'Test folder already exists.' }
    [void][IO.Directory]::CreateDirectory($stage)
    try {
        & $winPS -NoProfile -NonInteractive -STA -File $PSCommandPath -Archive $archivePath -StageName $StageName
        if ($LASTEXITCODE) { throw "Offline checks failed with exit code $LASTEXITCODE." }
    } finally {
        $verified = [IO.Path]::GetFullPath($stage)
        if ([IO.Path]::GetDirectoryName($verified) -eq $stageParent -and [IO.Path]::GetFileName($verified) -match '^offline-[a-f0-9]{32}$' -and
            !((Get-Item -LiteralPath $verified).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            Remove-Item -LiteralPath $verified -Recurse -Force
        }
    }
    return
}
if ($StageName -cnotmatch '^offline-[a-f0-9]{32}$') { throw 'Unexpected test folder.' }
$stage = Join-Path $stageParent $StageName
if (![Environment]::Is64BitProcess -or [Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') {
    throw 'Run this test with 64-bit pwsh or Windows PowerShell 5.1 -STA.'
}
Add-Type -AssemblyName System.IO.Compression.FileSystem,PresentationFramework,PresentationCore,WindowsBase
function Get-LegendDigest([IO.Stream]$Source) {
    $hash = [Security.Cryptography.SHA256]::Create()
    try { return [BitConverter]::ToString($hash.ComputeHash($Source)).Replace('-','').ToLowerInvariant() }
    finally { $hash.Dispose(); $Source.Dispose() }
}
function Confirm-Legend([bool]$Condition, [string]$Description) {
    if (!$Condition) { throw "Failed check - $Description" }
    Write-Output "PASS $Description"
}
function Test-PrivateContent([byte[]]$Bytes) {
    # Scan printable UTF-8 and both possible UTF-16LE alignments of .NET strings.
    $bad = '(?i)([a-z]:[\\/]Users[\\/]|[a-z]:[\\/].{0,100}\.pdb\b|-----BEGIN [A-Z ]*PRIVATE KEY-----|github_pat_[a-z0-9_]{30,}|gh[pousr]_[a-z0-9]{30,}|[a-z0-9.+_-]{2,64}@[a-z0-9.-]{3,253}\.[a-z]{2,24}|SARC[0-9]{4}~|original-save-hashes\.json|LegendsSessionWatch\.exe|PresentMon\.exe|LegendsShaderSetup\.exe)'
    if ([Text.Encoding]::UTF8.GetString($Bytes) -match $bad) { return $true }
    foreach ($offset in 0,1) {
        if ([Text.Encoding]::Unicode.GetString($Bytes,$offset,$Bytes.Length-$offset) -match $bad) { return $true }
    }
    return $false
}
$checksumPath = Join-Path (Split-Path -Parent $archivePath) 'SHA256SUMS.txt'
$sum = Get-LegendDigest ([IO.File]::OpenRead($archivePath))
$expectedLine = $sum + '  ' + [IO.Path]::GetFileName($archivePath) + [char]10
$actualLine = [Text.UTF8Encoding]::new($false,$true).GetString([IO.File]::ReadAllBytes($checksumPath))
Confirm-Legend ([string]::Equals($actualLine, $expectedLine, [StringComparison]::Ordinal)) 'one UTF-8 checksum line matching the release ZIP'

function Test-LegendArchive {
    $zip = [IO.Compression.ZipFile]::OpenRead($archivePath)
    try {
        $names = @('Legends Launcher.exe','LICENSE','QUICKSTART.txt')
        Confirm-Legend ($zip.Entries.Count -eq 3 -and !(Compare-Object $names @($zip.Entries.FullName) -CaseSensitive)) 'exact package allowlist'
        foreach ($entry in $zip.Entries) {
            if ($entry.Length -lt 1 -or $entry.Length -gt 16MB) { throw 'Unexpected package member size.' }
            $path = Join-Path $stage $entry.FullName
            [IO.Compression.ZipFileExtensions]::ExtractToFile($entry,$path)
            if (Test-PrivateContent ([IO.File]::ReadAllBytes($path))) { throw "Private data marker in $($entry.FullName)." }
            if ($entry.Name -ne 'Legends Launcher.exe') {
                $original = Join-Path $root $entry.Name
                if ((Get-LegendDigest ([IO.File]::OpenRead($original))) -cne (Get-LegendDigest ([IO.File]::OpenRead($path)))) { throw "$($entry.Name) differs from source." }
            }
        }
    } finally { $zip.Dispose() }
    $exe = Join-Path $stage 'Legends Launcher.exe'
    $pe = [IO.BinaryReader]::new([IO.File]::OpenRead($exe))
    try {
        if ($pe.ReadUInt16() -ne 0x5a4d) { throw 'Invalid DOS header.' }
        $pe.BaseStream.Position = 0x3c
        $pe.BaseStream.Position = $pe.ReadInt32()
        Confirm-Legend ($pe.ReadUInt32() -eq 0x4550 -and $pe.ReadUInt16() -eq 0x8664) 'x64 launcher and privacy scan'
    } finally { $pe.Dispose() }
    $asm = [Reflection.Assembly]::LoadFile($exe)
    $version = (Get-Content -LiteralPath (Join-Path $root 'Legend/VERSION') -Raw).Trim()
    Confirm-Legend ($asm.GetName().Version.ToString() -ceq ($version + '.0')) "packaged launcher matches release $version"
    & (Join-Path $root 'tools/Test-Prerequisites.ps1') -Assembly $asm -TestRoot $stage
    $resources = @{
        'choices.tsv'='choices.tsv'; 'larp-choices.tsv'='larp-choices.tsv'
        'launcher.xaml'='Launcher.xaml'; 'cover.png'='harbor.png'; 'packages.tsv'='packages.tsv'; 'faster.tsv'='faster.tsv'
    }
    Confirm-Legend (!(Compare-Object @($resources.Keys) $asm.GetManifestResourceNames() -CaseSensitive)) 'only six intended embedded resources'
    foreach ($key in $resources.Keys) {
        $source = Join-Path $root ('Launcher/' + $resources[$key])
        if ((Get-LegendDigest $asm.GetManifestResourceStream($key)) -cne (Get-LegendDigest ([IO.File]::OpenRead($source)))) { throw "Unexpected resource content for $key." }
    }
    $runtimes = @()
    $larpUrl = 'https://git.larpcity.xyz/larpcity/larp/releases/download/v1.4-rc.2/larp-v1.4-rc.2-windows-FULL.zip'
    $larpHash = 'B266771FCB105B33CB9BA7991FE73557FB79D28E9D4CE97E528FDFF8C3800E37'
    $allow = $asm.GetType('RuntimeSetup').GetMethod('TrustedDownload',[Reflection.BindingFlags]'Static,NonPublic')
    Confirm-Legend ($allow.Invoke($null,@($larpUrl,[uri]$larpUrl,$false))) 'allow the exact pinned RC2 LARP City URL'
    Confirm-Legend (!$allow.Invoke($null,@($larpUrl,[uri]$larpUrl,$true))) 'separate prerequisite downloads'
    $archiveUrl = 'https://lucia.st/releases/git.larpcity.xyz--larpcity--larp/v1.4-rc.2/larp-v1.4-rc.2-windows-FULL.zip'
    Confirm-Legend ($allow.Invoke($null,@($archiveUrl,[uri]$archiveUrl,$false))) 'exact opt-in archive URL'
    Confirm-Legend (!$allow.Invoke($null,@($larpUrl,[uri]$archiveUrl,$false))) 'never redirect to a third party'
    Confirm-Legend (!$allow.Invoke($null,@($archiveUrl,[uri]($archiveUrl+'?other=1'),$false))) 'reject modified archive location'
    $githubUrl = 'https://github.com/skuza-oss/vodka/releases'
    Confirm-Legend ($allow.Invoke($null,@($githubUrl,[uri]'https://release-assets.githubusercontent.com/test',$false))) 'retain GitHub release redirects'
    Confirm-Legend (!$allow.Invoke($null,@($githubUrl,[uri]$larpUrl,$false))) 'reject cross-package redirects'
    Confirm-Legend (!$allow.Invoke($null,@($larpUrl,[uri]$githubUrl,$false))) 'reject LARP City redirects to other hosts'
    foreach ($badUrl in $larpUrl.Replace('https:','http:'),$larpUrl.Replace('.xyz/','.xyz.example/'),
            $larpUrl.Replace('.xyz/','.xyz:1234/'),$larpUrl.Replace('1.4-rc.2','1.3.1'),
            $larpUrl.Replace('FULL','UPDATE'),($larpUrl+'?other=1'),$larpUrl.Replace('://','://user@')) {
        if ($allow.Invoke($null,@($badUrl,[uri]$badUrl,$false))) { throw 'Unexpected LARP City location accepted.' }
    }
    Confirm-Legend $true 'reject altered URLs and other builds'

    foreach ($line in [IO.File]::ReadAllLines((Join-Path $root 'Launcher/packages.tsv'))) {
        if (!$line) { continue }
        $parts = $line.Split([char]9)
        if ($parts[3] -cnotmatch '^[A-F0-9]{64}$') { throw 'Invalid package SHA-256.' }
        if ($parts[0] -eq 'runtime') { $runtimes += $parts[1] }
        if ($parts[0] -ceq 'runtime' -and $parts[1] -ceq 'LARP') {
            Confirm-Legend ($parts[2] -ceq $larpUrl -and $parts[3] -ceq $larpHash) 'pinned RC2 LARP City archive and SHA-256'
            continue
        }
        if ($parts[0] -ne 'member' -and $parts[2] -cnotmatch '^https://(github\.com|raw\.githubusercontent\.com|api\.nuget\.org)/') { throw 'Unexpected package URL.' }
    }
    Confirm-Legend (!(Compare-Object @('LARP','VODKA') $runtimes -CaseSensitive)) 'both pinned runtime manifests'

    # Use only an isolated profile, synthetic marker files, and unshown WPF controls.
    $fi = [Reflection.BindingFlags]'Public,NonPublic,Instance'
    $configType = $asm.GetType('LauncherConfig',$true)
    $profile = Join-Path $stage 'Profile'
    [void][IO.Directory]::CreateDirectory($profile)
    $config = $configType.GetConstructors($fi)[0].Invoke([object[]]@([string]$profile,$null,$true))
    $schema = $configType.GetField('ByKey',$fi).GetValue($config)
    $newControls = [ordered]@{
        frame_pacing = @('default','off','on')
        texture_sharpness = @('default','sharp','soft','off')
        anisotropic_filtering = @('default','off','on')
        full_reflections = @('default','off','on')
    }
    foreach ($key in $newControls.Keys) {
        $values = $schema[$key].GetType().GetField('Choices',$fi).GetValue($schema[$key])
        Confirm-Legend (!(Compare-Object $newControls[$key] @($values) -CaseSensitive)) "VODKA 0.9.0 choices for $key"
    }
    $rates = $schema['frame_rate'].GetType().GetField('Choices',$fi).GetValue($schema['frame_rate'])
    Confirm-Legend ($rates -contains '120' -and $rates -contains 'default' -and $rates -contains '60') 'optional VODKA 120 FPS cap with previous choices intact'
    $app = New-Object Windows.Application
    $screenType = $asm.GetType('LauncherScreen',$true)
    $screen = $screenType.GetConstructors($fi)[0].Invoke([object[]]@($config.PSObject.BaseObject))
    $window = $screenType.GetField('Window',$fi).GetValue($screen)
    Confirm-Legend ($window.FindName('PlayLabel').Text -ceq 'Choose VODKA folder') 'VODKA is the local-only default'
    # A null home also guarantees that a regression cannot reach the filesystem or network.
    $install = $asm.GetType('RuntimeSetup').GetMethod('Install',[Reflection.BindingFlags]'Static,NonPublic')
    $blocked = $false
    try { $null = $install.Invoke($null,[object[]]@($null,$true,$null,[Threading.CancellationToken]::None,$null,$null)) }
    catch { $blocked = $_.Exception.GetBaseException().Message.Contains('existing VODKA 0.9.0 folder') }
    Confirm-Legend $blocked 'VODKA network install disabled before setup'
    Confirm-Legend (!$asm.GetType('LegendsLauncher').GetProperty('CanLaunch',[Reflection.BindingFlags]'Static,NonPublic').GetValue($null,$null)) 'no launches in the test harness'
    foreach ($button in 'MultiButton','HostButton') {
        $item = $window.FindName($button)
        Confirm-Legend ($item.Visibility -eq 'Visible' -and !$item.IsEnabled -and $item.ToolTip -match 'unavailable') "explain missing local package for $button"
    }
    $pins = [IO.File]::ReadAllLines((Join-Path $root 'Launcher/faster.tsv'))
    Confirm-Legend ($pins.Count -eq 86 -and !($pins -cnotmatch '^(client|host)	[^:\\	]+	[A-F0-9]{64}$')) 'pinned FasterMP file list'
    foreach ($item in 'VODKA','LARP City','VODKA') {
        $name = if ($item -eq 'VODKA') { 'VodkaButton' } else { 'LarpButton' }
        $label = if ($item -eq 'VODKA') { 'Choose VODKA folder' } else { 'Install LARP City' }
        if ($window.FindName('PlayLabel').Text -cne $label) {
            $button = $window.FindName($name)
            $button.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent,$button))
        }
        $zipVisibility = if ($item -eq 'LARP City') { 'Visible' } else { 'Collapsed' }
        Confirm-Legend ($window.FindName('LarpZipButton').Visibility -eq $zipVisibility) "offline ZIP availability for $item"
        $expected = if ($item -eq 'VODKA') { 'Visible' } else { 'Collapsed' }
        Confirm-Legend ($window.FindName('MultiButton').Visibility -eq $expected -and $window.FindName('HostButton').Visibility -eq $expected) "multiplayer controls scoped to VODKA for $item"
        Confirm-Legend (!$window.IsVisible -and $window.FindName('PlayLabel').Text -ceq $label -and $window.FindName('InstallButton').Visibility -eq $zipVisibility -and $window.FindName('RuntimeButton').IsEnabled) "clean setup selector for $item"
    }
    foreach ($vodka in $true,$false) {
        $bad = Join-Path $stage ("Invalid-" + $vodka)
        $leaf = if ($vodka) { 'vodka.exe' } else { 'bin\larp.exe' }
        $marker = Join-Path $bad $leaf
        [void][IO.Directory]::CreateDirectory((Split-Path -Parent $marker))
        [IO.File]::WriteAllText($marker,'Invalid test marker')
        $candidate = $configType.GetConstructors($fi)[0].Invoke([object[]]@([string]$profile,[string]$bad,$vodka))
        $rejected = $false
        try { $null = $configType.GetMethod('RememberRuntime',$fi).Invoke($candidate,@()) }
        catch { $rejected = $_.Exception.GetBaseException().Message.Contains('SHA-256') }
        Confirm-Legend ($rejected -and !(Test-Path -LiteralPath (Join-Path $bad 'data'))) "reject wrong executable hash before setup for $leaf"
    }
    $old = Join-Path $profile 'VODKA-0.7.0'
    $oldData = Join-Path $old 'data\7952987A'
    [void][IO.Directory]::CreateDirectory($oldData)
    [IO.File]::WriteAllText((Join-Path $old 'vodka.exe'),'Invalid prior executable')
    [IO.File]::WriteAllText((Join-Path $profile 'runtime.txt'),$old)
    $previous = $configType.GetMethod('PreviousVodka',[Reflection.BindingFlags]'Static,NonPublic')
    Confirm-Legend ($previous.Invoke($null,@([string]$profile)) -eq $old) 'discover legacy 0.7.0 install'
    $recent = Join-Path $profile 'VODKA-0.7.1'
    [void][IO.Directory]::CreateDirectory((Join-Path $recent 'data\7952987A'))
    [IO.File]::WriteAllText((Join-Path $recent 'vodka.exe'),'Invalid prior executable')
    Confirm-Legend ($previous.Invoke($null,@([string]$profile)) -eq $recent) 'prefer 0.7.1 over 0.7.0'
    [IO.File]::WriteAllText((Join-Path $profile 'runtime-0.7.1.txt'),$recent)
    $latestPrior = Join-Path $profile 'VODKA-0.7.3'
    [void][IO.Directory]::CreateDirectory((Join-Path $latestPrior 'data\7952987A'))
    [IO.File]::WriteAllText((Join-Path $latestPrior 'vodka.exe'),'Invalid prior executable')
    Confirm-Legend ($previous.Invoke($null,@([string]$profile)) -eq $latestPrior) 'prefer 0.7.3 over 0.7.1 and 0.7.0'
    [IO.File]::WriteAllText((Join-Path $profile 'runtime-0.7.3.txt'),$latestPrior)
    $lastStable = Join-Path $profile 'VODKA-0.7.5'
    [void][IO.Directory]::CreateDirectory((Join-Path $lastStable 'data\7952987A'))
    [IO.File]::WriteAllText((Join-Path $lastStable 'vodka.exe'),'Invalid prior executable')
    Confirm-Legend ($previous.Invoke($null,@([string]$profile)) -eq $lastStable) 'prefer 0.7.5 over all older profiles'
    [IO.File]::WriteAllText((Join-Path $profile 'runtime-0.7.5.txt'),$lastStable)
    $prior076 = Join-Path $profile 'VODKA-0.7.6'
    [void][IO.Directory]::CreateDirectory((Join-Path $prior076 'data\7952987A'))
    [IO.File]::WriteAllText((Join-Path $prior076 'vodka.exe'),'Invalid prior executable')
    Confirm-Legend ($previous.Invoke($null,@([string]$profile)) -eq $prior076) 'prefer 0.7.6 over all older profiles'
    [IO.File]::WriteAllText((Join-Path $profile 'runtime-0.7.6.txt'),$prior076)
    $prior077 = Join-Path $profile 'VODKA-0.7.7'
    [void][IO.Directory]::CreateDirectory((Join-Path $prior077 'data\7952987A'))
    [IO.File]::WriteAllText((Join-Path $prior077 'vodka.exe'),'Invalid prior executable')
    Confirm-Legend ($previous.Invoke($null,@([string]$profile)) -eq $prior077) 'prefer 0.7.7 over all older profiles'
    [IO.File]::WriteAllText((Join-Path $profile 'runtime-0.7.7.txt'),$prior077)
    $prior081 = Join-Path $profile 'VODKA-0.8.1'
    [void][IO.Directory]::CreateDirectory((Join-Path $prior081 'data\7952987A'))
    [IO.File]::WriteAllText((Join-Path $prior081 'vodka.exe'),'Invalid prior executable')
    Confirm-Legend ($previous.Invoke($null,@([string]$profile)) -eq $prior081) 'prefer 0.8.1 over earlier versions'
    [IO.File]::WriteAllText((Join-Path $profile 'runtime-0.8.1.txt'),$prior081)
    $upgraded = $configType.GetConstructors($fi)[0].Invoke([object[]]@([string]$profile,$null,$true))
    Confirm-Legend ($configType.GetField('Root',$fi).GetValue($upgraded) -eq (Join-Path $profile 'VODKA-0.9.0')) 'isolate the previous runtime selector'
    $import = $asm.GetType('RuntimeSetup').GetMethod('ImportProfile',[Reflection.BindingFlags]'Static,NonPublic')
    $rejected = $false
    try { $null = $import.Invoke($null,@([string]$old,[string]$stage,[Threading.CancellationToken]::None)) }
    catch { $rejected = $_.Exception.GetBaseException().Message.Contains('SHA-256') }
    Confirm-Legend ($rejected -and !(Test-Path -LiteralPath (Join-Path $stage 'data'))) 'reject an unverified upgrade source before copying'
    foreach ($marker in '.legends-multiplayer','mods\sixm_host.dll','mods\sixm.dll') {
        $fakeClient = Join-Path $profile ('client-'+[guid]::NewGuid().ToString('N').Substring(0,8))
        [void][IO.Directory]::CreateDirectory((Join-Path $fakeClient 'mods'))
        [IO.File]::WriteAllText((Join-Path $fakeClient $marker),'test marker')
        $rejected = $false
        try { $null = $import.Invoke($null,@([string]$fakeClient,[string]$stage,[Threading.CancellationToken]::None)) }
        catch { $rejected = $_.Exception.GetBaseException().Message.Contains('FasterMP') }
        Confirm-Legend ($rejected -and !(Test-Path -LiteralPath (Join-Path $stage 'data'))) "reject multiplayer import via $marker"
    }
    Write-Output 'Finished offline with no downloads or game processes.'
}
Test-LegendArchive
