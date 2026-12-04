# Query the same default D3D12 adapter the renderer opens. Optional vendor
# runtimes are local installations. Other installed adapters cannot pass this check.
function Invoke-LegendGpuProbe {
    param([string]$Program, [string]$Arguments = '')
    $start = New-Object System.Diagnostics.ProcessStartInfo
    $start.FileName = $Program
    $start.Arguments = $Arguments
    $start.UseShellExecute = $false
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $start.CreateNoWindow = $true
    $process = [Diagnostics.Process]::Start($start)
    try {
        $stdout = $process.StandardOutput.ReadToEndAsync()
        $stderr = $process.StandardError.ReadToEndAsync()
        if (!$process.WaitForExit(20000)) {
            $process.Kill()
            throw 'The graphics capability check timed out.'
        }
        $output = $stdout.GetAwaiter().GetResult()
        $null = $stderr.GetAwaiter().GetResult()
        $record = @($output -split '\r?\n' | Where-Object { $_.StartsWith('{') })
        if ($process.ExitCode -ne 0 -or $record.Count -ne 1) {
            throw 'The graphics driver could not complete the capability check.'
        }
        return ($record[0] | ConvertFrom-Json)
    } finally {
        $process.Dispose()
    }
}

function Find-LegendRuntimeDirectory {
    param([string[]]$Candidates, [string[]]$Files, [string]$Publisher)
    foreach ($dir in @($Candidates | Where-Object { $_ } | Select-Object -Unique)) {
        if (![IO.Path]::IsPathRooted($dir) -or ![IO.Directory]::Exists($dir)) { continue }
        $filesFound = $true
        foreach ($file in $Files) {
            if (![IO.File]::Exists([IO.Path]::Combine($dir,$file))) { $filesFound = $false; break }
        }
        if (!$filesFound) { continue }
        foreach ($file in $Files) {
            $sig = Get-AuthenticodeSignature -LiteralPath ([IO.Path]::Combine($dir,$file))
            if ($sig.Status -ne 'Valid' -or !$sig.SignerCertificate -or
                $sig.SignerCertificate.Subject -notmatch $Publisher) { $filesFound = $false; break }
        }
        if ($filesFound) { return [IO.Path]::GetFullPath($dir) }
    }
}

function Get-LegendGpu {
    param([Parameter(Mandatory)][string]$Root, [string]$RendererPath)
    $caps = [ordered]@{
        Name = 'Unknown GPU'; VendorId = 0; DeviceId = 0; DedicatedMiB = 0
        Ready = $false; Reason = ''; MeshShaders = $false; RayTracing = $false
        Dlss = $false; DlssReason = 'DLAA and DLSS require a compatible NVIDIA RTX adapter and its NGX runtime.'
        DlssDir = ''; CombinedDlssDir = ''; DlssGMax = 1; DriverMaxMultiplier = 1; DlssgHardwareMaxTotal = 1
        DlssGReason = 'DLSS frame generation requires a supported NVIDIA adapter and Streamline.'
        StreamlineDir = ''; FsrG = $false; FsrGReason = 'A signed AMD FidelityFX frame generation runtime is required.'
        FsrDir = ''
    }
    $probe = Join-Path $PSScriptRoot 'LegendGpu.exe'
    try { $adapter = Invoke-LegendGpuProbe $probe }
    catch { $caps.Reason = $_.Exception.Message; return [pscustomobject]$caps }
    if ($adapter.Error) { $caps.Reason = $adapter.Error; return [pscustomobject]$caps }
    foreach ($key in 'Name','VendorId','DeviceId','DedicatedMiB','MeshShaders','RayTracing') {
        $caps[$key] = $adapter.$key
    }
    if ($adapter.Software -or !$adapter.Shader66 -or !$adapter.MeshShaders) {
        $caps.Reason = 'This renderer needs a hardware Direct3D 12 adapter with Shader Model 6.6 and mesh shaders.'
        return [pscustomobject]$caps
    }
    $caps.Ready = $true
    $exeDir = if ($RendererPath) { [IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($RendererPath)) }
    if ($adapter.VendorId -eq 0x10de) {
        $caps.DlssDir = Find-LegendRuntimeDirectory @($env:VICTORY_DLSS_DIR,$exeDir,(Join-Path $Root 'vendor\dlss')) @('nvngx_dlss.dll') 'O=NVIDIA Corporation[,\s]'
        # The renderer also resolves NVIDIA's driver-managed model store. It copies
        # the newest numeric version's *.bin to its own nvngx_dlss.dll at startup.
        $store = Join-Path $env:ProgramData 'NVIDIA\NGX\models\dlss\versions'
        $models = @(Get-ChildItem -LiteralPath $store -Directory -ErrorAction SilentlyContinue |
            Where-Object { $_.Name -match '^\d+$' } | Sort-Object { [decimal]$_.Name } -Descending)
        $driverModel = $false
        foreach ($model in $models) {
            if (Get-ChildItem -LiteralPath (Join-Path $model.FullName 'files') -Filter '*.bin' -File -ErrorAction SilentlyContinue | Select-Object -First 1) {
                $driverModel = $true; break
            }
        }
        $core = (Get-ItemProperty -LiteralPath 'HKLM:\SOFTWARE\NVIDIA Corporation\Global\NGXCore' -ErrorAction SilentlyContinue).FullPath
        $hasCore = $core -and ([IO.File]::Exists([IO.Path]::Combine($core,'_nvngx.dll')) -or [IO.File]::Exists([IO.Path]::Combine($core,'nvngx.dll')))
        $slFiles = 'sl.interposer.dll','sl.common.dll','sl.pcl.dll','sl.reflex.dll','sl.dlss_g.dll','nvngx_dlssg.dll'
        $caps.StreamlineDir = Find-LegendRuntimeDirectory @($env:VICTORY_STREAMLINE_DIR,(Join-Path $Root 'vendor\streamline\bin\x64'),$exeDir) $slFiles 'O=NVIDIA Corporation[,\s]'
        if ($caps.StreamlineDir) {
            $caps.CombinedDlssDir = Find-LegendRuntimeDirectory @($caps.StreamlineDir) @('nvngx_dlss.dll') 'O=NVIDIA Corporation[,\s]'
            if (!$driverModel -and !$caps.DlssDir) { $caps.DlssDir = $caps.CombinedDlssDir }
            try {
                $sl = Invoke-LegendGpuProbe $probe ('--streamline "'+$caps.StreamlineDir+'"')
                if ($sl.MaxGenerated) {
                    $caps.DriverMaxMultiplier = 1 + [int]$sl.MaxGenerated
                    $caps.DlssgHardwareMaxTotal = $caps.DriverMaxMultiplier
                    $caps.DlssGMax = [Math]::Min(4, $caps.DriverMaxMultiplier)
                    $caps.DlssGReason = 'Streamline verified support on the active adapter.'
                } elseif ($sl.FrameGenReason) { $caps.DlssGReason = $sl.FrameGenReason }
            } catch { $caps.DlssGReason = $_.Exception.Message }
        } else {
            $caps.DlssGReason = 'Install the signed NVIDIA Streamline production plug-ins in vendor\streamline\bin\x64.'
        }
        $caps.Dlss = $adapter.Name -match '\bRTX\b' -and $hasCore -and ($driverModel -or $caps.DlssDir)
        if ($caps.Dlss) { $caps.DlssReason = 'NVIDIA RTX and NGX detected. The renderer checks SuperSampling.Available at startup.' }
    }
    $fsrCandidates = @($env:VICTORY_FSR_FG_DIR,(Join-Path $Root 'vendor\fidelityfx'),$exeDir)
    $amd = '(?:^|,\s*)O="?Advanced Micro Devices(?:,? Inc\.?)?"?(?:,|$)'
    $caps.FsrDir = Find-LegendRuntimeDirectory $fsrCandidates @('amd_fidelityfx_loader_dx12.dll','amd_fidelityfx_framegeneration_dx12.dll') $amd
    if (!$caps.FsrDir) {
        $caps.FsrDir = Find-LegendRuntimeDirectory $fsrCandidates @('amd_fidelityfx_dx12.dll') $amd
    }
    if ($caps.FsrDir) {
        try {
            $fg = Invoke-LegendGpuProbe $probe ('--fidelityfx "'+$caps.FsrDir+'"')
            $caps.FsrG = [bool]$fg.FsrReady
            if ($caps.FsrG) {
                $caps.FsrGReason = 'AMD FidelityFX created its swap chain and frame-generation context on the active GPU.'
            } elseif ($fg.FrameGenReason) { $caps.FsrGReason = $fg.FrameGenReason }
        } catch { $caps.FsrGReason = $_.Exception.Message }
    }
    return [pscustomobject]$caps
}
