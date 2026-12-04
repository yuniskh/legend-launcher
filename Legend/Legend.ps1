[CmdletBinding()]
param(
    [string]$Root,
    [string]$SettingsPath = (Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'Legend\settings.json'),
    [switch]$Play,
    [switch]$SmokeTest
)

$ErrorActionPreference = 'Stop'
if ($Play -and $SmokeTest) { throw 'Choose Play or SmokeTest.' }
if ($SmokeTest -and !$PSBoundParameters.ContainsKey('SettingsPath')) { $SettingsPath = $null }
if (!$Root) { $Root = Split-Path -Parent $PSScriptRoot }
try {
    $runtimeFile = Join-Path $PSScriptRoot 'LegendRuntime.ps1'
    if (![IO.File]::Exists($runtimeFile)) { throw 'Keep Legend.ps1 and LegendRuntime.ps1 together in the extracted Legend folder.' }
    . $runtimeFile
    . (Join-Path $PSScriptRoot 'LegendUpdates.ps1')
    $caps = Get-LegendCapabilities -Root $Root
} catch {
    if (!$SmokeTest) {
        Add-Type -AssemblyName PresentationFramework
        [void][Windows.MessageBox]::Show($_.Exception.Message,'Legend','OK','Error')
    }
    throw
}

function Read-LegendPreferences {
    if ($SettingsPath -and (Test-Path -LiteralPath $SettingsPath -PathType Leaf)) {
        try { return (Get-Content -LiteralPath $SettingsPath -Raw | ConvertFrom-Json -ErrorAction Stop) }
        catch { Write-Warning 'Legend could not read the saved preferences. Opening the defaults.' }
    }
    return $null
}

function Write-LegendPreferences ($config) {
    $path = [IO.Path]::GetFullPath($SettingsPath)
    $folder = [IO.Path]::GetDirectoryName($path)
    [void][IO.Directory]::CreateDirectory($folder)
    $temp = Join-Path $folder ([guid]::NewGuid().ToString('N') + '.tmp')
    try {
        [IO.File]::WriteAllText($temp, ($config | ConvertTo-Json), [Text.UTF8Encoding]::new($false))
        if (![IO.File]::Exists($path)) {
            try { [IO.File]::Move($temp, $path); return }
            catch [IO.IOException] { if (![IO.File]::Exists($path)) { throw } }
        }
        [IO.File]::Replace($temp, $path, [System.Management.Automation.Language.NullString]::Value)
    } finally {
        if ([IO.File]::Exists($temp)) { [IO.File]::Delete($temp) }
    }
}

function Select-LegendValue ($requested, $preferred, $choices) {
    if ($null -ne $requested -and $choices -contains $requested) { return $requested }
    if ($choices -contains $preferred) { return $preferred }
    if (@($choices).Count -gt 0) { return @($choices)[0] }
}

function Get-LegendBuildModes ([string]$build, $byBuild, $fallback) {
    if ([string]::IsNullOrWhiteSpace($build)) { return @($fallback) }
    if ($byBuild -is [System.Collections.IDictionary] -and $byBuild.Contains($build)) {
        return @($byBuild[$build])
    }
    if ($byBuild -and $byBuild.PSObject.Properties[$build]) {
        return @($byBuild.PSObject.Properties[$build].Value)
    }
    return @($fallback)
}
function Get-LegendBuildGeneration ([string]$build) { Get-LegendBuildModes $build $caps.FrameGenerationByBuild $caps.FrameGeneration }
function Get-LegendBuildAA ([string]$build) { Get-LegendBuildModes $build $caps.AAByBuild $caps.AA }
$prefs = Read-LegendPreferences
$initialBuild = Select-LegendValue $prefs.Build 'R7' $caps.Builds
$defaultAA = if ($initialBuild -eq 'Installed') { 'Native' } else { 'DLAA' }
$savedAA = if ($prefs.Build -eq $initialBuild) { $prefs.AA }
$savedFG = if ($prefs.Build -eq $initialBuild) { $prefs.FrameGeneration }
$initial = [ordered]@{
    Build = $initialBuild
    Resolution = Select-LegendValue $prefs.Resolution '1920x1080' $caps.Resolutions
    FrameCap = Select-LegendValue $prefs.FrameCap 60 $caps.FrameCaps
    WindowMode = Select-LegendValue $prefs.WindowMode 'Auto' @('Auto','Windowed','Borderless')
    AA = Select-LegendValue $savedAA $defaultAA @(Get-LegendBuildAA $initialBuild)
    FrameGeneration = Select-LegendValue $savedFG 'Off' @(Get-LegendBuildGeneration $initialBuild)
    GameDirectory = [string]$caps.GameDirectory
}
if ($prefs.GameDirectory -and (Test-Path -LiteralPath $prefs.GameDirectory -PathType Container)) {
    $initial.GameDirectory = [string]$prefs.GameDirectory
}
Add-Type -AssemblyName PresentationFramework, PresentationCore, WindowsBase, System.Windows.Forms

function Read-LegendXaml ([string]$fileName) {
    $path = Join-Path $PSScriptRoot $fileName
    $stream = [IO.File]::OpenRead($path)
    try { return ,([Windows.Markup.XamlReader]::Load($stream)) } finally { $stream.Dispose() }
}
$window = Read-LegendXaml 'LegendWindow.xaml'
$controls = Read-LegendXaml 'LegendControls.xaml'
$window.Resources.MergedDictionaries.Add($controls)
$window.Add_SourceInitialized({
    if ([Windows.SystemParameters]::HighContrast) { return }
    try {
        if (!('DisplayGeometry' -as [type])) { Add-Type -Path (Join-Path $installDir 'DisplayGeometry.cs') }
        $hwnd = [Windows.Interop.WindowInteropHelper]::new($window).Handle
        [DisplayGeometry]::ThemeLauncherCaption($hwnd)
    } catch { Write-Verbose ('Using the system title bar. ' + $_.Exception.Message) }
})
$imagePath = Join-Path $PSScriptRoot 'Assets/coastal-drive.jpg'
if ([IO.File]::Exists($imagePath)) {
    $art = [Windows.Media.Imaging.BitmapFrame]::Create([Uri]::new($imagePath), [Windows.Media.Imaging.BitmapCreateOptions]::None, [Windows.Media.Imaging.BitmapCacheOption]::OnLoad)
    $window.FindName('HeroArt').ImageSource = $art
}

$iconPath = Join-Path $PSScriptRoot 'Legend.ico'
if ([IO.File]::Exists($iconPath)) {
    $window.Icon = [Windows.Media.Imaging.BitmapFrame]::Create([Uri]::new($iconPath))
}
$ui = @{}
foreach ($name in 'GpuLabel','ResolutionBox','CapBox','FGCap','WindowBox','AABox','FGBox','BuildBox','AAHint','FGHint','GamePath','BrowseBtn','ImportBtn','GuideBtn','RefreshBtn','UpdatesBtn','InstallOptions','Status','SaveBtn','PlayBtn','ReadyText','ReadyDot','ReadyGroup','PanelGap','RightColumn','RenderingPanel','Hero','HeroCopy','Wordmark','OptionsArea','Footer') {
    $ui[$name] = $window.FindName($name)
}
$work = [Windows.SystemParameters]::WorkArea
$window.MinWidth = [Math]::Min($window.MinWidth, $work.Width)
$window.MinHeight = [Math]::Min($window.MinHeight, $work.Height)
$window.Width = [Math]::Min($window.Width, $work.Width)
$window.Height = [Math]::Min($window.Height, $work.Height)

# Stack the two cards on smaller screens. The action bar stays in view as the page scrolls.
function Set-LegendLayout ([double]$width) {
    $narrow = $width -lt 715
    $ui.PanelGap.Width = if ($narrow) { [Windows.GridLength]::new(0) } else { [Windows.GridLength]::new(14) }
    $ui.RightColumn.Width = if ($narrow) { [Windows.GridLength]::new(0) } else { [Windows.GridLength]::new(1, [Windows.GridUnitType]::Star) }
    [Windows.Controls.Grid]::SetColumn($ui.RenderingPanel, $(if ($narrow) { 0 } else { 2 }))
    [Windows.Controls.Grid]::SetRow($ui.RenderingPanel, $(if ($narrow) { 1 } else { 0 }))
    $ui.RenderingPanel.Margin = if ($narrow) { [Windows.Thickness]::new(0,12,0,0) } else { [Windows.Thickness]::new(0) }
    $inset = if ($narrow) { 14 } else { 24 }
    $ui.OptionsArea.Margin = [Windows.Thickness]::new($inset,18,$inset,12)
    $ui.Footer.Margin = [Windows.Thickness]::new($inset,12,$inset,12)
    $ui.ReadyGroup.Visibility = if ($width -lt 475) { 'Collapsed' } else { 'Visible' }
    $ui.Hero.Height = if ($narrow) { 158 } else { 246 }
    $ui.HeroCopy.Margin = [Windows.Thickness]::new(($inset + 10),0,12,0)
    $ui.Wordmark.Width = if ($narrow) { 213 } else { 332 }
}
Set-LegendLayout $window.Width
$window.Add_SizeChanged({
    param($sender, $eventArgs)
    if ($eventArgs.WidthChanged) { Set-LegendLayout $eventArgs.NewSize.Width }
})

function Add-LegendChoices ($box, $labels, $available, $selected, $unavailable) {
    foreach ($id in @($available)) {
        if ($null -ne $id -and !$labels.Contains([string]$id)) { $labels.Add([string]$id, [string]$id) }
    }
    foreach ($id in $labels.Keys) {
        $item = [Windows.Controls.ComboBoxItem]::new()
        $item.Tag = $id
        $item.Content = $labels[$id]
        $item.IsEnabled = $available -contains $id
        if (!$item.IsEnabled) {
            $reason = & $unavailable $id
            $item.ToolTip = $reason
            [Windows.Controls.ToolTipService]::SetShowOnDisabled($item, $true)
            [Windows.Automation.AutomationProperties]::SetHelpText($item, [string]$reason)
        }
        [void]$box.Items.Add($item)
        if ($item.IsEnabled -and $id -eq $selected) { $box.SelectedItem = $item }
    }
}

$resolutionLabels = [ordered]@{'1920x1080'='1080p  (1920 x 1080)';'2560x1440'='1440p  (2560 x 1440)';'3840x2160'='4K  (3840 x 2160)'}
$capLabels = [ordered]@{'30'='30 FPS';'60'='60 FPS'}
$windowLabels = [ordered]@{Auto='Automatic';Windowed='Windowed';Borderless='Borderless'}
$aaLabels = [ordered]@{Native='Native';DLAA='NVIDIA DLAA';Quality='DLSS Quality';Balanced='DLSS Balanced';Performance='DLSS Performance';UltraPerformance='DLSS Ultra Performance'}
$fgLabels = [ordered]@{Off='Off';FSR2x='AMD FSR 2x';DLSS2x='NVIDIA DLSS 2x';DLSS3x='NVIDIA DLSS 3x';DLSS4x='NVIDIA DLSS 4x';DLSS5x='NVIDIA DLSS 5x (experimental)';DLSS6x='NVIDIA DLSS 6x (experimental)';DLSS8x='NVIDIA DLSS 8x'}
$buildLabels = [ordered]@{R7='R7';R8='R8';'R8-MFG'='R8-MFG';R9='R9 (camera fix)';R10='R10';R11='R11 (shader preload)';R12='R12 (fire and driving fixes)';R13='R13 (parallel graphics lookups)';R14='R14 (buffer updates)';R15='R15 (drawing and texture updates)';R16='R16 (driving hitch fixes)';Installed='Imported renderer'}
$missing = { 'Unavailable in this installation.' }
$aaMissing = {
    if ($ui.BuildBox.SelectedItem.Tag -eq 'Installed') { 'This mode requires matching support in the imported renderer, graphics libraries and GPU.' }
    elseif ($caps.AAReason) { [string]$caps.AAReason }
    else { 'This upscaling mode is unavailable with the detected GPU and runtime.' }
}
$fgMissing = { param($id)
    if ($ui.BuildBox.SelectedItem.Tag -eq 'Installed') { return 'This multiplier requires matching support in the imported renderer, graphics libraries and GPU.' }
    if ($id -eq 'DLSS8x') { return '8x is unavailable with this renderer and graphics runtime.' }
    if ($id -in 'DLSS5x','DLSS6x') {
        return 'Requires a compatible multi-frame generation renderer, graphics libraries and GPU.'
    }
    if ($id -eq 'FSR2x' -and $caps.FrameGenerationReasons.FSR) { return [string]$caps.FrameGenerationReasons.FSR }
    if ($caps.FrameGenerationReasons.DLSS -and $id -like 'DLSS*') { return [string]$caps.FrameGenerationReasons.DLSS }
    'The detected GPU and installed frame-generation runtime must support this multiplier.'
}
Add-LegendChoices $ui.ResolutionBox $resolutionLabels $caps.Resolutions $initial.Resolution $missing
Add-LegendChoices $ui.CapBox $capLabels $caps.FrameCaps $initial.FrameCap $missing
Add-LegendChoices $ui.WindowBox $windowLabels @('Auto','Windowed','Borderless') $initial.WindowMode $missing
Add-LegendChoices $ui.BuildBox $buildLabels $caps.Builds $initial.Build $missing
function Set-LegendAAChoices ($preferred) {
    $available = @(Get-LegendBuildAA ([string]$ui.BuildBox.SelectedItem.Tag))
    $default = if ($ui.BuildBox.SelectedItem.Tag -eq 'Installed') { 'Native' } else { 'DLAA' }
    $chosen = Select-LegendValue $preferred $default $available
    $ui.AABox.Items.Clear()
    Add-LegendChoices $ui.AABox $aaLabels $available $chosen $aaMissing
}
function Set-LegendGenerationChoices ($preferred) {
    $available = @(Get-LegendBuildGeneration ([string]$ui.BuildBox.SelectedItem.Tag))
    $chosen = Select-LegendValue $preferred 'Off' $available
    $ui.FGBox.Items.Clear()
    Add-LegendChoices $ui.FGBox $fgLabels $available $chosen $fgMissing
}
Set-LegendAAChoices $initial.AA
Set-LegendGenerationChoices $initial.FrameGeneration
$ui.GamePath.Text = $initial.GameDirectory
$ui.GpuLabel.Text = if ($caps.GPUName) { $caps.GPUName } else { 'GPU detection unavailable' }

function Update-LegendHints {
    $ui.AAHint.Text = switch ($ui.AABox.SelectedItem.Tag) {
        'Native' { if ($ui.BuildBox.SelectedItem.Tag -eq 'Installed') { 'Uses the native compatibility profile for your imported renderer.' } else { 'Renders at the selected output resolution.' } }
        'DLAA' { 'Uses NVIDIA anti-aliasing at the selected output resolution.' }
        default { 'Renders at a lower resolution and reconstructs the selected output using DLSS.' }
    }
    $selectedFG = $ui.FGBox.SelectedItem
    $generated = [bool]($selectedFG -and $selectedFG.IsEnabled -and $selectedFG.Tag -ne 'Off')
    $ui.CapBox.IsEnabled = !$generated
    $ui.CapBox.Visibility = if ($generated) { 'Collapsed' } else { 'Visible' }
    $ui.FGCap.Visibility = if ($generated) { 'Visible' } else { 'Collapsed' }
    $ui.FGHint.Text = if ($generated) { 'Output is uncapped. Game timing is set to 60 Hz.' } else { 'Displays frames rendered by the game.' }
    $currentBuild = [string]$ui.BuildBox.SelectedItem.Tag
    $currentModes = @(Get-LegendBuildGeneration $currentBuild)
    foreach ($otherBuild in 'R8-MFG','R9','R10','R11','R12','R13','R14','R15','R16','Installed') {
        if ($otherBuild -eq $currentBuild -or $caps.Builds -notcontains $otherBuild) { continue }
        $higher = @(Get-LegendBuildGeneration $otherBuild | Where-Object { $_ -in 'DLSS5x','DLSS6x' -and $_ -notin $currentModes } | ForEach-Object { $_.Substring(4) })
        if ($higher.Count) {
            $ui.FGHint.Text += ' Select ' + $buildLabels[$otherBuild] + ' to enable ' + ($higher -join ' and ') + ' on this GPU.'
            break
        }
    }
}
Update-LegendHints
$ui.AABox.Add_SelectionChanged({ Update-LegendHints })
$ui.FGBox.Add_SelectionChanged({ Update-LegendHints })
$ui.BuildBox.Add_SelectionChanged({
    if ($ui.BuildBox.SelectedItem.Tag -eq 'Installed') {
        Set-LegendAAChoices 'Native'
        Set-LegendGenerationChoices 'Off'
    } else {
        Set-LegendAAChoices $ui.AABox.SelectedItem.Tag
        Set-LegendGenerationChoices $ui.FGBox.SelectedItem.Tag
    }
    Update-LegendHints
})

function Show-LegendStatus ([string]$message, [bool]$errorState) {
    $ui.Status.Foreground = if ($errorState) { '#FFB0A4' } else { '#B6DDC7' }
    $ui.Status.Text = $message
    $ui.Status.Visibility = 'Visible'
    $ui.Status.BringIntoView()
}

function Update-LegendReadiness {
    $script:canPlay = [bool]($caps.Ready -and $ui.BuildBox.SelectedItem -and $ui.ResolutionBox.SelectedItem -and
        $ui.CapBox.SelectedItem -and $ui.AABox.SelectedItem -and $ui.FGBox.SelectedItem)
    if (!$canPlay) {
        $reason = if (!@($caps.Builds).Count) { 'Choose Import renderer to select your compatible local executable.' }
        elseif ($caps.Reason) { [string]$caps.Reason } else { 'A compatible GPU and installed renderer are required to play.' }
        Show-LegendStatus $reason $true
        $ui.InstallOptions.IsExpanded = $true
    }
    $ui.PlayBtn.IsEnabled = $canPlay -and !$state.Session
    $ui.SaveBtn.IsEnabled = $canPlay
    $ui.ReadyText.Text = if ($state.Session) { 'Game running' } elseif ($canPlay) { 'Renderer ready' } else { 'Setup required' }
    $ui.ReadyDot.Fill = if ($canPlay) { '#A5CDB4' } else { '#FFB18C' }
}
$state = @{Session = $null; LastStatus = ''; AutoPlayPending = [bool]$Play}
Update-LegendReadiness
function Update-LegendInstallation ([string]$preferred, [switch]$Imported) {
    $previousBuild = $ui.BuildBox.SelectedItem.Tag
    $requestedAA = $ui.AABox.SelectedItem.Tag
    $requestedFG = $ui.FGBox.SelectedItem.Tag
    $script:caps = Get-LegendCapabilities -Root $Root
    $chosen = Select-LegendValue $preferred $null $caps.Builds
    $ui.BuildBox.Items.Clear()
    Add-LegendChoices $ui.BuildBox $buildLabels $caps.Builds $chosen $missing
    if ($chosen -eq 'Installed' -and ($Imported -or $chosen -ne $previousBuild)) {
        Set-LegendAAChoices 'Native'
        Set-LegendGenerationChoices 'Off'
    } else {
        Set-LegendAAChoices $requestedAA
        Set-LegendGenerationChoices $requestedFG
    }
    $ui.GpuLabel.Text = if ($caps.GPUName) { $caps.GPUName } else { 'GPU detection unavailable' }
    Update-LegendHints
    Update-LegendReadiness
}
$installDir = $PSScriptRoot
function Import-LegendExecutable ([string]$rendererFile) {
    $importer = Join-Path $installDir 'Import-LegendRenderer.ps1'
    $registered = & $importer -Root $Root -ExecutablePath $rendererFile
    Update-LegendInstallation ([string]$registered.Build) -Imported
    if ($canPlay) { Show-LegendStatus ('Renderer ready. Selected ' + $ui.BuildBox.SelectedItem.Content + '.') $false }
}
$ui.ImportBtn.Add_Click({
    $picker = [Microsoft.Win32.OpenFileDialog]::new()
    $picker.Title = 'Import your installed renderer'
    $picker.Filter = 'Compatible renderer (victory.exe)|victory.exe'
    $picker.CheckFileExists = $true
    if ($picker.ShowDialog($window) -ne $true) { return }
    try { Import-LegendExecutable $picker.FileName } catch { Show-LegendStatus $_.Exception.Message $true }
})
$ui.RefreshBtn.Add_Click({
    try {
        Update-LegendInstallation ([string]$ui.BuildBox.SelectedItem.Tag)
        if ($canPlay) { Show-LegendStatus 'Installed renderers and GPU options refreshed.' $false }
    } catch { Show-LegendStatus $_.Exception.Message $true }
})
$ui.GuideBtn.Add_Click({
    try {
        $guide = Join-Path (Split-Path -Parent $installDir) 'README.md'
        if (![IO.File]::Exists($guide)) { throw 'The setup guide is missing. Extract README.md next to Legend.exe.' }
        Start-Process -FilePath (Join-Path ([Environment]::SystemDirectory) 'notepad.exe') -ArgumentList ('"' + $guide + '"') -WindowStyle Normal
    } catch { Show-LegendStatus $_.Exception.Message $true }
})
$ui.BrowseBtn.Add_Click({
    $picker = [Windows.Forms.FolderBrowserDialog]::new()
    try {
        $picker.Description = 'Select the folder containing the game files.'
        $picker.ShowNewFolderButton = $false
        if ([IO.Directory]::Exists($ui.GamePath.Text)) { $picker.SelectedPath = $ui.GamePath.Text }
        if ($picker.ShowDialog() -eq [Windows.Forms.DialogResult]::OK) { $ui.GamePath.Text = $picker.SelectedPath }
    } finally { $picker.Dispose() }
})

$monitor = [Windows.Threading.DispatcherTimer]::new()
$monitor.Interval = [TimeSpan]::FromSeconds(3)
$monitor.Add_Tick({
    if (!$state.Session) { return }
    try {
        $status = Get-LegendSessionStatus -Session $state.Session
        if ($status.Message -and $status.Message -ne $state.LastStatus) {
            Show-LegendStatus $status.Message ($status.State -eq 'Warning')
            $state.LastStatus = $status.Message
        }
        if ($status.State -eq 'Exited') {
            $monitor.Stop()
            $state.Session = $null
            Update-LegendReadiness
            $window.WindowState = 'Normal'
        }
    } catch {
        Show-LegendStatus $_.Exception.Message $true
    }
})
$update = @{ Client = $null; Task = $null; CanOpen = $false }
$updateTimer = [Windows.Threading.DispatcherTimer]::new()
$updateTimer.Interval = [TimeSpan]::FromMilliseconds(250)
function Clear-LegendUpdate {
    $updateTimer.Stop()
    if ($update.Client) { $update.Client.Dispose() }
    $update.Client = $null
    $update.Task = $null
    $ui.UpdatesBtn.IsEnabled = $true
}
$ui.UpdatesBtn.Add_Click({
    try {
        if ($update.CanOpen) {
            Start-Process 'https://github.com/yuniskh/legend-launcher/releases/latest'
            return
        }
        $update.Client = New-LegendReleaseClient
        $update.Task = $update.Client.GetStringAsync('https://api.github.com/repos/yuniskh/legend-launcher/releases/latest')
        $ui.UpdatesBtn.IsEnabled = $false
        Show-LegendStatus 'Checking GitHub for a Legend update...' $false
        $updateTimer.Start()
    } catch {
        Clear-LegendUpdate
        Show-LegendStatus 'Could not check GitHub. Try again when connected.' $true
    }
})
$updateTimer.Add_Tick({
    if (!$update.Task -or !$update.Task.IsCompleted) { return }
    try {
        $release = $update.Task.GetAwaiter().GetResult() | ConvertFrom-Json
        $version = Get-LegendReleaseVersion $release
        $installed = [Version]([IO.File]::ReadAllText((Join-Path $installDir 'VERSION')).Trim())
        if ($version -gt $installed) {
            $update.CanOpen = $true
            $ui.UpdatesBtn.Content = 'View release'
            Show-LegendStatus "Legend $version is available. Choose View release to download it." $false
        } else {
            Show-LegendStatus "Legend $installed is up to date." $false
        }
    } catch {
        Show-LegendStatus 'Could not read a stable Legend release from GitHub. Try again later.' $true
    } finally { Clear-LegendUpdate }
})
$window.Add_Closed({ $monitor.Stop(); Clear-LegendUpdate })
function Submit-LegendConfiguration ([bool]$launchNow) {
    $ui.PlayBtn.IsEnabled = $false
    $ui.SaveBtn.IsEnabled = $false
    $window.Cursor = [Windows.Input.Cursors]::Wait
    try {
        $config = [ordered]@{
            Build = [string]$ui.BuildBox.SelectedItem.Tag
            Resolution = [string]$ui.ResolutionBox.SelectedItem.Tag
            FrameCap = [int]$ui.CapBox.SelectedItem.Tag
            WindowMode = [string]$ui.WindowBox.SelectedItem.Tag
            AA = [string]$ui.AABox.SelectedItem.Tag
            FrameGeneration = [string]$ui.FGBox.SelectedItem.Tag
            GameDirectory = $ui.GamePath.Text.Trim()
        }
        if ($launchNow) {
            Show-LegendStatus 'Checking settings and starting the game...' $false
            [void]$window.Dispatcher.Invoke([Windows.Threading.DispatcherPriority]::Render,[Action]{})
            $state.Session = Invoke-LegendProfile -Root $Root @config
            $state.LastStatus = ''
            $monitor.Start()
            Write-LegendPreferences $config
            Show-LegendStatus 'Game started.' $false
            $window.WindowState = 'Minimized'
        } else {
            $null = Invoke-LegendProfile -Root $Root @config -CheckSettings
            Write-LegendPreferences $config
            Show-LegendStatus 'Settings saved on this PC.' $false
        }
    } catch { Show-LegendStatus $_.Exception.Message $true }
    finally {
        $window.ClearValue([Windows.FrameworkElement]::CursorProperty)
        Update-LegendReadiness
    }
}
$ui.PlayBtn.Add_Click({ Submit-LegendConfiguration $true })
$ui.SaveBtn.Add_Click({ Submit-LegendConfiguration $false })
$window.Add_ContentRendered({
    if (!$state.AutoPlayPending) { return }
    $state.AutoPlayPending = $false
    if ($ui.PlayBtn.IsEnabled) { Submit-LegendConfiguration $true }
})

if ($SmokeTest) {
    $layout = $window.Content
    $layout.Measure([Windows.Size]::new($window.Width,$window.Height))
    $layout.Arrange([Windows.Rect]::new(0,0,$window.Width,$window.Height))
    $layout.UpdateLayout()
    foreach ($id in @('ResolutionBox','CapBox','WindowBox','BuildBox','AABox','FGBox')) {
        $box = $ui[$id]
        if ($box.Items.Count -eq 0 -or ($canPlay -and !$box.SelectedItem.IsEnabled)) { throw "Invalid choices for $id." }
    }
    if ($ui.PlayBtn.ActualWidth -lt 65 -or $ui.PlayBtn.ActualHeight -lt 25) { throw 'Play control failed its layout check.' }
    $usingFG = [bool]($ui.FGBox.SelectedItem -and $ui.FGBox.SelectedItem.Tag -ne 'Off')
    if ($ui.CapBox.IsEnabled -eq $usingFG -or ($ui.FGCap.Visibility -eq 'Visible') -ne $usingFG) {
        throw 'The output limit control does not match the selected frame generation mode.'
    }
    [PSCustomObject]@{
        Gpu = $ui.GpuLabel.Text; PlayEnabled = $canPlay; Build = $initial.Build
        Resolution = $initial.Resolution; AA = $initial.AA; RequestedFrameCap = $initial.FrameCap
        FrameCap = if ($usingFG) { 60 } else { $initial.FrameCap }
        PresentCap = if ($usingFG) { 0 } else { $initial.FrameCap }
        FrameGeneration = $initial.FrameGeneration
        EnabledGeneration = @($ui.FGBox.Items | Where-Object IsEnabled | ForEach-Object Tag)
    }
    return
}

[void]$window.ShowDialog()
