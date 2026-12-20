$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
$target = Join-Path $PSScriptRoot 'Share'
[void][IO.Directory]::CreateDirectory($target)
$fx='C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
$wpf=Join-Path $fx 'WPF'
$refs=@('System.dll','System.Core.dll','System.Windows.Forms.dll','System.IO.Compression.dll','System.Xaml.dll','System.Xml.dll','WindowsBase.dll','PresentationFramework.dll','PresentationCore.dll')
$cargs=@('/nologo','/target:winexe','/platform:x64','/optimize+','/debug-','/utf8output','/codepage:65001','/warn:4','/win32icon:legends.ico','/win32manifest:launcher.manifest','/out:Share\Legends Launcher.exe')
foreach($ref in $refs){
 $refPath=Join-Path $fx $ref
 if(![IO.File]::Exists($refPath)){$refPath=Join-Path $wpf $ref}
 $cargs+='/reference:'+$refPath
}
$cargs+=@('/resource:choices.tsv,choices.tsv','/resource:Launcher.xaml,launcher.xaml','/resource:harbor.png,cover.png','Bootstrap.cs','Config.cs','LauncherScreen.cs','Vodka.cs')
$cargs+='ShaderProfile.cs'
$cargs+='VisualCpp.cs'
$cargs+=@('FasterMP.cs','/resource:faster.tsv,faster.tsv')
$cargs+='/resource:larp-choices.tsv,larp-choices.tsv'
$cargs+=@('Installer.cs','/resource:packages.tsv,packages.tsv','/reference:System.IO.Compression.FileSystem.dll')
& (Join-Path $fx 'csc.exe') @cargs
if($LASTEXITCODE -ne 0){throw 'Launcher compilation failed'}
Get-FileHash -LiteralPath (Join-Path $target 'Legends Launcher.exe')
