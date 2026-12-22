param([string]$Cache,[string]$PreviousExe)
$ErrorActionPreference='Stop'
if([string]::IsNullOrWhiteSpace($Cache)){throw 'Pass -Cache with the verified local test packages. VODKA setup is local only.'}
$sourceCache=(Resolve-Path -LiteralPath $Cache).ProviderPath
if(!(Test-Path -LiteralPath $sourceCache -PathType Container)){throw 'The test cache must be a folder.'}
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
Confirm-Legends ($window.FindName('PlayLabel').Text -eq 'Choose VODKA folder' -and $window.FindName('InstallButton').Visibility -eq 'Collapsed' -and $window.FindName('RuntimeButton').IsEnabled) 'default to local VODKA folder'
Click-LegendsButton LarpButton
Confirm-Legends ($window.FindName('PlayLabel').Text -eq 'Install LARP City') 'empty LARP route'
Click-LegendsButton VodkaButton
$install=$asm.GetType('RuntimeSetup').GetMethod('Install',[Reflection.BindingFlags]'Static,NonPublic')
$previous=$null
if($PreviousExe){
 # Use only a verified binary and synthetic data. Never read a player's profile.
 $priorHash=(Get-FileHash -LiteralPath $PreviousExe -Algorithm SHA256).Hash
 switch($priorHash){
  'F48D913F99A127C7F398F8F8F375A77FC6ED1D9192754C05B188052CDEFDA0A5' { $priorVersion='0.8.1';$selector='runtime-0.8.1.txt' }
  '185F9C0A669D08FD0C0A15D0C1CEE5BC3661D1EEAE5AAADB870FB01C43A14185' { $priorVersion='0.7.7';$selector='runtime-0.7.7.txt' }
  'A9E9DE63B5BA54604B1FAD86ADB5F776DAC4CED64834AC7D458F73F0EDE126BE' { $priorVersion='0.7.6';$selector='runtime-0.7.6.txt' }
  '515E2AF1BBC04FD883DA3E09D1CADDBEEA08D98D00512F2847443D778A55262D' { $priorVersion='0.7.5';$selector='runtime-0.7.5.txt' }
  'B5D150E3F97633A6B64A05BA97E9824BAB82CC91BC17BD7743F9A9AC42DFCDCB' { $priorVersion='0.7.3';$selector='runtime-0.7.3.txt' }
  'BEEED5C182CEB16B501BD7661A7FD0D35A83AB5BC13F46F888CE18E9DFB32D6F' { $priorVersion='0.7.1';$selector='runtime-0.7.1.txt' }
  'F2B06D8BCC588EC130666E1B19244B726EBD2D172A4820AAA7F4288450E1C41D' { $priorVersion='0.7.0';$selector='runtime.txt' }
  default { throw 'Expected a verified 0.8.1, 0.7.7, 0.7.6, 0.7.5, 0.7.3, 0.7.1 or 0.7.0 fixture.' }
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
 $writeTime=[datetime]::new(2026,1,15,9,30,0,[DateTimeKind]::Utc)
 [IO.File]::SetLastWriteTimeUtc($story,$writeTime)
 $storage=Join-Path $legacyData '7952987A\storage'
 [void][IO.Directory]::CreateDirectory($storage)
 [IO.File]::WriteAllText("$storage\progress.dat",'synthetic metadata')
 [IO.File]::WriteAllText("$storage\telemetrycache.dat",'ignore this')
 [IO.File]::WriteAllText((Join-Path $legacyData '7952987A\menu_style.ini'),'synthetic menu style')
 [IO.File]::WriteAllText(($story+'.dll'),'not a library')
 [void][IO.Directory]::CreateDirectory("$legacy\cache\shaders\ab")
 [void][IO.Directory]::CreateDirectory("$legacy\cache\images")
 [IO.File]::WriteAllText("$legacy\cache\images\blocked.dll",'synthetic image')
 [IO.File]::WriteAllText("$legacy\cache\shaders\ab\ignored.txt",'synthetic text')
 $shaderEntry='cache\shaders\ab\'+('c'*62)
 $oldEntry='cache\shaders\ab\'+('d'*62)
 # Header-only data exercises the importer. No renderer should run this fixture.
 $sampleBytes=[byte[]]::new(96)
 [Text.Encoding]::ASCII.GetBytes('VSH5').CopyTo($sampleBytes,0)
 $sampleBytes[4]=5;$sampleBytes[8]=32
 [Text.Encoding]::ASCII.GetBytes('DXBC').CopyTo($sampleBytes,12)
 [IO.File]::WriteAllBytes("$legacy\$shaderEntry",$sampleBytes)
 $sampleBytes[3]=49
 [IO.File]::WriteAllBytes("$legacy\$oldEntry",$sampleBytes)
 $previous=$ct.GetMethod('PreviousVodka',[Reflection.BindingFlags]'Static,NonPublic').Invoke($null,@($homePath.PSObject.BaseObject))
 Confirm-Legends ($previous -eq $legacy -and !(Invoke-LegendsMethod (New-LegendsConfig $true) get_RuntimePresent)) 'detect previous install without selecting it'
}
$withCache=$PreviousExe -and $priorVersion -eq '0.8.1'
if($PreviousExe){
 $offer=$asm.GetType('RuntimeSetup').GetMethod('OfferShaders',[Reflection.BindingFlags]'Static,NonPublic')
 Confirm-Legends ($offer.Invoke($null,@([string]$previous)) -eq $withCache) 'offer shader import only for a verified 0.8.1 profile'
}
if($withCache){
 $upgrade=$asm.GetType('RuntimeSetup').GetMethod('InstallVodkaWithShaders',[Reflection.BindingFlags]'Static,NonPublic')
 $script:didCopy=$false
 $result=[Action[bool]]{param($done) $script:didCopy=$done}
 $testVodka=$upgrade.Invoke($null,[object[]]@($homePath.PSObject.BaseObject,$null,[Threading.CancellationToken]::None,$sourceCache,$previous,$result))
 Confirm-Legends ($script:didCopy -and (Test-Path -LiteralPath "$testVodka\$shaderEntry") -and (Get-FileHash -LiteralPath "$testVodka\$shaderEntry").Hash -ceq (Get-FileHash -LiteralPath "$legacy\$shaderEntry").Hash) 'copy only opted-in VSH5 shader entries'
 Confirm-Legends (!(Test-Path -LiteralPath "$testVodka\$oldEntry") -and !(Test-Path -LiteralPath "$testVodka\cache\images") -and !(Test-Path -LiteralPath "$testVodka\cache\shaders\ab\ignored.txt")) 'exclude game images and unrelated or legacy cache entries'
 $copyShaders=$asm.GetType('RuntimeSetup').GetMethod('TryCopyShaders',[Reflection.BindingFlags]'Static,NonPublic')
 $blockedStage=Join-Path $base 'blocked-cache'
 [void][IO.Directory]::CreateDirectory("$blockedStage\new\cache")
 [IO.File]::WriteAllText("$blockedStage\shader-import",'occupied')
 $copied=$copyShaders.Invoke($null,[object[]]@([string]$legacy,[string]$blockedStage,"$blockedStage\new",[Threading.CancellationToken]::None,$null))
 Confirm-Legends (!$copied -and !(Test-Path -LiteralPath "$blockedStage\new\cache\shaders") -and (Test-Path -LiteralPath "$legacy\$shaderEntry")) 'failed optional shader copy is nonfatal and leaves no partial cache'
}else{
 $testVodka=$install.Invoke($null,[object[]]@($homePath.PSObject.BaseObject,$true,$null,[Threading.CancellationToken]::None,$sourceCache,$previous))
 Confirm-Legends (!(Test-Path -LiteralPath "$testVodka\cache\shaders")) 'fresh cache by default'
}
if ($sourceCache -and !$PreviousExe) {
 $zipInstaller=$asm.GetType('RuntimeSetup').GetMethod('InstallLarpZip',[Reflection.BindingFlags]'Static,NonPublic')
 $expected='B266771FCB105B33CB9BA7991FE73557FB79D28E9D4CE97E528FDFF8C3800E37'
 $file=Join-Path $base 'sample.zip'
 $stable=Join-Path $sourceCache $expected
 Copy-Item -LiteralPath $stable -Destination $file
 $writer=[IO.File]::Open($file,'Open','ReadWrite','None')
 try{$byte=$writer.ReadByte();$writer.Position=0;$writer.WriteByte($byte -bxor 1)}finally{$writer.Dispose()}
 $blocked=$false
 try{$null=$zipInstaller.Invoke($null,@([string]$homePath,[string]$file,$null,[Threading.CancellationToken]::None))}
 catch{$blocked=$_.Exception.GetBaseException().Message.Contains('SHA-256')}
 Confirm-Legends ($blocked -and !(Test-Path "$homePath\LARP-1.4-rc.2") -and !(Get-ChildItem $homePath -Filter 'setup-*')) 'same-size corrupt LARP City ZIP rejected without leftovers'
 $writer=[IO.File]::Open($file,'Open','Write','None')
 try{$writer.WriteByte($byte)}finally{$writer.Dispose()}
 $testLarp=$zipInstaller.Invoke($null,@([string]$homePath,[string]$file,$null,[Threading.CancellationToken]::None))
 Confirm-Legends ((Get-FileHash -LiteralPath $file).Hash -ceq $expected) 'local LARP City ZIP verified and preserved'
} else {
 $testLarp=$install.Invoke($null,[object[]]@($homePath.PSObject.BaseObject,$false,$null,[Threading.CancellationToken]::None,$sourceCache,$null))
}
Confirm-Legends ((Split-Path -Leaf $testVodka) -eq 'VODKA-0.9.0') 'new VODKA version directory'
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
 Confirm-Legends ([IO.File]::GetLastWriteTimeUtc($newStory) -eq $writeTime -and [IO.File]::GetLastWriteTimeUtc($story) -eq $writeTime) 'preserve save timestamps for Continue'
 Confirm-Legends ([IO.File]::ReadAllText("$testVodka\data\7952987A\storage\progress.dat") -eq 'synthetic metadata' -and !(Test-Path -LiteralPath "$testVodka\data\7952987A\storage\telemetrycache.dat")) 'preserve story metadata and skip telemetry'
 Confirm-Legends ([IO.File]::ReadAllText("$testVodka\data\7952987A\menu_style.ini") -eq 'synthetic menu style') 'preserve menu preferences'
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
Confirm-Legends ($window.FindName('PlayLabel').Text -eq 'Story Mode' -and $window.FindName('StatRate').Text -eq '40 FPS' -and $window.FindName('StatResolution').Text -like '2560*1440') 'switch to VODKA isolated settings'
Click-LegendsButton LarpButton
Confirm-Legends ($window.FindName('LarpZipButton').Visibility -eq 'Collapsed') 'hide ZIP install for an existing LARP City setup'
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
# Exercise launcher routing against synthetic data. Main is never invoked.
$launchFlag=$asm.GetType('LegendsLauncher').GetProperty('CanLaunch',[Reflection.BindingFlags]'Static,NonPublic')
Confirm-Legends (!$launchFlag.GetValue($null,$null)) 'no gameplay or server process in the test host'
$mpConfig=New-LegendsConfig $true
$original=Join-Path $testVodka 'data\7952987A\settings.ini'
$cacheMarker=Join-Path $testVodka 'cache\story-only'
[IO.File]::WriteAllText($cacheMarker,'do not copy')
$savedir=Join-Path $testVodka 'data\7952987A\saves\mock'
[void][IO.Directory]::CreateDirectory($savedir)
$sentinel=Join-Path $savedir 'slot'
[IO.File]::WriteAllText($sentinel,'story only')
$before=[IO.File]::ReadAllText($original)
function Test-Rejection([scriptblock]$call,[string]$pattern) {
 $blocked=$false
 try{$null=& $call}catch{$cause=$_.Exception.GetBaseException().Message;$blocked=$cause -match $pattern}
 if(!$blocked){throw "Expected refusal matching $pattern, got $cause"}
}
function Install-Option([bool]$hostOption,$store){
 $ct.GetMethod('InstallFaster',$fi).Invoke($mpConfig,[object[]]@($hostOption,$null,[Threading.CancellationToken]::None,$(if($store){$store.PSObject.BaseObject}else{$null})))
}
$client=Invoke-LegendsMethod $mpConfig get_ClientFolder
$server=Invoke-LegendsMethod $mpConfig get_ServerFolder
Confirm-Legends ((Split-Path -Leaf $client) -ne 'Client-0.8.1-p11.201') 'leave prior multiplayer client in its own folder'
Test-Rejection {Install-Option $false $null} 'downloads are unavailable'
Test-Rejection {Install-Option $true $null} 'downloads are unavailable'
Confirm-Legends (!(Test-Path $client) -and !(Test-Path $server)) 'missing multiplayer packages do not start downloads'
$fakeCache=Join-Path $base 'broken-download'
[void][IO.Directory]::CreateDirectory($fakeCache)
$hash=$ct.GetField('ModZip',[Reflection.BindingFlags]'Static,NonPublic').GetRawConstantValue()
[IO.File]::WriteAllText((Join-Path $fakeCache $hash),'invalid')
Test-Rejection {Install-Option $false $fakeCache} 'SHA-256'
Confirm-Legends (!(Test-Path -LiteralPath $client)) 'bad client download leaves no installation'
Install-Option $false $sourceCache
Confirm-Legends (!(Test-Path -LiteralPath $server)) 'multiplayer installation is separate from hosting'
Install-Option $true $sourceCache
Invoke-LegendsMethod $mpConfig CheckFaster
Test-Rejection {Install-Option $false $sourceCache} 'preserved'
Test-Rejection {Install-Option $true $sourceCache} 'preserved'
Test-Rejection {Invoke-LegendsMethod (New-LegendsConfig $true $client) RememberRuntime} 'separate from FasterMP'
Confirm-Legends (!(Test-Path "$client\data\7952987A\saves") -and !(Test-Path "$client\cache\story-only") -and !(Test-Path "$client\data\7952987A\storage") -and !(Test-Path "$testVodka\mods")) 'fresh multiplayer profile, blank cache and clean story runtime'
Confirm-Legends ((Test-Path "$client\local\larp\logs\.sixm-reports-off") -and (Test-Path "$client\local\larp\mods-data\sixm\no-autojoin.txt") -and (Test-Path "$client\local\larp\mods-data\sixm\no-update.txt")) 'private first-run options and pinned build'
$env:LARP_MODS_DIR='unexpected';$env:SIXM_LAUNCH_JOIN='1'
$mpPicture=Join-Path $client 'data\7952987A\settings.ini'
[IO.File]::WriteAllText($mpPicture,'temporary change')
$net=Invoke-LegendsMethod $mpConfig MultiplayerPlan
$sp=Invoke-LegendsMethod $mpConfig LaunchCommand
Confirm-Legends ($net.FileName -eq "$client\vodka.exe" -and $net.WorkingDirectory -eq $client -and $net.Arguments -ceq $sp.Arguments -and $net.EnvironmentVariables['LARP_NO_MODS'] -eq '0' -and $sp.EnvironmentVariables['LARP_NO_MODS'] -eq '1' -and !$sp.EnvironmentVariables.ContainsKey('LARP_MODS_DIR') -and !$sp.EnvironmentVariables.ContainsKey('SIXM_LAUNCH_JOIN')) 'story native mods off and multiplayer enabled only on its own executable'
Confirm-Legends ($net.EnvironmentVariables['LARP_DATA_DIR'] -eq "$client\data" -and $net.EnvironmentVariables['LARP_CACHE_DIR'] -eq "$client\cache" -and $net.EnvironmentVariables['SIXM_CLIENT_DLL'] -eq "$client\mods\sixm.dll" -and $net.EnvironmentVariables['LOCALAPPDATA'] -eq "$client\local" -and !$net.EnvironmentVariables.ContainsKey('SIXM_LAUNCH_JOIN')) 'isolated saves, cache, mod settings and local identity'
Confirm-Legends ([IO.File]::ReadAllText($mpPicture) -ceq $before -and [IO.File]::ReadAllText($original) -ceq $before -and [IO.File]::ReadAllText($sentinel) -ceq 'story only') 'graphics mirrored without changing story progress'
Click-LegendsButton VodkaButton
$active=Get-LegendsField $ui config
Click-LegendsButton PlayButton
Confirm-Legends ((Get-LegendsField $active CheckedPlan).FileName -eq $sp.FileName) 'Story Mode button'
Click-LegendsButton MultiButton
Confirm-Legends ((Get-LegendsField $active CheckedPlan).FileName -eq $net.FileName) 'Multiplayer button'
Click-LegendsButton HostButton
Confirm-Legends ($window.FindName('HostOverlay').Visibility -eq 'Visible' -and $window.FindName('HostScope').SelectedIndex -eq 0) 'Host Server prompts before starting'
Click-LegendsButton CancelHost
Confirm-Legends ($window.FindName('HostOverlay').Visibility -eq 'Collapsed') 'cancel hosting'
Click-LegendsButton HostButton
Click-LegendsButton StartHost
$hostPlan=Get-LegendsField $active CheckedPlan
Confirm-Legends ($hostPlan.FileName -eq "$server\sixm-server.exe" -and $hostPlan.Arguments -ceq '--config legend.toml --who home --no-open-port --bind 127.0.0.1:30120' -and $hostPlan.WorkingDirectory -eq $server) 'local host defaults and no automatic port mapping'
Test-Rejection {Invoke-LegendsMethod $mpConfig HostPlan @('0.0.0.0')} 'connected home network'
Test-Rejection {Invoke-LegendsMethod $mpConfig HostPlan @('127.0.0.1 --who everyone')} 'connected home network'
[IO.File]::WriteAllText("$client\mods\extra.asi",'unexpected test marker')
Test-Rejection {Invoke-LegendsMethod $mpConfig MultiplayerPlan} 'Unexpected binary'
[IO.File]::Delete("$client\mods\extra.asi")
[IO.File]::WriteAllText("$client\mods\sixm.dll",'invalid test marker')
Test-Rejection {Invoke-LegendsMethod $mpConfig MultiplayerPlan} 'SHA-256'
[IO.File]::WriteAllText("$server\legend.toml",'who="everyone"')
Test-Rejection {Invoke-LegendsMethod $mpConfig HostPlan @('127.0.0.1')} 'Unexpected host settings'
Invoke-LegendsMethod $mpConfig ValidateGame
Confirm-Legends ([IO.File]::ReadAllText($sentinel) -ceq 'story only') 'tampered multiplayer and server rejected independently of Story Mode'

Write-Output 'Complete. No runtime was launched. Test directory stays private.'
