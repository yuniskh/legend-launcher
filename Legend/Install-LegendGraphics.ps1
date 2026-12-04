#requires -Version 5.1
[CmdletBinding()]
param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot),
    [Parameter(Mandatory)][ValidateSet('NVIDIA','AMD')][string]$Provider,
    # Optional original NVIDIA SDK zip or AMD SDK checkout for an offline installation.
    [string]$OfflinePackage
)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

$isNvidia = $Provider -eq 'NVIDIA'
if ($isNvidia) {
    $packageDir = 'streamline'
    $version = '2.14.16'
    $officialArchive = 'https://github.com/NVIDIA-RTX/Streamline/releases/download/v2.14.16/streamline-sdk-v2.14.16.zip'
    $archiveHash = '32041E51DB0CAB709A271B72A352281B690C2ABBD669A827809401A5DD23956B'
    # Copy the entry DLL last when completing an existing installation.
    $files = [ordered]@{
        'license.txt' = '7B6F23E7D6F3AD6292F9308D2B42CDC3D82AE4E9B2ABB55F230279D83BEDD43D'
        'bin/x64/nis.license.txt' = 'F80ECFBCE8A84A5B4C1C59DC5A9F0EE9CF5A989C9FBA3A9486EE874F7595A454'
        'bin/x64/nvngx_dlss.license.txt' = '3027F23CA5A46DD9CB8183FBD522983A86F64D7DAAC5982912BF9F214671F294'
        'bin/x64/reflex.license.txt' = 'EBF83C07FB3B2939908C3795D887AFDE3161C89A28BA391724EFC784CE1BDABE'
        'bin/x64/nvngx_dlss.dll' = 'D00B5B0AB29C3CA101B70C3A5ECB3A01B7EF33766A3383A28A18623083E6123E'
        'bin/x64/nvngx_dlssg.dll' = '8D59D49B36410DD6B62FEF2503A5871D347415BD85D943FA0848563A95DD50C7'
        'bin/x64/sl.common.dll' = '38EEA3B4209AFC455636EA372B5933D65FCC13BECEC6C84D101DCFC4D8648F75'
        'bin/x64/sl.pcl.dll' = '5698C38E722318681F215C9FE68E45B9BEDD51378ACC699D8EEE26E961E57770'
        'bin/x64/sl.reflex.dll' = '443577E869352436FF7EC8F4D9C90418D3E95368436CE219261E0F4F07A38122'
        'bin/x64/sl.dlss_g.dll' = '3ED9538DF724993BEA8A050195A6A78B9C8C8A566D5B05ADE477AAB3C390E90F'
        'bin/x64/sl.interposer.dll' = 'B1D7395AEBD7B9722841D64DCF7433680020B6A8E421F851C16D5BA0C2182EDF'
    }
} else {
    $packageDir = 'fidelityfx'
    $version = '2.4.0'
    $baseUrl = 'https://raw.githubusercontent.com/GPUOpen-LibrariesAndSDKs/FidelityFX-SDK/v2.4.0'
    $files = [ordered]@{
        'LICENSE-SDK.md' = '410F9C138E766E846ACF2DC93DB768198DEF0293A017D7E3296815B451688DBE'
        'LICENSE-FidelityFX.md' = '32357259B965D6A8001E9E508BA60EDA6034027C5923A7D226FFBAFF813C2BFB'
        'amd_fidelityfx_framegeneration_dx12.dll' = 'E6843252F58B0341A0D80F6A20BC0D840643EE95BC48C22CAC08745344577BB6'
        'amd_fidelityfx_loader_dx12.dll' = 'E2191D3C0828BE45EB8AFFD4E3EC0378F2293ADC345B772A7170EDCF3B021ECB'
    }
    $source = @{
        'LICENSE-SDK.md' = 'docs/license.md'
        'LICENSE-FidelityFX.md' = 'Kits/FidelityFX/docs/license.md'
        'amd_fidelityfx_framegeneration_dx12.dll' = 'Kits/FidelityFX/signedbin/amd_fidelityfx_framegeneration_dx12.dll'
        'amd_fidelityfx_loader_dx12.dll' = 'Kits/FidelityFX/signedbin/amd_fidelityfx_loader_dx12.dll'
    }
}

function Assert-RegularPath([string]$Path) {
    $item = Get-Item -LiteralPath $Path -Force -ErrorAction SilentlyContinue
    if ($item -and ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "The installer cannot write through a link or junction: $Path"
    }
}

function Confirm-PackageFile([string]$Path, [string]$Relative) {
    $expected = $files[$Relative]
    if ((Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash -ne $expected) {
        throw "Checksum mismatch for $Relative. Expected the official $Provider $version file."
    }
    if ([IO.Path]::GetExtension($Relative) -eq '.dll') {
        $signature = Get-AuthenticodeSignature -LiteralPath $Path
        $publisher = if ($signature.SignerCertificate) {
            $signature.SignerCertificate.GetNameInfo([Security.Cryptography.X509Certificates.X509NameType]::SimpleName,$false)
        }
        $expectedPublisher = if ($isNvidia) { 'NVIDIA Corporation' } else { 'Advanced Micro Devices' }
        if ($signature.Status -ne 'Valid' -or $publisher -ne $expectedPublisher) {
            throw "Windows could not verify the expected publisher for $Relative."
        }
    }
}

$rootItem = Get-Item -LiteralPath $Root -Force
if (!$rootItem.PSIsContainer -or $rootItem.PSProvider.Name -ne 'FileSystem') {
    throw 'Choose the existing Legend installation folder as -Root.'
}
$vendor = Join-Path $rootItem.FullName 'vendor'
Assert-RegularPath $vendor
[void][IO.Directory]::CreateDirectory($vendor)
$destination = Join-Path $vendor $packageDir
$lockPath = Join-Path $vendor ('.legend-' + $packageDir + '.lock')
Assert-RegularPath $lockPath
# DeleteOnClose also releases the lock on cancellation. Different providers install independently.
try {
    $lock = [IO.FileStream]::new($lockPath,[IO.FileMode]::OpenOrCreate,[IO.FileAccess]::ReadWrite,
        [IO.FileShare]::None,1,[IO.FileOptions]::DeleteOnClose)
} catch [IO.IOException] {
    throw "Another install may already be running for $Provider. Retry when it finishes. $($_.Exception.Message)"
}

$stage = $null
try {
    Assert-RegularPath $destination
    if ([IO.File]::Exists($destination)) { throw "A file occupies the installation folder: $destination" }
    if ($isNvidia) {
        Assert-RegularPath (Join-Path $destination 'bin')
        Assert-RegularPath (Join-Path $destination 'bin/x64')
    }
    $missing = @(foreach ($relative in $files.Keys) {
        $path = Join-Path $destination $relative
        Assert-RegularPath $path
        if ([IO.Directory]::Exists($path)) { throw "A directory occupies an expected file: $path" }
        if ([IO.File]::Exists($path)) { Confirm-PackageFile $path $relative } else { $relative }
    })
    if ($missing.Count -eq 0) {
        Write-Output "$Provider $version is already installed and verified in $destination"
        return
    }

    # Short staging paths leave room for filenames on Windows PowerShell 5.1.
    $candidate = Join-Path $vendor ('.lg-' + [Guid]::NewGuid().ToString('N').Substring(0,16))
    if (Test-Path -LiteralPath $candidate) { throw 'Staging directory already exists. Retry installation.' }
    $stage = $candidate
    $payload = Join-Path $stage 'p'
    [void][IO.Directory]::CreateDirectory($payload)
    $oldTls = [Net.ServicePointManager]::SecurityProtocol
    try {
        [Net.ServicePointManager]::SecurityProtocol = $oldTls -bor [Net.SecurityProtocolType]::Tls12
        if ($isNvidia) {
            $archive = if ($OfflinePackage) {
                (Get-Item -LiteralPath $OfflinePackage).FullName
            } else {
                $download = Join-Path $stage 'streamline-sdk.zip'
                Invoke-WebRequest -UseBasicParsing -Uri $officialArchive -OutFile $download
                $download
            }
            if ((Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -ne $archiveHash) {
                throw "NVIDIA archive checksum mismatch for Streamline $version."
            }
            Add-Type -AssemblyName System.IO.Compression.FileSystem
            $zip = [IO.Compression.ZipFile]::OpenRead($archive)
            try {
                foreach ($relative in $missing) {
                    $entry = $zip.GetEntry($relative)
                    if (!$entry) { throw "Official archive is missing $relative." }
                    $file = Join-Path $payload $relative
                    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($file))
                    [IO.Compression.ZipFileExtensions]::ExtractToFile($entry,$file,$false)
                }
            } finally { $zip.Dispose() }
        } else {
            foreach ($relative in $missing) {
                $file = Join-Path $payload $relative
                if ($OfflinePackage) {
                    [IO.File]::Copy((Join-Path $OfflinePackage $source[$relative]),$file,$false)
                } else {
                    Invoke-WebRequest -UseBasicParsing -Uri ($baseUrl + '/' + $source[$relative]) -OutFile $file
                }
            }
        }
    } finally { [Net.ServicePointManager]::SecurityProtocol = $oldTls }

    foreach ($relative in $missing) { Confirm-PackageFile (Join-Path $payload $relative) $relative }
    if (![IO.Directory]::Exists($destination)) {
        # Publish the entire verified payload in one same-volume rename.
        [IO.Directory]::Move($payload,$destination)
    } else {
        # Preserve other SDK files, including developer headers. Never overwrite an existing file.
        $added = [Collections.Generic.List[string]]::new()
        try {
            foreach ($relative in $missing) {
                $path = Join-Path $destination $relative
                [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path))
                [IO.File]::Move((Join-Path $payload $relative),$path)
                $added.Add($relative)
            }
        } catch {
            foreach ($relative in $added) {
                $path = Join-Path $destination $relative
                if ([IO.File]::Exists($path) -and (Get-FileHash -LiteralPath $path).Hash -eq $files[$relative]) {
                    [IO.File]::Delete($path)
                }
            }
            throw
        }
    }
    Write-Output "$Provider $version installed and verified in $destination"
} finally {
    try {
        if ($stage -and [IO.Directory]::Exists($stage)) {
            $resolved = (Get-Item -LiteralPath $stage -Force).FullName
            Assert-RegularPath $resolved
            if ([IO.Path]::GetDirectoryName($resolved) -eq $vendor -and
                [IO.Path]::GetFileName($resolved) -match '^\.lg-[0-9a-f]{16}$') {
                Remove-Item -LiteralPath $resolved -Recurse -Force
            }
        }
    } finally { $lock.Dispose() }
}
