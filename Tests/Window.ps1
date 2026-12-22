# Windows PowerShell hosts WPF on the same framework used by the desktop application.
param([Parameter(Mandatory=$true)][string]$Folder)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationFramework,PresentationCore,WindowsBase
[void][Reflection.Assembly]::LoadFrom((Join-Path $Folder 'Legends Launcher.exe'))
$script:passes=0
function Assert-View($value,$note) {
    if (!$value) {throw "Check failed: $note"}
    $script:passes++
}
function Press($button) {
    $button.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
}
function Render-View($window,[int]$width,[int]$height) {
    $grid=$window.Content
    $grid.Measure([Windows.Size]::new($width,$height))
    $grid.Arrange([Windows.Rect]::new(0,0,$width,$height))
    $grid.UpdateLayout()
    $image=[Windows.Media.Imaging.RenderTargetBitmap]::new($width,$height,96,96,[Windows.Media.PixelFormats]::Pbgra32)
    $image.Render($grid)
    Assert-View ($window.FindName('Hero').ActualHeight -ge 180) 'hero fits'
    Assert-View ($window.FindName('Start').ActualWidth -ge 100) 'primary button visible'
}
$file=Join-Path $Folder 'test-library.json'
$empty=New-Object Legend.Shell $file
$ui=$empty.View
Render-View $ui 900 560
Assert-View ($ui.FindName('Titles').Children.Count -eq 0) 'empty library'
Assert-View ($ui.FindName('Check').Visibility -eq 'Collapsed') 'no file check until configured'
Assert-View (!(Test-Path -LiteralPath $file)) 'viewing a library never creates it'
$ui.Close()
$ini=Join-Path $Folder 'sample.ini'
[IO.File]::WriteAllText($ini,"[Video]"+[Environment]::NewLine+"lighting=on  ; preserve"+[Environment]::NewLine+"shadows=False"+[Environment]::NewLine+"key=ignore"+[Environment]::NewLine,[Text.UTF8Encoding]::new($true))
$original=[IO.File]::ReadAllBytes($ini)
$s=[Legend.Option]::Discover($ini)
Assert-View ($s.Count -eq 2 -and $s[0].Read() -ceq 'on' -and $s[1].Read() -ceq 'False') 'boolean discovery'
$probe=New-Object Legend.Entry
$probe.Program=Join-Path $Folder 'CoreTests.exe'
$probe.Name='Harmless process probe'
$probe.Arguments='--probe "argument with spaces"'
$step=$probe.Plan()
$step.RedirectStandardOutput=$true
$step.CreateNoWindow=$true
$child=[Diagnostics.Process]::Start($step)
try {
    $output=$child.StandardOutput.ReadToEnd().Trim()
    if(!$child.WaitForExit(10000)){throw 'Probe timed out.'}
    Assert-View ($child.ExitCode -eq 0 -and $output -ceq ($Folder+'|argument with spaces')) 'direct launch, working folder and arguments'
} finally { $child.Dispose() }
$lib=New-Object Legend.Library
$sample=New-Object Legend.Entry
$sample.Name='Test profile'
$sample.Program=Join-Path $Folder 'CoreTests.exe'
$sample.Options=$s
$second=New-Object Legend.Entry
$second.Name='Separate profile'
$second.Program=$sample.Program
$lib.Items.Add($sample)
$lib.Items.Add($second)
$lib.Favorite=$sample.Id
[Legend.Storage]::Save($file,$lib)
$shell=New-Object Legend.Shell $file
$w=$shell.View
Render-View $w 1120 700
Assert-View ($w.FindName('Heading').Text -ceq $sample.Name) 'preferred entry selected'
Assert-View ($w.FindName('Start').IsEnabled) 'launch available'
$selector=$w.FindName('Details').Children[0].Children[0].Children[1]
$selector.SelectedIndex=0
Assert-View ($w.FindName('Save').IsEnabled -and !$w.FindName('Start').IsEnabled) 'save before launch'
$selector.SelectedIndex=1
Assert-View (!$w.FindName('Save').IsEnabled -and $w.FindName('Start').IsEnabled) 'undo change'
Press $w.FindName('Edit')
Assert-View ($w.FindName('Overlay').Visibility -eq 'Visible' -and !$w.FindName('Workspace').IsEnabled) 'edit dialog'
Render-View $w 874 540
$save=$w.FindName('Confirm')
$top=$save.TranslatePoint([Windows.Point]::new(0,0),$w.Content).Y
Assert-View ($save.ActualHeight -gt 25 -and $top -gt 0 -and ($top+$save.ActualHeight) -le 540) 'dialog actions visible on small windows'
Press $w.FindName('Unlink')
Press $w.FindName('Cancel')
Assert-View ($w.FindName('Workspace').IsEnabled -and $w.FindName('Save').Visibility -eq 'Visible') 'cancel unlink'
Press $w.FindName('Titles').Children[1]
Assert-View ($w.FindName('Heading').Text -ceq $second.Name) 'profile switching'
Press $w.FindName('Pin')
Assert-View (([Legend.Storage]::Load($file)).Favorite -eq $second.Id) 'remember favorite'
Press $w.FindName('Edit')
$w.FindName('ProfileName').Text='Renamed'
Press $w.FindName('Confirm')
Assert-View (([Legend.Storage]::Load($file)).Items[1].Name -ceq 'Renamed') 'rename'
Assert-View ([Convert]::ToBase64String([IO.File]::ReadAllBytes($ini)) -ceq [Convert]::ToBase64String($original)) 'preview left INI intact'
$w.Close()
[Legend.Storage]::Apply($sample,[string[]]@('on','False'),[string[]]@('off','True'))
Assert-View ($s[0].Read() -ceq 'off' -and $s[1].Read() -ceq 'True') 'linked switches persist'
Assert-View ([IO.File]::ReadAllBytes($ini)[0] -eq 239 -and [IO.File]::ReadAllText($ini).Contains('off  ; preserve')) 'BOM and comments'
"Passed $script:passes window and settings assertions."
