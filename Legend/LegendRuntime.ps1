# The Legend launcher configures the renderer process. Saves and caches live under the selected installation.
$script:LegendBackendDir = $PSScriptRoot
. (Join-Path $script:LegendBackendDir 'LegendGpu.ps1')
$script:LegendBuildHashes = [ordered]@{
    R7 = '733E03F64A8BA281E4324ED9FB6BC42CF2E922698E0B4B86B719B4F2BD261546'
    R8 = '72B12B7A138D84C5AECFB7F389C32778A8DFAB04238D9F33D55E73E8B76BBBB5'
    'R8-MFG' = 'ED4812BCE0DDA2CAC10D0F339ADF79FDA3C9D3BB3545391C45011AEA3A1370FE'
    R9 = '2C9CB48053B07BAF63973225538D6315A21C20E614BDB89A5452DE92EC960D02'
    R10 = 'F95FA86F69239354113CC6E686DD7505FFECEB8E345E622D0BFDE1974B9C7B81'
    R11 = '20DA7CDA81E1A191E0BF78AC6560ABC705D13E30D5E751C9387B09906C553029'
    R12 = 'EE2E9F0B85FB4054860F4989448C030F7A131A0CA30E71D36D6699B09FC771B4'
    R13 = '8D6D6905C4DC159189E38CA4328EAAFA467564D39D2653C235D5EFFD4185DD53'
    R14 = '431DD1F7CB228F49DD7F6952A23BCA393AE6A49FF4F23BCCB06387A38B23C5A2'
    R15 = 'E3821D7B48BB9C45C72B03E6505E4BBFF9ACD838E2E844455670A29C99D9C249'
    R16 = 'B3CC223315ECD821156A88A3D2466A2BA6DB8CC5917A1A14273DC141C5169E9E'
}
$script:LegendGameHash = 'E95020B2FA4A721DB3DF59FDECF75621730AC559D8835252F6C3B658D5A08993'

function Get-LegendVerifiedBuilds([string]$Root, [ref]$InstalledHash) {
    $found = [ordered]@{}
    foreach ($id in $script:LegendBuildHashes.Keys) {
        $path = Join-Path $Root "Runtimes/$id/victory.exe"
        if ([IO.File]::Exists($path) -and (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -eq $script:LegendBuildHashes[$id]) {
            $found[$id] = $path
        }
    }
    $receipt = Join-Path $Root 'Runtimes/Installed/renderer.sha256'
    if ([IO.File]::Exists($receipt) -and (Get-Item -LiteralPath $receipt).Length -le 128) {
        $expected = [IO.File]::ReadAllText($receipt).Trim()
        if ($expected -match '^[a-fA-F0-9]{64}$') {
            foreach ($folder in $expected.Substring(0,16),$expected) {
                $installed = Join-Path $Root "Runtimes/Installed/$folder/victory.exe"
                if ([IO.File]::Exists($installed) -and (Get-FileHash -LiteralPath $installed -Algorithm SHA256).Hash -eq $expected) {
                    $found['Installed'] = $installed
                    if ($null -ne $InstalledHash) { $InstalledHash.Value = $expected }
                    break
                }
            }
        }
    }
    return $found
}

function Get-LegendCapabilities {
    param([string]$Root = (Split-Path -Parent $script:LegendBackendDir), [string]$Build)
    $Root = [IO.Path]::GetFullPath($Root)
    $installedHash = $null
    $builds = Get-LegendVerifiedBuilds $Root ([ref]$installedHash)
    $names = @($builds.Keys)
    $probeBuild = if ($Build -and $builds.Contains($Build)) { $Build } elseif ($names.Count) { $names[0] }
    $probeArgs = @{ Root = $Root }
    if ($probeBuild) { $probeArgs.RendererPath = $builds[$probeBuild] }
    $gpu = Get-LegendGpu @probeArgs
    $aa = @('Native')
    if ($gpu.Ready -and $gpu.Dlss) { $aa += 'DLAA','Quality','Balanced','Performance','UltraPerformance' }
    $byBuild = [ordered]@{}
    $aaByBuild = [ordered]@{}
    foreach ($id in $names) {
        $modes = @('Off')
        if ($id -eq 'Installed') {
            $aaByBuild[$id] = @('Native')
            $binDir = [IO.Path]::GetDirectoryName($builds[$id])
            $featureFile = Join-Path $binDir 'features.json'
            if ([IO.File]::Exists($featureFile) -and (Get-Item -LiteralPath $featureFile).Length -le 4096) {
                try {
                    $features = [IO.File]::ReadAllText($featureFile) | ConvertFrom-Json -ErrorAction Stop
                    if ($features.SHA256 -is [string] -and $features.SHA256 -eq $installedHash) {
                        if ($gpu.Dlss -and $gpu.Ready -and $features.DLSS -is [bool] -and $features.DLSS) { $aaByBuild[$id] = $aa }
                        if ($gpu.DlssGMax -ge 2 -and $gpu.Ready -and $features.DLSS2x -is [bool] -and $features.DLSS2x) {
                            $limit = 2
                            if ($features.NegotiatedMFG -is [bool] -and $features.NegotiatedMFG) {
                                $limit = [Math]::Min(6, [int]$gpu.DriverMaxMultiplier)
                            }
                            for ($n = 2; $n -le $limit; $n++) { $modes += "DLSS${n}x" }
                        }
                        if ($gpu.FsrG -and $gpu.Ready -and $features.FSR2x -is [bool] -and $features.FSR2x) { $modes += 'FSR2x' }
                    }
                } catch [System.ArgumentException] { } catch [System.Management.Automation.RuntimeException] { }
            }
            $byBuild[$id] = $modes
            continue
        }
        $aaByBuild[$id] = $aa
        $max = if ($id -in 'R8-MFG','R9','R10','R11','R12','R13','R14','R15','R16' -and $gpu.DlssGMax -ge 2) {
            [Math]::Min(6, [int]$gpu.DriverMaxMultiplier)
        } else { [Math]::Min(4, [int]$gpu.DlssGMax) }
        for ($n = 2; $gpu.Ready -and $n -le $max; $n++) { $modes += "DLSS${n}x" }
        if ($gpu.Ready -and $gpu.FsrG) { $modes += 'FSR2x' }
        $byBuild[$id] = $modes
    }
    $game = Join-Path $Root 'Game'
    $modes = @('Off')
    if ($probeBuild) { $modes = $byBuild[$probeBuild] }
    $reason = if (!$names.Count) { 'Import your compatible renderer or install a verified build under Runtimes.' } elseif (!$gpu.Ready) { $gpu.Reason } else { '' }
    if ($probeBuild -eq 'Installed') { $aa = $aaByBuild[$probeBuild] }
    return [pscustomobject]@{
        Root=$Root; Builds=$names; BuildPaths=$builds; Resolutions=@('1920x1080','2560x1440','3840x2160')
        FrameCaps=@(30,60); AA=$aa; AAByBuild=$aaByBuild; AAReason=$gpu.DlssReason; WindowModes=@('Auto','Windowed','Borderless')
        FrameGeneration=$modes; FrameGenerationByBuild=$byBuild
        FrameGenerationReasons=[pscustomobject]@{ DLSS=$gpu.DlssGReason; FSR=$gpu.FsrGReason }
        GameDirectory=$game; GPU=$gpu; GPUName=$gpu.Name; Ready=[bool]($names.Count -and $gpu.Ready); Reason=$reason
    }
}

function Assert-LegendGameArchives ([string]$GameDirectory) {
    $problems = foreach ($name in 'anim.rpf','audio.rpf','data.rpf','levels.rpf','movies.rpf','navmeshes.rpf','packs.rpf') {
        $path = [IO.Path]::Combine($GameDirectory, $name)
        $reader = $null
        try {
            $reader = [IO.BinaryReader]::new([IO.File]::OpenRead($path))
            # The seven archives in the supported game build start with little-endian RPF9.
            if ($reader.BaseStream.Length -lt 16 -or $reader.ReadUInt32() -ne 0x52504639) { $name }
        } catch [IO.IOException] { $name } catch [UnauthorizedAccessException] { $name }
        finally { if ($reader) { $reader.Dispose() } }
    }
    if ($problems) {
        throw ("Check these missing, unreadable or invalid game archives: {0}. Under Installation, choose the complete 1.0.2.1 game folder containing these files beside game_scarlett_master.exe." -f ($problems -join ', '))
    }
}

function Invoke-LegendProfile {
    [CmdletBinding()]
    param(
        [string]$Root = (Split-Path -Parent $script:LegendBackendDir),
        [string]$GameDirectory,
        [ValidateSet('R7','R8','R8-MFG','R9','R10','R11','R12','R13','R14','R15','R16','Installed')][string]$Build='R7',
        [ValidateSet('1920x1080','2560x1440','3840x2160')][string]$Resolution='1920x1080',
        [ValidateSet(30,60)][int]$FrameCap=60,
        [ValidateSet('Native','DLAA','Quality','Balanced','Performance','UltraPerformance')][string]$AA,
        [ValidateSet('Off','DLSS','FSR','DLSS2x','DLSS3x','DLSS4x','DLSS5x','DLSS6x','FSR2x')][string]$FrameGeneration='Off',
        [ValidateSet('Auto','Windowed','Borderless')][string]$WindowMode='Auto',
        [switch]$CheckSettings
    )
    $ErrorActionPreference = 'Stop'
    $caps = Get-LegendCapabilities -Root $Root -Build $Build
    if (!$caps.Ready) { throw $caps.Reason }
    $Root = $caps.Root
    if (!$AA) { $AA = if ($Build -eq 'Installed') { 'Native' } else { 'DLAA' } }
    if ($Build -notin $caps.Builds) { throw "Install the verified $Build renderer in Runtimes/$Build/victory.exe." }
    if ($AA -notin $caps.AAByBuild[$Build]) { throw "$AA is unavailable on $Build with $($caps.GPUName)." }
    if ($FrameGeneration -eq 'DLSS') { $FrameGeneration='DLSS2x' }
    if ($FrameGeneration -eq 'FSR') { $FrameGeneration='FSR2x' }
    if ($FrameGeneration -notin $caps.FrameGenerationByBuild[$Build]) {
        $why = if ($FrameGeneration -like 'FSR*') { $caps.FrameGenerationReasons.FSR } else { $caps.FrameGenerationReasons.DLSS }
        throw "$FrameGeneration is unavailable on $Build with $($caps.GPUName). $why"
    }
    if (!$GameDirectory) { $GameDirectory = $caps.GameDirectory }
    $GameDirectory = [IO.Path]::GetFullPath($GameDirectory)
    $game = Join-Path $GameDirectory 'game_scarlett_master.exe'
    if (![IO.File]::Exists($game)) { throw 'Select the game folder containing game_scarlett_master.exe.' }
    if ((Get-FileHash -LiteralPath $game -Algorithm SHA256).Hash -ne $script:LegendGameHash) { throw 'This title executable does not match the tested version 1.0.2.1.' }

    $profile = Get-Content -LiteralPath (Join-Path $script:LegendBackendDir 'LegendRenderProfile.json') -Raw | ConvertFrom-Json
    $options = @{}
    if ($Build -ne 'Installed') {
        foreach ($key in $profile.common.PSObject.Properties) { $options[$key.Name] = [string]$key.Value }
        if ($Build -ne 'R7') { foreach ($key in $profile.R8.PSObject.Properties) { $options[$key.Name] = [string]$key.Value } }
        if ($Build -in 'R11','R12','R13','R14','R15','R16') { $options.VICTORY_PRELOAD_CURATED_MESH_LIMIT = '11' }
        if ($Build -in 'R12','R13','R14','R15','R16') {
            $options.VICTORY_HEAP_ALIGN_WATCH_SCAN = '1'
            $priority = @($profile.R12PriorityPipelines)
            if ($Build -in 'R14','R15','R16') {
                $options.VICTORY_PRELOAD_CURATED_MESH_LIMIT = '14'
                $priority = @($profile.R13DriveCuratedPipelines) + @($profile.R14PriorityPipelines) + $priority
                $options.VICTORY_PREPARE_PIPELINE_KEYS = (($priority + ($options.VICTORY_PREPARE_PIPELINE_KEYS -split ',')) | Select-Object -Unique) -join ','
            } else {
                $options.VICTORY_PREPARE_PIPELINE_KEYS = ($priority + $options.VICTORY_PREPARE_PIPELINE_KEYS) -join ','
            }
        }
        if ($Build -in 'R13','R14','R15','R16') {
            $options.VICTORY_VIEW_SHARDED_READS = '1'
            $options.VICTORY_ASK_SPANS_KEPT = '1'
        }
        if ($Build -in 'R15','R16') {
            $options.VICTORY_TEXTURE_PROBE_HOLE = '1'
            $options.VICTORY_DETILE_VECTOR_BLOCKS = '1'
        }
        if ($Build -eq 'R16') {
            $options.VICTORY_CARD_BLOCK_ASYNC = '1'
            $options.VICTORY_DSTORAGE_SCRATCH_KIB = '1024'
            $options.VICTORY_ROUTE_MESH_KEYS = $profile.R16RoutePipelines -join ','
        }
    } else {
        $options.VICTORY_RAY_TRACING = 'off'
        $options.VICTORY_SETTINGS_FILE = 'none'
        $options.VICTORY_LOAD_FPS = '30'
        $options.VICTORY_PACE = '1'
    }
    $options.VICTORY_DATA_DIR = Join-Path $Root 'Data'
    $options.VICTORY_CACHE_DIR = Join-Path $Root 'Cache'
    $options.VICTORY_GAME_DIR = $GameDirectory
    $options.VICTORY_RESOLUTION = $Resolution
    $options.VICTORY_OUTPUT = $Resolution
    $playFps = $FrameCap
    $presentCap = $FrameCap
    if ($FrameGeneration -ne 'Off') {
        # The guest accepts only 30 or 60. Zero would revert its simulation to 30.
        # Generated frames are scheduled by the vendor's swap chain independently.
        $playFps = 60
        $presentCap = 0
        $options.VICTORY_PRESENT_SYNC = '0'
        $options.VICTORY_PRESENT_SMOOTH = '0'
        $options.VICTORY_PRESENT_TEARING = '1'
    }
    $options.VICTORY_PLAY_FPS = "$playFps"
    $options.VICTORY_PRESENT_CAP = "$presentCap"
    $options.VICTORY_DISCORD = '0'
    $options.VICTORY_DUALSENSE = 'auto'
    $options.VICTORY_FRAME_TIMES = '0'
    $options.VICTORY_GPU_PASS_TIMES = '0'
    $options.VICTORY_GPU_COST = '0'
    $options.VICTORY_LOG = 'warn,victory_gpu::dlss=info,victory_gpu::dlssg=info,victory_gpu::framegen=info,victory_gpu::load_rate=info,victory_hle::save_read=info,victory_loader::resolution=info'
    $options.VICTORY_WINDOW_MODE = if ($WindowMode -eq 'Auto') {
        if ($Resolution -eq '3840x2160') { 'borderless' } else { 'windowed' }
    } else { $WindowMode.ToLowerInvariant() }
    if ($Resolution -eq '3840x2160') {
        $options.VICTORY_TITLE_HEAP_EXTRA_MB = '1024'
        $options.VICTORY_TITLE_TARGET_POOL_MB = '1536'
    }
    $gpu = $caps.GPU
    if ($gpu.VendorId -ne 0x10de) { $options.Remove('VICTORY_WAVE32_NVIDIA') }
    # The measured 32 GiB profile uses larger optional pools; avoid forcing that tier on smaller GPUs.
    if ($gpu.DedicatedMiB -lt 24576) {
        $options.Remove('VICTORY_CARD_BUFFERS_MB')
        $options.Remove('VICTORY_CARD_WINDOWS_MB')
        $options.Remove('VICTORY_WINDOW_UPLOAD_VRAM_MB')
    } elseif ($Build -in 'R14','R15','R16') {
        $options.VICTORY_WINDOW_UPLOAD_LOCAL_BURST = '1'
    }
    $options.VICTORY_FRAME_GEN = 'off'
    if ($FrameGeneration -like 'DLSS*') {
        $options.VICTORY_FRAME_GEN = 'dlss'
        $options.VICTORY_STREAMLINE_DIR = $gpu.StreamlineDir
        $options.VICTORY_CAMERA_CAPTURE = '1'
        $options.VICTORY_DLSSG_EVERY_FRAME = '1'
        $options.VICTORY_DLSSG_FRAMES = [string]([int]($FrameGeneration.Substring(4,1))-1)
    } elseif ($FrameGeneration -eq 'FSR2x') {
        $options.VICTORY_FRAME_GEN = 'fsr'
        $options.VICTORY_FSR_FG_DIR = $gpu.FsrDir
    }
    if ($AA -eq 'Native') {
        $options.VICTORY_UPSCALE = 'off'
        $options.VICTORY_RENDER_SCALE = '1'
        if ($FrameGeneration -ne 'Off') {
            # Tag full-size depth/motion vectors at the renderer's FidelityFX interception point.
            $options.VICTORY_UPSCALE = 'stretch'
            $options.VICTORY_UPSCALE_QUALITY = 'dlaa'
        }
    } else {
        $options.VICTORY_UPSCALE = 'dlss'
        $options.VICTORY_UPSCALE_QUALITY = if ($AA -eq 'UltraPerformance') { 'ultra_performance' } else { $AA.ToLowerInvariant() }
        $options.VICTORY_DLSS_QUALITY = @{DLAA='5';Quality='2';Balanced='1';Performance='0';UltraPerformance='3'}[$AA]
        $options.VICTORY_UPSCALER = '7'
        # The renderer derives FFX_SCALE for the requested dimensions, including even-pixel alignment.
        if ($FrameGeneration -like 'DLSS*') {
            if (!$gpu.CombinedDlssDir) {
                throw 'DLAA or DLSS combined with NVIDIA frame generation needs the signed nvngx_dlss.dll in the selected Streamline folder. Run Legend/Install-LegendGraphics.ps1 -Root . -Provider NVIDIA and use the installed runtime.'
            }
            $options.VICTORY_DLSS_DIR = $gpu.CombinedDlssDir
        } elseif ($gpu.DlssDir) { $options.VICTORY_DLSS_DIR = $gpu.DlssDir }
    }
    $logs = Join-Path $Root 'Logs/Legend'
    $prefix = Join-Path $logs ([DateTime]::UtcNow.ToString('yyyyMMdd-HHmmssfffZ') + '-' + [guid]::NewGuid().ToString('N').Substring(0,8))
    $session = [pscustomobject]@{
        Build=$Build; Renderer=$caps.BuildPaths[$Build]; Resolution=$Resolution; FrameCap=$playFps; AA=$AA
        RequestedFrameCap=$FrameCap; PresentCap=$presentCap
        FrameGeneration=$FrameGeneration; WindowMode=$options.VICTORY_WINDOW_MODE; GameDirectory=$GameDirectory
        DataDirectory=$options.VICTORY_DATA_DIR; CacheDirectory=$options.VICTORY_CACHE_DIR; Settings=$options
        LogFile=($prefix + '-stderr.log'); ProcessId=0; ProcessStartTicks=[long]0; LogOffset=[long]0; LastWarning=''
        SawWorld=$false; SawDLSS=$false; SawFG=$false; DlssWindow=''; FeatureMismatch=''; WindowSized=$false
    }
    if ($CheckSettings) { return $session }
    if (Get-Process -Name victory -ErrorAction SilentlyContinue) { throw 'Close the running renderer before starting another play session.' }
    if ($Build -ne 'Installed') { Assert-LegendGameArchives $GameDirectory }
    foreach ($dir in $logs,$options.VICTORY_DATA_DIR,$options.VICTORY_CACHE_DIR) { [void][IO.Directory]::CreateDirectory($dir) }
    $graphicsXml = Join-Path $options.VICTORY_DATA_DIR '7952987A/storage/settings/settings.xml'
    if ($Build -ne 'Installed' -and [IO.File]::Exists($graphicsXml)) {
        & (Join-Path $script:LegendBackendDir 'Set-RasterShadows.ps1') -Path $graphicsXml -DisableMotionBlur -WaterReflectionSize Detailed
    }
    $saved = @{}
    foreach ($item in Get-ChildItem Env:VICTORY_*) { $saved[$item.Name]=$item.Value }
    $layers = [Environment]::GetEnvironmentVariable('__COMPAT_LAYER','Process')
    try {
        foreach ($name in $saved.Keys) { [Environment]::SetEnvironmentVariable($name,$null,'Process') }
        foreach ($entry in $options.GetEnumerator()) { [Environment]::SetEnvironmentVariable($entry.Key,[string]$entry.Value,'Process') }
        if (($layers -split '\s+') -notcontains 'HIGHDPIAWARE') { [Environment]::SetEnvironmentVariable('__COMPAT_LAYER',("$layers HIGHDPIAWARE").Trim(),'Process') }
        $proc = Start-Process -FilePath $session.Renderer -ArgumentList @('run',('"' + $game + '"'),'--execute') -WorkingDirectory $Root -PassThru -WindowStyle Normal -RedirectStandardOutput ($prefix + '-stdout.log') -RedirectStandardError $session.LogFile
    } finally {
        foreach ($name in $options.Keys) { [Environment]::SetEnvironmentVariable($name,$null,'Process') }
        foreach ($entry in $saved.GetEnumerator()) { [Environment]::SetEnvironmentVariable($entry.Key,$entry.Value,'Process') }
        [Environment]::SetEnvironmentVariable('__COMPAT_LAYER',$layers,'Process')
    }
    $session.ProcessId = $proc.Id
    $session.ProcessStartTicks = $proc.StartTime.ToUniversalTime().Ticks
    if ($session.WindowMode -eq 'windowed') {
        if (!('DisplayGeometry' -as [type])) { Add-Type -Path (Join-Path $script:LegendBackendDir 'DisplayGeometry.cs') }
        try {
            $hwnd = [DisplayGeometry]::FindWindow($proc.Id)
            $dims = $Resolution.Split('x')
            [void][DisplayGeometry]::FitAwareClient($hwnd,[int]$dims[0],[int]$dims[1])
            $session.WindowSized = $true
        } catch { $session.LastWarning = 'The requested window size could not be confirmed.' }
    }
    return $session
}

function Get-LegendSessionStatus {
    param([Parameter(Mandatory)]$Session)
    $process = Get-Process -Id $Session.ProcessId -ErrorAction SilentlyContinue
    $alive = $process -and $process.StartTime -and $process.StartTime.ToUniversalTime().Ticks -eq $Session.ProcessStartTicks
    if ([IO.File]::Exists($Session.LogFile)) {
        $stream = $null
        $reader = $null
        try {
            $stream = [IO.File]::Open($Session.LogFile,'Open','Read',[IO.FileShare]::ReadWrite)
            if ($Session.LogOffset -gt $stream.Length) { $Session.LogOffset = 0 }
            $stream.Position = $Session.LogOffset
            $reader = [IO.StreamReader]::new($stream)
            while ($null -ne ($line = $reader.ReadLine())) {
                if ($line.IndexOf([char]27) -ge 0) {
                    $line = $line -replace '\x1b\[[0-9;:]*m',''
                }
                if ($line -match 'DLSS: feature made.*?output=\((\d+),\s*(\d+)\).*?quality=(\d+)\b') {
                    $actualSize = $Matches[1] + 'x' + $Matches[2]
                    $actualQuality = $Matches[3]
                    $Session.SawDLSS = $actualSize -eq $Session.Resolution -and $actualQuality -eq $Session.Settings.VICTORY_DLSS_QUALITY
                    $Session.FeatureMismatch = if ($Session.SawDLSS) { '' } else { "The renderer reported $actualSize and NGX mode $actualQuality. You selected $($Session.Resolution) and NGX mode $($Session.Settings.VICTORY_DLSS_QUALITY)." }
                }
                if ($line -match "the world.s first frame|loading over:") { $Session.SawWorld=$true }
                if ($Session.FrameGeneration -like 'DLSS*' -and $line.Contains('DLSS-G: window')) {
                    # Legacy Streamline polling samples a counter periodically. It does not
                    # measure the multiplier of a single input frame or the display frame rate.
                    $fields = @{}
                    foreach ($field in [regex]::Matches($line, '(?:^|\s)(real|generating_presents|generating|status|result|frames_per_present|sdk_samples|sdk_presented|sdk_single|sdk_errors)=("[^"]*"|\S+)')) {
                        $fields[$field.Groups[1].Value] = $field.Groups[2].Value.Trim('"')
                    }
                    $Session.SawFG = $false
                    $Session.DlssWindow = 'Waiting for a complete DLSS-G activity sample.'
                    if ($fields.real -match '^\d{1,10}$' -and $fields.generating_presents -match '^\d{1,10}$' -and
                        [long]$fields.generating_presents -le [long]$fields.real -and $fields.generating -in 'true','false') {
                        $Session.SawFG = [long]$fields.generating_presents -gt 0 -and $fields.status -eq 'ok' -and $fields.result -eq 'eOk'
                        $endState = if ($fields.generating -eq 'true') { 'on' } else { 'off' }
                        $Session.DlssWindow = "The renderer enabled DLSS-G for $($fields.generating_presents) of $($fields.real) real presents in the sample and ended with it $endState."
                        if ($fields.result -ne 'eOk' -or $fields.status -ne 'ok') { $Session.DlssWindow += ' Streamline did not confirm healthy operation.' }
                    }
                    if ($fields.ContainsKey('sdk_samples')) {
                        $numeric = @('real','sdk_samples','sdk_presented','sdk_single','sdk_errors') |
                            Where-Object { $fields[$_] -notmatch '^\d{1,10}$' }
                        if (!$numeric -and [long]$fields.sdk_samples + [long]$fields.sdk_errors -eq [long]$fields.real -and
                            [long]$fields.sdk_single -le [long]$fields.sdk_samples -and [long]$fields.sdk_single -le [long]$fields.sdk_presented) {
                            $Session.DlssWindow += " NVIDIA counted $($fields.sdk_presented) presented frames across $($fields.sdk_samples) successful queries. $($fields.sdk_single) returned one frame."
                            if ([long]$fields.sdk_errors -gt 0) { $Session.DlssWindow += " $($fields.sdk_errors) queries had an error." }
                            $Session.SawFG = $Session.SawFG -and [long]$fields.sdk_presented -gt [long]$fields.sdk_samples
                        } else {
                            $Session.SawFG = $false
                            $Session.DlssWindow += ' Waiting for valid presentation counts.'
                        }
                    } elseif ($fields.frames_per_present -match '^\d{1,10}$' -and $fields.result -eq 'eOk') {
                        $Session.DlssWindow += " Streamline sampled counter $($fields.frames_per_present)."
                    }
                }
                if ($Session.FrameGeneration -eq 'FSR2x' -and $line -match 'frame generation: context made') { $Session.SawFG=$true }
                if ($line -match 'DLSS: super sampling is not available|the upscale stays a stretch|that upscale is a stretch|frame generation stays off|presenting without it|frame generation: no context|frame generation.*failed|DLSS-G: constants refused') { $Session.LastWarning=$line }
            }
            $Session.LogOffset=$stream.Position
        } catch [IO.IOException] { } finally {
            if ($reader) { $reader.Dispose() } elseif ($stream) { $stream.Dispose() }
        }
    }
    if (!$alive) {
        $message = if ($Session.LastWarning) { "The game closed. $($Session.LastWarning)" } else { 'The game has closed.' }
        return [pscustomobject]@{State='Exited';Message=$message}
    }
    if ($Session.LastWarning) { return [pscustomobject]@{State='Warning';Message=$Session.LastWarning} }
    if ($Session.FeatureMismatch) { return [pscustomobject]@{State='Warning';Message=$Session.FeatureMismatch} }
    if ($Session.SawWorld -and (($Session.AA -ne 'Native' -and !$Session.SawDLSS) -or ($Session.FrameGeneration -ne 'Off' -and !$Session.SawFG))) {
        $message='The world has loaded. Waiting for the renderer to confirm the requested display features.'
        if ($Session.DlssWindow) { $message += ' ' + $Session.DlssWindow }
        return [pscustomobject]@{State='Starting';Message=$message}
    }
    if ($Session.SawWorld) {
        $message='The world has loaded.'
        if ($Session.DlssWindow) {
            $message += ' ' + $Session.DlssWindow
        } elseif ($Session.FrameGeneration -eq 'FSR2x' -and $Session.SawFG) {
            $message += ' The renderer created the FSR frame-generation context.'
        }
        return [pscustomobject]@{State='Running';Message=$message}
    }
    return [pscustomobject]@{State='Starting';Message='The renderer is loading.'}
}
