param([string]$Cache,[string]$PreviousExe)
$ErrorActionPreference='Stop'
$base=Join-Path ([IO.Path]::GetTempPath()) ('Legend-'+[guid]::NewGuid().ToString('N').Substring(0,16))
$homePath=Join-Path $base 'Profile'
$testGame=Join-Path $base 'Test title'
$testVodka=Join-Path $base 'VODKA'
$testLarp=Join-Path $base 'Larp'
foreach($p in $homePath,$testGame,$testVodka,$testLarp){[void][IO.Directory]::CreateDirectory($p)}
[IO.File]::WriteAllText((Join-Path $testGame 'game_scarlett_master.exe'),'Unit-test marker. Not a program.')
Add-Type -AssemblyName PresentationFramework,PresentationCore,WindowsBase
$asm=[Reflection.Assembly]::LoadFile((Join-Path $PSScriptRoot 'Share\Legends Launcher.exe'))
$fi=[Reflection.BindingFlags]'Public,NonPublic,Instance'
$ct=$asm.GetType('LauncherConfig')
function Confirm-Legends($value,$label){if(!$value){throw "Failed $label"};Write-Output "PASS $label"}
function New-LegendsConfig([bool]$vodka,$path=$null){
 if($null -ne $path){$path=[string]$path}
 $ct.GetConstructors($fi)[0].Invoke([object[]]@([string]$homePath,$path,$vodka))
}
function Get-LegendsField($item,$name){$item.GetType().GetField($name,$fi).GetValue($item)}
function Invoke-LegendsMethod($item,[string]$name,[object[]]$arguments=@()){$item.GetType().GetMethod($name,$fi).Invoke($item,$arguments)}
function Set-LegendsField($cfg,$name,$value){
 $vals=Invoke-LegendsMethod $cfg Load
 $dict=New-Object 'System.Collections.Generic.Dictionary[string,string]'
 $dict.Add($name,$value)
 $null=Invoke-LegendsMethod $cfg Save @($dict.PSObject.BaseObject,$vals.PSObject.BaseObject)
}
$new=New-LegendsConfig $true
Confirm-Legends (!(Invoke-LegendsMethod $new get_RuntimePresent)) 'clean first run'
$app=New-Object Windows.Application
$ui=$asm.GetType('LauncherScreen').GetConstructors($fi)[0].Invoke([object[]]@($new.PSObject.BaseObject))
$window=Get-LegendsField $ui Window
function Click-LegendsButton([string]$name){
 $button=$window.FindName($name)
 $button.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent,$button))
}
Confirm-Legends ($window.FindName('PlayLabel').Text -eq 'Install VODKA') 'default to VODKA'
Click-LegendsButton LarpButton
Confirm-Legends ($window.FindName('PlayLabel').Text -eq 'Install LARP City') 'empty LARP route'
Click-LegendsButton VodkaButton
$install=$asm.GetType('RuntimeSetup').GetMethod('Install',[Reflection.BindingFlags]'Static,NonPublic')
$sourceCache=if($Cache){(Resolve-Path -LiteralPath $Cache).ProviderPath}else{$null}
$previous=$null
if($PreviousExe){
 # Use only a verified binary and synthetic data. Never read a player's profile.
 $priorHash=(Get-FileHash -LiteralPath $PreviousExe -Algorithm SHA256).Hash
 switch($priorHash){
  '185F9C0A669D08FD0C0A15D0C1CEE5BC3661D1EEAE5AAADB870FB01C43A14185' { $priorVersion='0.7.7';$selector='runtime-0.7.7.txt' }
  'A9E9DE63B5BA54604B1FAD86ADB5F776DAC4CED64834AC7D458F73F0EDE126BE' { $priorVersion='0.7.6';$selector='runtime-0.7.6.txt' }
  '515E2AF1BBC04FD883DA3E09D1CADDBEEA08D98D00512F2847443D778A55262D' { $priorVersion='0.7.5';$selector='runtime-0.7.5.txt' }
  'B5D150E3F97633A6B64A05BA97E9824BAB82CC91BC17BD7743F9A9AC42DFCDCB' { $priorVersion='0.7.3';$selector='runtime-0.7.3.txt' }
  'BEEED5C182CEB16B501BD7661A7FD0D35A83AB5BC13F46F888CE18E9DFB32D6F' { $priorVersion='0.7.1';$selector='runtime-0.7.1.txt' }
  'F2B06D8BCC588EC130666E1B19244B726EBD2D172A4820AAA7F4288450E1C41D' { $priorVersion='0.7.0';$selector='runtime.txt' }
  default { throw 'Expected a verified 0.7.7, 0.7.6, 0.7.5, 0.7.3, 0.7.1 or 0.7.0 fixture.' }
 }
 $legacy=Join-Path $base ('Custom setup '+$priorVersion)
 $legacyData=Join-Path $legacy 'data'
 $story=Join-Path $legacyData '7952987A\saves\sample\slot'
 [void][IO.Directory]::CreateDirectory((Split-Path -Parent $story))
 [IO.File]::Copy((Resolve-Path -LiteralPath $PreviousExe).ProviderPath,(Join-Path $legacy 'vodka.exe'))
 [IO.File]::WriteAllText((Join-Path $homePath $selector),$legacy)
 [IO.File]::WriteAllText((Join-Path $legacyData '7952987A\settings.ini'),"[picture]`r`nresolution = 1920x1080`r`n")
 [IO.File]::WriteAllText((Join-Path $legacyData 'bindings.ini'),'fixture')
 [IO.File]::WriteAllText($story,'synthetic progress')
 [IO.File]::WriteAllText(($story+'.dll'),'not a library')
 $previous=$ct.GetMethod('PreviousVodka',[Reflection.BindingFlags]'Static,NonPublic').Invoke($null,@($homePath.PSObject.BaseObject))
 Confirm-Legends ($previous -eq $legacy -and !(Invoke-LegendsMethod (New-LegendsConfig $true) get_RuntimePresent)) 'detect previous install without selecting it'
}
$testVodka=$install.Invoke($null,[object[]]@($homePath.PSObject.BaseObject,$true,$null,[Threading.CancellationToken]::None,$sourceCache,$previous))
$testLarp=$install.Invoke($null,[object[]]@($homePath.PSObject.BaseObject,$false,$null,[Threading.CancellationToken]::None,$sourceCache,$null))
Confirm-Legends ((Split-Path -Leaf $testVodka) -eq 'VODKA-0.8.1') 'new VODKA version directory'
$probe=New-LegendsConfig $true $testVodka
$warpDll=Join-Path $testVodka 'dlss\nvngx_latewarp.dll'
Confirm-Legends ((Get-FileHash -LiteralPath $warpDll -Algorithm SHA256).Hash -ceq '4CD075C1602458F731480DB39C8C84965FB15C36E77C5ECC3304A6C199A893D2') 'verified NVIDIA Frame Warp library'
$pack=Join-Path $testVodka 'shader-replace'
$sidecars=@(Get-ChildItem -LiteralPath $pack -File | Where-Object {$_.Extension -in '.cbvs','.srvs','.tsrvs','.tuavs'})
Confirm-Legends ($sidecars.Count -eq 16) 'all promoted shader binding files installed'
$newShader=Join-Path $pack '02737aba304c298a.compute.dxil'
Confirm-Legends ((Test-Path -LiteralPath $newShader) -and @(Get-ChildItem -LiteralPath $pack -Recurse -File).Count -eq 183) 'all 183 shaders and bindings present'
$shaderBytes=[IO.File]::ReadAllBytes($newShader)
try{
 [IO.File]::Delete($newShader)
 $blocked=$false
 try{Invoke-LegendsMethod $probe VerifyBase}catch{$blocked=$_.Exception.GetBaseException().Message.Contains('shader pack')}
 Confirm-Legends $blocked 'reject a shader pack missing an updated compute shader'
}finally{[IO.File]::WriteAllBytes($newShader,$shaderBytes)}
$mutated=[byte[]]$shaderBytes.Clone()
$mutated[0]=$mutated[0] -bxor 1
try{
 [IO.File]::WriteAllBytes($newShader,$mutated)
 $blocked=$false
 try{Invoke-LegendsMethod $probe VerifyBase}catch{$blocked=$_.Exception.GetBaseException().Message.Contains('shader pack')}
 Confirm-Legends $blocked 'reject a changed compute shader even with matching file count and size'
}finally{[IO.File]::WriteAllBytes($newShader,$shaderBytes)}
$sample=$sidecars[0].FullName
$bytes=[IO.File]::ReadAllBytes($sample)
foreach($case in 'missing','changed'){
 try{
  if($case -eq 'missing'){[IO.File]::Delete($sample)}else{[IO.File]::AppendAllText($sample,'changed')}
  $blocked=$false
  try{Invoke-LegendsMethod $probe VerifyBase}catch{$blocked=$_.Exception.GetBaseException().Message.Contains('shader pack')}
  Confirm-Legends $blocked "reject $case shader sidecar"
 }finally{[IO.File]::WriteAllBytes($sample,$bytes)}
}
Invoke-LegendsMethod $probe VerifyBase
if($previous){
 $newStory=Join-Path $testVodka 'data\7952987A\saves\sample\slot'
 Confirm-Legends ([IO.File]::ReadAllText($newStory) -eq 'synthetic progress' -and !(Test-Path -LiteralPath ($newStory+'.dll'))) 'import save and exclude other binaries'
 Confirm-Legends ([IO.File]::ReadAllText((Join-Path $testVodka 'data\bindings.ini')) -eq 'fixture') 'preserve bindings'
 Confirm-Legends ([IO.File]::ReadAllText((Join-Path $testVodka 'data\7952987A\settings.ini')) -match '1920x1080') 'preserve picture settings'
 [IO.File]::WriteAllText($newStory,'new progress')
 Invoke-LegendsMethod (New-LegendsConfig $true $testVodka) RememberRuntime
 Confirm-Legends ([IO.File]::ReadAllText($story) -eq 'synthetic progress' -and [IO.File]::ReadAllText((Join-Path $homePath $selector)) -eq $legacy) 'independent progress and rollback selector'
}
$lb=Join-Path $testLarp 'bin'
$refused=$false
try{$null=$install.Invoke($null,[object[]]@($homePath.PSObject.BaseObject,$false,$null,[Threading.CancellationToken]::None,$sourceCache,$null))}catch{$refused=$_.Exception.GetBaseException().Message.Contains('preserved')}
Confirm-Legends $refused 'existing install protected'
Confirm-Legends (!(Get-ChildItem -LiteralPath $homePath -File -Recurse|Where-Object Extension -in '.cmd','.bat','.ps1')) 'no installer scripts staged'
Invoke-LegendsMethod $new SetGameFolder @([string]$testGame)
foreach($v in $true,$false){
 $dir=if($v){$testVodka}else{$testLarp}
 $exe=if($v){Join-Path $testVodka 'vodka.exe'}else{Join-Path $lb 'larp.exe'}
 Invoke-LegendsMethod $ui SelectRuntime @($v,[string]$dir)
 $config=New-LegendsConfig $v
 Confirm-Legends ((Get-LegendsField $config Root) -eq $dir) 'remember independent path'
 Invoke-LegendsMethod $ui SmokeCheck
 Confirm-Legends ((Test-Path -LiteralPath (Join-Path $dir 'data\7952987A\settings.ini')) -and (Test-Path -LiteralPath (Join-Path $dir 'cache'))) 'fresh settings and cache'
 Invoke-LegendsMethod $config ValidateGame
 $plan=Invoke-LegendsMethod $config LaunchCommand
 Confirm-Legends ($plan.FileName -eq $exe -and $plan.WorkingDirectory -eq $dir -and !$plan.UseShellExecute -and $plan.EnvironmentVariables['LARP_SESSION_WATCH'] -eq '0' -and $plan.EnvironmentVariables['LARP_DATA_DIR'] -eq (Join-Path $dir 'data') -and $plan.Arguments.Contains('"'+(Join-Path $testGame 'game_scarlett_master.exe')+'"')) 'direct command routing only'
 $schema=Get-LegendsField $config ByKey
 foreach($key in $schema.Keys){$op=$schema[$key];foreach($value in (Get-LegendsField $op Choices)){if((Invoke-LegendsMethod $op Normalize @($value)) -ne $value){throw $key}}}
 Confirm-Legends ($schema.Count -gt 110) "all choices for $($schema.Count) settings"
 Confirm-Legends ($schema.ContainsKey('frame_warp_reach') -eq $v -and $schema.ContainsKey('rain_fix') -eq $v) 'VODKA-only picture controls'
 if($v){
  $calibration=@{frame_rate='120';panel_scale='125%';hdr_peak_brightness='2500';hdr_brightness='55';hdr_black_level='45';hdr_paper_white='180';perf_alerts='always'}
  $calibration['left_stick_sensitivity']='90%'
  $calibration['right_stick_sensitivity']='175%'
  $calibration['left_stick_curve']='linear'
  $calibration['right_stick_curve']='quadratic'
  $baseline=Invoke-LegendsMethod $config Load
  foreach($key in $calibration.Keys){
   Confirm-Legends ($baseline[$key] -eq 'default') "leave $key at runtime default"
   Set-LegendsField $config $key $calibration[$key]
  }
  $updated=Invoke-LegendsMethod $config Load
  foreach($key in $calibration.Keys){
   Confirm-Legends ($updated[$key] -eq $calibration[$key]) "round-trip $key"
  }
  Set-LegendsField $config 'frame_warp_reach' '1.9'
  Set-LegendsField $config 'rain_fix' 'off'
  $snapshot=Invoke-LegendsMethod $config Load
  Confirm-Legends ($snapshot['frame_warp_reach'] -eq '1.9' -and $snapshot['rain_fix'] -eq 'off') 'round-trip VODKA picture controls'
 }
 if(!$v){
  Confirm-Legends ((Get-LegendsField $schema['frame_rate'] Choices) -notcontains '120') 'keep the new 120 FPS cap out of LARP City'
  Confirm-Legends (!$schema.ContainsKey('perf_alerts') -and !$schema.ContainsKey('hdr_peak_brightness') -and !$schema.ContainsKey('hdr_black_level') -and !$schema.ContainsKey('hdr_brightness')) 'keep VODKA controls out of LARP City'
  foreach($key in 'left_stick_sensitivity','right_stick_sensitivity','left_stick_curve','right_stick_curve'){
   Confirm-Legends (!$schema.ContainsKey($key)) "isolate $key from LARP City"
  }
  $larpValues=Invoke-LegendsMethod $config Load
  Confirm-Legends ($larpValues['hdr_paper_white'] -eq 'default') 'independent LARP City HUD setting'
 }
 Set-LegendsField $config 'frame_rate' $(if($v){'40'}else{'30'})
 Set-LegendsField $config 'console_mode' $(if($v){'s'}else{'x'})
 Set-LegendsField $config 'resolution' $(if($v){'2560x1440'}else{'1920x1080'})
}
Click-LegendsButton VodkaButton
Confirm-Legends ($window.FindName('PlayLabel').Text -eq 'Play VODKA' -and $window.FindName('StatRate').Text -eq '40 FPS' -and $window.FindName('StatResolution').Text -like '2560*1440') 'switch to VODKA isolated settings'
Click-LegendsButton LarpButton
Confirm-Legends ($window.FindName('PlayLabel').Text -eq 'Play LARP City' -and $window.FindName('StatRate').Text -eq '30 FPS' -and $window.FindName('StatResolution').Text -like '1920*1080') 'switch to LARP City isolated settings'
$vPlan=Invoke-LegendsMethod (New-LegendsConfig $true) LaunchCommand
$lPlan=Invoke-LegendsMethod (New-LegendsConfig $false) LaunchCommand
Confirm-Legends ($vPlan.Arguments -like '*--console series-s*' -and !$vPlan.EnvironmentVariables.ContainsKey('LARP_FRAME_RATE') -and $lPlan.Arguments -notlike '*--console*' -and $lPlan.EnvironmentVariables['LARP_FRAME_RATE'] -eq '30') 'independent console and cap routing'
$bad=Join-Path $base 'Untrusted'
[void][IO.Directory]::CreateDirectory($bad)
[IO.File]::WriteAllText((Join-Path $bad 'vodka.exe'),'test marker')
$rejected=$false
try{Invoke-LegendsMethod (New-LegendsConfig $true $bad) RememberRuntime}catch{$rejected=$_.Exception.GetBaseException().Message.Contains('SHA-256')}
Confirm-Legends ($rejected -and !(Test-Path -LiteralPath (Join-Path $bad 'data'))) 'reject executable mismatch before initialization'
Write-Output 'Complete. No runtime was launched. Test directory stays private.'
