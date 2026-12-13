#requires -Version 5.1
# Tests the exact released assembly. Never invokes Process.Start or modifies Windows.
[CmdletBinding()]
param([Parameter(Mandatory)][Reflection.Assembly]$Assembly,
      [Parameter(Mandatory)][string]$TestRoot, [switch]$Online)
$ErrorActionPreference='Stop'
$vc=$Assembly.GetType('VisualCpp',$true)
$need=$Assembly.GetType('VisualCpp+Need',$true)
$flags=[Reflection.BindingFlags]'Static,NonPublic'
$base=Join-Path $TestRoot ('vc-check-'+[Guid]::NewGuid().ToString('N'))
$local=Join-Path $base 'app'
$system=Join-Path $base 'system'
foreach($path in $local,$system){[void][IO.Directory]::CreateDirectory($path)}
function Invoke-LegendVC([string]$Method,[object[]]$Values) {
    $vc.GetMethod($Method,$flags).Invoke($null,$Values)
}
function Assert-LegendVC([bool]$Ok,[string]$Message) {
    if(!$Ok){throw "Prerequisite check failed - $Message"}
    Write-Output "PASS $Message"
}
function Get-LegendNeed([string]$Name) { [Enum]::Parse($need,$Name) }
function Get-LegendDecision($Version) {
    Invoke-LegendVC Inspect @([string]$local,[string]$system,$Version)
}
function Test-LegendBlocked([string]$Method,[object[]]$Values,[string]$Pattern) {
    try { $null=Invoke-LegendVC $Method $Values } catch {
        return $_.Exception.GetBaseException().Message -match $Pattern
    }
    return $false
}
$ready=Get-LegendNeed Ready
$install=Get-LegendNeed Install
$repair=Get-LegendNeed Repair
$version=$vc.GetField('Package',$flags).GetValue($null)
Assert-LegendVC ((Get-LegendDecision $null) -eq $install) 'first use with no C++ libraries'
Assert-LegendVC ((Get-LegendDecision ([version]'14.20.0.0')) -eq $install) 'older registered package without libraries'
Assert-LegendVC ((Get-LegendDecision $version) -eq $repair) 'repair registered version missing files'
Assert-LegendVC ((Get-LegendDecision ([version]'14.99.0.0')).ToString() -eq 'NewerBroken') 'never downgrade a newer runtime'
$badFile=Join-Path $local 'msvcp140.dll'
[IO.File]::WriteAllText($badFile,'Invalid dependency marker')
Assert-LegendVC ((Get-LegendDecision $null).ToString() -eq 'LocalConflict') 'damaged app-local dependency cannot be fixed with a system install'
Assert-LegendVC (Test-LegendBlocked VerifyPackage @([string]$badFile) 'SHA-256') 'reject changed download'
Assert-LegendVC (Test-LegendBlocked VerifyMicrosoft @([string]$Assembly.Location) 'signature') 'reject unsigned file'
Assert-LegendVC ((Invoke-LegendVC Arguments @($install)) -ceq '/install /passive /norestart' -and
    (Invoke-LegendVC Arguments @($repair)) -ceq '/repair /passive /norestart') 'installer arguments never request a restart'
Invoke-LegendVC CheckResult @(0,$ready)
Invoke-LegendVC CheckResult @(1638,$ready)
foreach($code in 0,1638,-2147023258){
    Assert-LegendVC (Test-LegendBlocked CheckResult @($code,$install) 'missing or damaged') "recheck files after setup result $code"
}
foreach($code in 3010,1641,1602,1223,1603){
    $pattern=if($code -in 3010,1641){'restart'}elseif($code -in 1602,1223){'canceled'}else{'failed'}
    Assert-LegendVC (Test-LegendBlocked CheckResult @($code,$ready) $pattern) "handle setup result $code"
}
# Calling Setup when already healthy must not even try to download a file.
$setup=$vc.GetMethod('Setup',$flags)
$probeType=$setup.GetParameters()[1].ParameterType
$runType=$setup.GetParameters()[2].ParameterType
$probe=[System.Management.Automation.LanguagePrimitives]::ConvertTo({$ready},$probeType)
$deny=[System.Management.Automation.LanguagePrimitives]::ConvertTo({throw 'Unexpected installer call'},$runType)
$setup.Invoke($null,@([string]$base,$probe,$deny))
Assert-LegendVC (!(Get-ChildItem -LiteralPath $base -Filter 'vc-*')) 'healthy machine skips the download and installer'
if(!$Online){return}
# Download and authenticate the real pinned package, replacing only the
# final process invocation with a recorder. No registry values are changed.
foreach($state in $install,$repair){
    $record=@{Calls=0;Decision=$state;File=''}
    $probe=[System.Management.Automation.LanguagePrimitives]::ConvertTo({$record.Decision},$probeType)
    $stub=[System.Management.Automation.LanguagePrimitives]::ConvertTo({
        param([Diagnostics.ProcessStartInfo]$Info)
        if($Info.Arguments -cne (Invoke-LegendVC Arguments @($state)) -or
           $Info.FileName -cne (Join-Path $Info.WorkingDirectory 'VC_redist.x64.exe') -or
           !(Test-Path -LiteralPath $Info.FileName -PathType Leaf)){throw 'Incorrect setup command'}
        $record.Calls++
        $record.File=$Info.FileName
        $record.Decision=$ready
        return 0
    },$runType)
    $setup.Invoke($null,@([string]$base,$probe,$stub))
    Assert-LegendVC ($record.Calls -eq 1 -and !(Test-Path -LiteralPath $record.File)) "signed Microsoft download, simulated $state and cleanup"
}
