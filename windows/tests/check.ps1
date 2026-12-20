param([switch]$Speech,[switch]$Browser,[switch]$Speed,[switch]$BuildSpeed,[switch]$Private,[switch]$PrivateTabs,[switch]$PrivateVoice,[switch]$PrivateKeys,[switch]$Batch,[switch]$Flow,[switch]$Model,[string]$PinnedModelFolder,[string]$IntentRunner,
    [ValidateSet('chrome','edge','chromium')][string]$PrivateBrowser='chromium')
$ErrorActionPreference='Stop'
$windows=Split-Path -Parent $PSScriptRoot
$fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$voice=Join-Path $env:WINDIR 'Microsoft.NET\assembly\GAC_MSIL\System.Speech\v4.0_4.0.0.0__31bf3856ad364e35\System.Speech.dll'
$target=if ($env:CARGO_TARGET_DIR) { [IO.Path]::GetFullPath($env:CARGO_TARGET_DIR) } else { Join-Path (Split-Path -Parent $windows) 'target' }
$out=Join-Path $target 'windows-verification'
New-Item -ItemType Directory -Force -Path $out | Out-Null
$exe=Join-Path $out 'Batto.Check.exe'
$resources=@("/resource:$windows\tlds.txt,PublicRoots","/resource:$windows\navigation.txt,Navigation","/resource:$windows\Overlay.xaml,Overlay","/resource:$windows\Launcher.xaml,Launcher")
$resources+="/resource:$windows\batto.ico,BattoIcon"
$resources+="/resource:$windows\thumb.png,Thumb"
foreach ($domain in 'github.com','www.reddit.com','www.wikipedia.org','www.youtube.com') {
    $resources+="/resource:$windows\icons\$domain.ico,$domain"
}
$importer=Join-Path ${env:ProgramFiles(x86)} 'Microsoft SDKs\Windows\v10.0A\bin\NETFX 4.8 Tools\x64\TlbImp.exe'
$interop=Join-Path $out 'Batto.NativeUI.dll'
& $importer "$env:WINDIR\System32\UIAutomationCore.dll" /silent /namespace:NativeUI "/out:$interop"
if ($LASTEXITCODE) { throw 'Windows UI Automation import failed. Check .NET Framework 4.8 SDK tools.' }
$resources+="/link:$interop"
& "$windows\bake.ps1" -Out $out
$resources+="/resource:$out\commands.txt,Commands"
foreach($surface in 'Panel','Dialog','Pill','Note'){
    foreach($theme in 'Day','Night'){
        $resource="$surface$theme"
        $resources+="/resource:$out\$resource.deflate,$resource"
    }
}
if ($Model) {
    $check=Join-Path $out 'Batto.ModelVoice.exe'
    & "$fx\csc.exe" /nologo /optimize+ /platform:x64 /warnaserror+ /codepage:65001 /main:ModelVoiceVerification "/out:$check" "/lib:$fx\WPF" "/r:$voice" '/r:PresentationCore.dll,PresentationFramework.dll,WindowsBase.dll,System.Xaml.dll,System.Security.dll,System.Windows.Forms.dll,System.Drawing.dll' @resources "$windows\*.cs" "$PSScriptRoot\ModelVoiceVerification.cs"
    if ($LASTEXITCODE) { throw "Model fixture build returned $LASTEXITCODE" }
    $fixture=New-Item -ItemType Directory -Path (Join-Path $out ('model-fixture-'+[Guid]::NewGuid().ToString('N')))
    $link=New-Item -ItemType Junction -Path ($fixture.FullName+'.link') -Target $fixture.FullName
    $modelArgs=@($fixture.FullName,$link.FullName)
    if($PinnedModelFolder){$modelArgs+=$PinnedModelFolder}
    & $check @modelArgs
    if ($LASTEXITCODE) { throw "Model fixture returned $LASTEXITCODE" }
    return
}

if ($IntentRunner -and ($Flow -or $Private)) {
    $pin=(Get-FileHash -LiteralPath $IntentRunner).Hash
    if ($pin -ne $env:BATTO_INTENT_SHA256) {throw 'Intent helper digest mismatch'}
    New-Item -ItemType Directory -Force -Path "$out\Intent" | Out-Null
    Copy-Item -LiteralPath $IntentRunner -Destination "$out\Intent\Batto.Intent.exe"
    [IO.File]::WriteAllText("$out\intent.txt",$pin)
    $resources+="/resource:$out\intent.txt,IntentPin"
}
if ($Flow) {
    $check=Join-Path $out 'Batto.DesktopFlow.exe'
    & "$fx\csc.exe" /nologo /optimize+ /platform:x64 /warnaserror+ /codepage:65001 /main:DesktopFlowVerify /r:System.Management.dll "/out:$check" "/lib:$fx\WPF" "/r:$voice" '/r:PresentationCore.dll,PresentationFramework.dll,WindowsBase.dll,System.Xaml.dll,System.Security.dll,System.Windows.Forms.dll,System.Drawing.dll' @resources "$windows\*.cs" "$PSScriptRoot\Verify.cs" "$PSScriptRoot\DesktopFlowVerify.cs" "$PSScriptRoot\Private.cs" "$PSScriptRoot\Speed.cs" "$PSScriptRoot\VoiceFixture.cs" "$PSScriptRoot\KeyFixture.cs"
    if ($LASTEXITCODE) { throw "Flow build returned $LASTEXITCODE" }
    & $check
    if ($LASTEXITCODE) { throw "Flow test returned $LASTEXITCODE" }
    return
}
if ($Private -or $PrivateTabs -or $PrivateVoice -or $PrivateKeys) {
    if ($Browser) {throw 'Choose one browser test mode.'}
    $testExe=Join-Path $out 'Batto.Private.exe'
    $html=Join-Path $PSScriptRoot 'page.html'
    if ((Get-FileHash -LiteralPath $html).Hash -ne 'A2BFA1E20DE22B5D1BC88830594D068404E169CD431A2BF800B41A5B7405DFE3') {throw 'Fixture mismatch'}
    Copy-Item -LiteralPath $html -Destination (Join-Path $out 'page.html')
    & "$fx\csc.exe" /nologo /optimize+ /platform:x64 /warnaserror+ /codepage:65001 /main:Private /r:System.Management.dll "/out:$testExe" "/lib:$fx\WPF" "/r:$voice" '/r:PresentationCore.dll,PresentationFramework.dll,WindowsBase.dll,System.Xaml.dll,System.Security.dll,System.Windows.Forms.dll,System.Drawing.dll' @resources "$windows\*.cs" "$PSScriptRoot\Verify.cs" "$PSScriptRoot\Speed.cs" "$PSScriptRoot\Private.cs" "$PSScriptRoot\VoiceFixture.cs" "$PSScriptRoot\KeyFixture.cs"
    if ($LASTEXITCODE) { throw "Private build returned $LASTEXITCODE" }
    $mode=if ($PrivateKeys) {'keys'} elseif ($PrivateVoice) {'voice'} elseif ($PrivateTabs) {'tabs'} else {'speed'}
    & $testExe $PrivateBrowser $mode
    if ($LASTEXITCODE) { throw "Private test returned $LASTEXITCODE" }
    return
}
if ($Speed -or $BuildSpeed) {
    $speedExe=if ($Batch) {Join-Path $out 'Batto.Batch.exe'} else {Join-Path $out 'Batto.Speed.exe'}
    $defines=if ($Batch) { '/define:BASELINE' } else { '/define:STREAM' }
    & "$fx\csc.exe" $defines /nologo /optimize+ /platform:x64 /warnaserror+ /codepage:65001 /main:Speed "/out:$speedExe" "/lib:$fx\WPF" "/r:$voice" '/r:PresentationCore.dll,PresentationFramework.dll,WindowsBase.dll,System.Xaml.dll,System.Security.dll,System.Windows.Forms.dll,System.Drawing.dll' @resources "$windows\*.cs" "$PSScriptRoot\Verify.cs" "$PSScriptRoot\Speed.cs"
    if ($LASTEXITCODE) { throw "Speed build returned $LASTEXITCODE" }
    if ($BuildSpeed) {return}
    & $speedExe
    if ($LASTEXITCODE) { throw "Speed run returned $LASTEXITCODE" }
    return
}
& "$fx\csc.exe" /nologo /optimize+ /platform:x64 /warnaserror+ /codepage:65001 /main:Verify "/out:$exe" "/lib:$fx\WPF" "/r:$voice" '/r:PresentationCore.dll,PresentationFramework.dll,WindowsBase.dll,System.Xaml.dll,System.Security.dll,System.Windows.Forms.dll,System.Drawing.dll' @resources "$windows\*.cs" "$PSScriptRoot\Verify.cs"
if ($LASTEXITCODE) { throw "Build returned $LASTEXITCODE" }
if ($Speech) { & $exe speech } else { & $exe }
if ($LASTEXITCODE) { throw "Tests returned $LASTEXITCODE" }
if ($Browser) {
    & "$fx\csc.exe" /nologo /optimize+ /platform:x64 /warnaserror+ /codepage:65001 /main:Fixture "/out:$out\Batto.Fixture.exe" "/lib:$fx\WPF" "/r:$voice" '/r:PresentationCore.dll,PresentationFramework.dll,WindowsBase.dll,System.Xaml.dll,System.Security.dll,System.Windows.Forms.dll,System.Drawing.dll' @resources "$windows\*.cs" "$PSScriptRoot\Verify.cs" "$PSScriptRoot\Fixture.cs"
    if ($LASTEXITCODE) { throw "Fixture build returned $LASTEXITCODE" }
    & node "$PSScriptRoot\browser.cjs"
    if ($LASTEXITCODE) { throw "Browser checks returned $LASTEXITCODE" }
}
