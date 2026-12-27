param([switch]$CommandTrace,[switch]$RecognitionStages,[switch]$CapturePreRoll,[switch]$ScrollScope,[switch]$LiteralDictation,[switch]$Endpointing,[switch]$SemanticNavigation,[switch]$AutoPolicy,[switch]$AutoLoop,[switch]$ApprovalHud,[string]$OfflineWakeModel,[switch]$OfflinePolicy,[switch]$Speech,[switch]$Browser,[switch]$Speed,[switch]$BuildSpeed,[switch]$Private,[switch]$PrivateTabs,[switch]$PrivateVoice,[switch]$PrivateKeys,[switch]$Batch,[switch]$Flow,[switch]$Model,[string]$PinnedModelFolder,[string]$IntentRunner,
    [switch]$StartupUpdates,[string]$UpdateArchive,[string]$UpdateManifest,[switch]$Evaluations,[switch]$IntentRanking,[string]$ScrollSpeechPcm,[switch]$ScrollContinuations,[switch]$ScrollReplacement,[switch]$ScrollEndpoints,[switch]$ScrollTiming,[switch]$ScrollReversal,
    [string]$ScrollSpeechStagePcm,[string]$ReplayEvidencePcm,[switch]$ScrollTargets,[switch]$ScrollNames,[switch]$ScrollPageSpeech,[ValidateSet('plain','header','focusable','nested','links')][string]$ScrollList,
    [switch]$PrivateGuide,[switch]$PrivateScroll,[switch]$PrivateTabChrome,[switch]$PrivateDirtyTab,[switch]$Samples,[switch]$Vad,[switch]$AppSpeech,[switch]$ApprovalSpeech,[ValidateSet('chrome','edge','chromium','firefox','brave')][string]$PrivateBrowser='chromium')
$ErrorActionPreference='Stop'
if ($ScrollSpeechPcm -and (!$PrivateScroll -or !$PinnedModelFolder)) {throw 'Use -PrivateScroll and -PinnedModelFolder with -ScrollSpeechPcm'}
if ($ScrollPageSpeech -and (!$ScrollSpeechPcm -or $ScrollSpeechStagePcm -or $ScrollTargets -or $ScrollNames -or $ScrollReplacement -or $ScrollContinuations -or $ScrollList)) {
    throw 'Use a separate private speech run with the supplemental page recordings'
}
if ($ScrollNames) {
    if ($ScrollTargets -or $ScrollSpeechStagePcm) {throw 'Run the two named scroll fixtures separately'}
    $ScrollTargets=$true
}
if ($ScrollTargets -and (!$ScrollSpeechPcm -or $ScrollReplacement -or $ScrollContinuations)) {throw 'Use a separate private speech run for named targets'}
if ($ScrollList -and (!$PrivateScroll -or $ScrollSpeechStagePcm -or $ScrollTargets -or $ScrollReplacement -or $ScrollContinuations -or ($ScrollSpeechPcm -and $ScrollList -ne 'header'))) {
    throw 'Use -PrivateScroll with -ScrollList. Only the header layout supports the separate direction recordings.'
}
if ($ScrollReplacement) {$ScrollContinuations=$true}
if ($ScrollContinuations -and !$ScrollSpeechPcm) {throw 'Supply -ScrollSpeechPcm for the separate continuation test'}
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
$resources+="/reference:System.Runtime.WindowsRuntime.dll"
$resources+="/reference:System.Web.Extensions.dll,System.IO.Compression.dll"
$resources+="/reference:$env:WINDIR\Microsoft.NET\assembly\GAC_MSIL\System.Runtime\v4.0_4.0.0.0__b03f5f7f11d50a3a\System.Runtime.dll"
$metadata=Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\UnionMetadata\10.*\Windows.winmd" | Sort-Object FullName | Select-Object -Last 1
$resources+="/reference:$($metadata.FullName)"
& "$windows\bake.ps1" -Out $out
$resources+="/resource:$out\commands.txt,Commands"
$resources+="/resource:$out\guided.txt,Guided"
foreach($surface in 'Panel','Dialog','Pill','Note'){
    foreach($theme in 'Day','Night'){
        $resource="$surface$theme"
        $resources+="/resource:$out\$resource.deflate,$resource"
    }
}
if ($ReplayEvidencePcm) {
    if ($PSBoundParameters.Count -ne 1) {throw 'Run the replay evidence checks on their own'}
    $check=Join-Path $out 'Batto.ReplayEvidence.exe'
    & "$fx\csc.exe" /nologo /optimize+ /platform:x64 /warnaserror+ /codepage:65001 /main:ReplayEvidenceVerify "/out:$check" "/lib:$fx\WPF" "/r:$voice" '/r:PresentationCore.dll,PresentationFramework.dll,WindowsBase.dll,System.Xaml.dll,System.Security.dll,System.Windows.Forms.dll,System.Drawing.dll,Accessibility.dll' @resources "$windows\*.cs" "$PSScriptRoot\ReplayEvidenceVerify.cs" "$PSScriptRoot\EnglishRoutingVerify.cs"
    if ($LASTEXITCODE) {throw 'Replay evidence build failed'}
    & $check "$PSScriptRoot\replay-evidence.tsv" $ReplayEvidencePcm (Join-Path $out 'replay.tsv')
    if ($LASTEXITCODE) {throw 'Replay evidence checks incomplete'}
    return
}
if ($ScrollSpeechStagePcm) {
    if (!$PinnedModelFolder) {throw 'Supply a pinned local speech folder for stage checks'}
    $check=Join-Path $out 'Batto.ScrollSpeechStage.exe'
    & "$fx\csc.exe" /nologo /optimize+ /platform:x64 /warnaserror+ /codepage:65001 /main:ScrollSpeechStageVerify "/out:$check" "/lib:$fx\WPF" "/r:$voice" '/r:PresentationCore.dll,PresentationFramework.dll,WindowsBase.dll,System.Xaml.dll,System.Security.dll,System.Windows.Forms.dll,System.Drawing.dll,Accessibility.dll' @resources "$windows\*.cs" "$PSScriptRoot\ScrollSpeechStageVerify.cs" "$PSScriptRoot\EnglishRoutingVerify.cs"
    if ($LASTEXITCODE) {throw 'Speech stage build failed'}
    & $check $PSScriptRoot $ScrollSpeechStagePcm $PinnedModelFolder (Join-Path $out 'stages.tsv')
    if ($LASTEXITCODE) {throw 'Speech stage checks incomplete'}
    return
}
if ($Evaluations) {
    $check=Join-Path $out 'Batto.FunctionEvaluations.exe'
    & "$fx\csc.exe" /nologo /optimize+ /platform:x64 /warnaserror+ /codepage:65001 /main:FunctionEvaluations "/out:$check" "/lib:$fx\WPF" "/r:$voice" '/r:PresentationCore.dll,PresentationFramework.dll,WindowsBase.dll,System.Xaml.dll,System.Security.dll,System.Windows.Forms.dll,System.Drawing.dll,Accessibility.dll' @resources "$windows\*.cs" "$PSScriptRoot\Evaluate*.cs" "$PSScriptRoot\EnglishRoutingVerify.cs"
    if ($LASTEXITCODE) {throw 'Function evaluation build failed'}
    & $check (Join-Path $out 'evaluations')
    if ($LASTEXITCODE) {throw 'Function evaluations failed'}
    return
}
if ($StartupUpdates) {
    $check=Join-Path $out 'Batto.Updates.exe'
    & "$fx\csc.exe" /nologo /optimize+ /platform:x64 /warnaserror+ /codepage:65001 /main:UpdatesVerify "/out:$check" "/lib:$fx\WPF" "/r:$voice" '/r:PresentationCore.dll,PresentationFramework.dll,WindowsBase.dll,System.Xaml.dll,System.Security.dll,System.Windows.Forms.dll,System.Drawing.dll,Accessibility.dll' @resources "$windows\*.cs" "$PSScriptRoot\UpdatesVerify.cs"
    if ($LASTEXITCODE) {throw 'Update test build failed'}
    if ($UpdateArchive -and $UpdateManifest) {& $check $UpdateArchive $UpdateManifest}
    elseif ($UpdateArchive -or $UpdateManifest) {throw 'Pass both local release files'}
    else {& $check}
    if ($LASTEXITCODE) {throw 'Update checks failed'}
    return
}
if ($CommandTrace) {
    # Pure fake capture / local receipt lifecycle; no actual recorder or browser.
    $check=Join-Path $out 'Batto.CommandTrace.exe'
    & "$fx\csc.exe" /nologo /optimize+ /platform:x64 /warnaserror+ /codepage:65001 /main:Batto.CommandTraceVerify "/out:$check" "/lib:$fx\WPF" "/r:$voice" '/r:PresentationCore.dll,PresentationFramework.dll,WindowsBase.dll,System.Xaml.dll,System.Security.dll,System.Windows.Forms.dll,System.Drawing.dll,Accessibility.dll' @resources "$windows\*.cs" "$PSScriptRoot\CommandTraceVerify.cs"
    if ($LASTEXITCODE) { throw "Command trace fixture build failed: $LASTEXITCODE" }
    & $check
    if ($LASTEXITCODE) { throw "Command trace regression failed: $LASTEXITCODE" }
    return
}
if ($RecognitionStages) {
    # Pure opt-in diagnostics test. No current desktop or microphone access.
    $check=Join-Path $out 'Batto.RecognitionStages.exe'
    & "$fx\csc.exe" /nologo /optimize+ /platform:x64 /warnaserror+ /codepage:65001 /main:Batto.RecognitionStageVerify "/out:$check" "/lib:$fx\WPF" "/r:$voice" '/r:PresentationCore.dll,PresentationFramework.dll,WindowsBase.dll,System.Xaml.dll,System.Security.dll,System.Windows.Forms.dll,System.Drawing.dll,Accessibility.dll' @resources "$windows\*.cs" "$PSScriptRoot\RecognitionStageVerify.cs"
    if ($LASTEXITCODE) { throw "Recognition stage fixture build failed: $LASTEXITCODE" }
    & $check
    if ($LASTEXITCODE) { throw "Recognition stage regression failed: $LASTEXITCODE" }
    return
}
if ($CapturePreRoll) {
    # Pure, synthetic PCM regression. No microphone or desktop fixture.
    $check=Join-Path $out 'Batto.CapturePreRoll.exe'
    & "$fx\csc.exe" /nologo /optimize+ /platform:x64 /warnaserror+ /codepage:65001 /main:CapturePreRollVerify "/out:$check" "/lib:$fx\WPF" "/r:$voice" '/r:PresentationCore.dll,PresentationFramework.dll,WindowsBase.dll,System.Xaml.dll,System.Security.dll,System.Windows.Forms.dll,System.Drawing.dll,Accessibility.dll' @resources "$windows\*.cs" "$PSScriptRoot\CapturePreRollVerify.cs"
    if ($LASTEXITCODE) { throw "Capture pre-roll test build failed: $LASTEXITCODE" }
    & $check
    if ($LASTEXITCODE) { throw "Capture pre-roll regression failed: $LASTEXITCODE" }
    return
}
if (@($ScrollScope,$ScrollEndpoints,$ScrollTiming,$ScrollReversal | Where-Object {$_}).Count -gt 1) {throw 'Run the native suites separately'}
if ($ScrollScope -or $ScrollEndpoints -or $ScrollTiming -or $ScrollReversal) {
    # Explicit opt-in only. Fixture creates a private desktop and never switches to it.
    $check=Join-Path $out 'Batto.ScrollScope.exe'
    $scopeFlags=if ($ScrollEndpoints) {'/define:SCROLL_ENDPOINTS'} elseif ($ScrollTiming) {'/define:SCROLL_TIMING'} elseif ($ScrollReversal) {'/define:SCROLL_REVERSAL'} else {'/define:SCROLL_SCOPE'}
    & "$fx\csc.exe" $scopeFlags /nologo /optimize+ /platform:x64 /warnaserror+ /codepage:65001 /main:SyntheticScrollScopeVerify "/out:$check" "/lib:$fx\WPF" "/r:$voice" '/r:PresentationCore.dll,PresentationFramework.dll,WindowsBase.dll,System.Xaml.dll,System.Security.dll,System.Windows.Forms.dll,System.Drawing.dll,Accessibility.dll,UIAutomationProvider.dll,UIAutomationTypes.dll' @resources "$windows\*.cs" "$PSScriptRoot\SyntheticScrollScopeVerify.cs"
    if ($LASTEXITCODE) { throw "Scroll fixture build returned $LASTEXITCODE" }
    python -B "$PSScriptRoot\run-scroll-private.py" $check
    if ($LASTEXITCODE) { throw "Private scroll fixture returned $LASTEXITCODE" }
    return
}
if ($LiteralDictation) {
    $check=Join-Path $out 'Batto.LiteralDictation.exe'
    & "$fx\csc.exe" /nologo /optimize+ /platform:x64 /warnaserror+ /codepage:65001 /main:LiteralDictationVerify "/out:$check" "/lib:$fx\WPF" "/r:$voice" '/r:PresentationCore.dll,PresentationFramework.dll,WindowsBase.dll,System.Xaml.dll,System.Security.dll,System.Windows.Forms.dll,System.Drawing.dll,Accessibility.dll' @resources "$windows\*.cs" "$PSScriptRoot\LiteralDictationVerify.cs"
    if ($LASTEXITCODE) { throw "Literal dictation build failed: $LASTEXITCODE" }
    & $check
    if ($LASTEXITCODE) { throw "Literal dictation verification failed: $LASTEXITCODE" }
    return
}
if ($Endpointing) {
    $check=Join-Path $out 'Batto.EndpointVerify.exe'
    & "$fx\csc.exe" /nologo /optimize+ /platform:x64 /warnaserror+ /codepage:65001 /main:EndpointVerify "/out:$check" "/lib:$fx\WPF" "/r:$voice" '/r:PresentationCore.dll,PresentationFramework.dll,WindowsBase.dll,System.Xaml.dll,System.Security.dll,System.Windows.Forms.dll,System.Drawing.dll,Accessibility.dll' @resources "$windows\*.cs" "$PSScriptRoot\EndpointVerify.cs"
    if ($LASTEXITCODE) { throw "Endpoint regression build returned $LASTEXITCODE" }
    & $check
    if ($LASTEXITCODE) { throw "Endpoint regression returned $LASTEXITCODE" }
    return
}
if ($OfflineWakeModel) {
    $check=Join-Path $out 'Batto.OfflineWake.exe'
    & "$fx\csc.exe" /nologo /optimize+ /platform:x64 /warnaserror+ /codepage:65001 /main:OfflineWakeVerify "/out:$check" "/lib:$fx\WPF" "/r:$voice" '/r:PresentationCore.dll,PresentationFramework.dll,WindowsBase.dll,System.Xaml.dll,System.Security.dll,System.Windows.Forms.dll,System.Drawing.dll,Accessibility.dll' @resources "$windows\*.cs" "$PSScriptRoot\Verify.cs" "$PSScriptRoot\OfflineWakeVerify.cs"
    if ($LASTEXITCODE) { throw "Offline wake test build returned $LASTEXITCODE" }
    & $check $OfflineWakeModel
    if ($LASTEXITCODE) { throw "Offline wake test returned $LASTEXITCODE" }
    return
}
if ($SemanticNavigation) {
    $check=Join-Path $out 'Batto.NavigationSemantic.exe'
    & "$fx\csc.exe" /nologo /optimize+ /platform:x64 /warnaserror+ /codepage:65001 /main:CatalogIntegration "/out:$check" "/lib:$fx\WPF" "/r:$voice" '/r:PresentationCore.dll,PresentationFramework.dll,WindowsBase.dll,System.Xaml.dll,System.Security.dll,System.Windows.Forms.dll,System.Drawing.dll,Accessibility.dll' @resources "$windows\*.cs" "$PSScriptRoot\NavigationSemanticVerify.cs" "$PSScriptRoot\NavigationCatalogVerify.cs"
    if ($LASTEXITCODE) { throw "Semantic navigation tests failed to compile: $LASTEXITCODE" }
    & $check
    if ($LASTEXITCODE) { throw "Semantic navigation checks failed: $LASTEXITCODE" }
    return
}

if ($AutoPolicy) {
    $check=Join-Path $out 'Batto.AutoPolicy.exe'
    & "$fx\csc.exe" /nologo /optimize+ /platform:x64 /warnaserror+ /codepage:65001 /main:AutoRouteVerify "/out:$check" "/lib:$fx\WPF" "/r:$voice" '/r:PresentationCore.dll,PresentationFramework.dll,WindowsBase.dll,System.Xaml.dll,System.Security.dll,System.Windows.Forms.dll,System.Drawing.dll,Accessibility.dll' @resources "$windows\*.cs" "$PSScriptRoot\AutoRouteVerify.cs"
    if ($LASTEXITCODE) { throw "Auto routing test build returned $LASTEXITCODE" }
    & $check
    if ($LASTEXITCODE) { throw "Auto routing test returned $LASTEXITCODE" }
    return
}
if ($OfflinePolicy) {
    $check=Join-Path $out 'Batto.OfflinePolicy.exe'
    & "$fx\csc.exe" /nologo /optimize+ /platform:x64 /warnaserror+ /codepage:65001 /main:RecoveryVerify "/out:$check" "/lib:$fx\WPF" "/r:$voice" '/r:PresentationCore.dll,PresentationFramework.dll,WindowsBase.dll,System.Xaml.dll,System.Security.dll,System.Windows.Forms.dll,System.Drawing.dll,Accessibility.dll' @resources "$windows\*.cs" "$PSScriptRoot\Verify.cs" "$PSScriptRoot\RecoveryVerify.cs"
    if ($LASTEXITCODE) { throw "Offline voice check build returned $LASTEXITCODE" }
    & $check
    if ($LASTEXITCODE) { throw "Offline command policy check returned $LASTEXITCODE" }
    return
}
if ($Model) {
    $check=Join-Path $out 'Batto.ModelVoice.exe'
    & "$fx\csc.exe" /nologo /optimize+ /platform:x64 /warnaserror+ /codepage:65001 /main:ModelVoiceVerification "/out:$check" "/lib:$fx\WPF" "/r:$voice" '/r:PresentationCore.dll,PresentationFramework.dll,WindowsBase.dll,System.Xaml.dll,System.Security.dll,System.Windows.Forms.dll,System.Drawing.dll,Accessibility.dll' @resources "$windows\*.cs" "$PSScriptRoot\ModelVoiceVerification.cs"
    if ($LASTEXITCODE) { throw "Model fixture build returned $LASTEXITCODE" }
    $fixture=New-Item -ItemType Directory -Path (Join-Path $out ('model-fixture-'+[Guid]::NewGuid().ToString('N')))
    $link=New-Item -ItemType Junction -Path ($fixture.FullName+'.link') -Target $fixture.FullName
    $modelArgs=@($fixture.FullName,$link.FullName)
    if($PinnedModelFolder){$modelArgs+=$PinnedModelFolder}
    & $check @modelArgs
    if ($LASTEXITCODE) { throw "Model fixture returned $LASTEXITCODE" }
    return
}

if ($IntentRunner -and ($Flow -or $Private -or $IntentRanking)) {
    $pin=(Get-FileHash -LiteralPath $IntentRunner).Hash
    if ($pin -ne $env:BATTO_INTENT_SHA256) {throw 'Intent helper digest mismatch'}
    New-Item -ItemType Directory -Force -Path "$out\Intent" | Out-Null
    Copy-Item -LiteralPath $IntentRunner -Destination "$out\Intent\Batto.Intent.exe"
    [IO.File]::WriteAllText("$out\intent.txt",$pin)
    $resources+="/resource:$out\intent.txt,IntentPin"
}
if ($IntentRanking) {
    if (!$IntentRunner) { throw 'Supply the already verified local IntentRunner and BATTO_INTENT_SHA256' }
    $check=Join-Path $out 'Batto.IntentRanking.exe'
    & "$fx\csc.exe" /nologo /optimize+ /platform:x64 /warnaserror+ /codepage:65001 /main:IntentRankingVerify "/out:$check" "/lib:$fx\WPF" "/r:$voice" '/r:PresentationCore.dll,PresentationFramework.dll,WindowsBase.dll,System.Xaml.dll,System.Security.dll,System.Windows.Forms.dll,System.Drawing.dll,Accessibility.dll' @resources "$windows\*.cs" "$PSScriptRoot\IntentRankingVerify.cs"
    if ($LASTEXITCODE) { throw 'Intent ranking fixture build failed' }
    & $check (Join-Path $out 'intent-ranking.tsv')
    if ($LASTEXITCODE) { throw 'Incomplete intent ranking. See intent-ranking.tsv' }
    return
}
if ($Flow -or $ApprovalHud -or $AutoLoop) {
    $check=Join-Path $out 'Batto.DesktopFlow.exe'
    & "$fx\csc.exe" /nologo /optimize+ /platform:x64 /warnaserror+ /codepage:65001 /main:DesktopFlowVerify /r:System.Management.dll "/out:$check" "/lib:$fx\WPF" "/r:$voice" '/r:PresentationCore.dll,PresentationFramework.dll,WindowsBase.dll,System.Xaml.dll,System.Security.dll,System.Windows.Forms.dll,System.Drawing.dll,Accessibility.dll' @resources "$windows\*.cs" "$PSScriptRoot\Verify.cs" "$PSScriptRoot\DesktopFlowVerify.cs" "$PSScriptRoot\Private.cs" "$PSScriptRoot\Speed.cs" "$PSScriptRoot\VoiceFixture.cs" "$PSScriptRoot\KeyFixture.cs"
    if ($LASTEXITCODE) { throw "Flow build returned $LASTEXITCODE" }
    if($AutoLoop){ & $check --auto-loop }elseif($ApprovalHud){ & $check --approval-hints }else{ & $check }
    if ($LASTEXITCODE) { throw "Flow test returned $LASTEXITCODE" }
    return
}
if ($PrivateScroll -or $Private -or $PrivateTabs -or $PrivateVoice -or $PrivateKeys -or $PrivateGuide -or $PrivateTabChrome -or $PrivateDirtyTab) {
    if ($Browser) {throw 'Choose one browser test mode.'}
    $resources+="/define:FIELD_FIXTURE"
    $guardList=$ScrollList -in 'focusable','nested','links'
    if ($guardList) {
        $resources+='/define:SCROLL_LIST_GUARD'
        $resources+="$PSScriptRoot\ScrollListGuard.cs"
    }
    if ($ScrollSpeechPcm) {
        $resources+='/define:SCROLL_SPEECH'
        if ($ScrollTargets) {
            $resources+='/define:SCROLL_TARGETS'
            $resources+="/resource:$PSScriptRoot\scroll-pane-speech.tsv,ScrollSpeech"
            if ($ScrollNames) { $resources+="$PSScriptRoot\ScrollNamesVerify.cs" }
            else { $resources+="$PSScriptRoot\ScrollTargetsVerify.cs" }
        } elseif ($ScrollContinuations) {
            $resources+='/define:SCROLL_CONTINUATIONS'
            if ($ScrollReplacement) {$resources+='/define:SCROLL_REPLACEMENT'}
            $resources+="/resource:$PSScriptRoot\scroll-continuations.tsv,ScrollSpeech"
        } elseif ($ScrollPageSpeech) {
            $resources+='/define:SCROLL_PAGE_SPEECH'
            $resources+="/resource:$PSScriptRoot\scroll-page-speech.tsv,ScrollSpeech"
        } else {
            $resources+="/resource:$PSScriptRoot\scroll-speech.tsv,ScrollSpeech"
        }
        $resources+="$PSScriptRoot\ScrollSpeechVerify.cs"
    }
    $testExe=Join-Path $out 'Batto.Private.exe'
    $html=Join-Path $PSScriptRoot 'page.html'
    $fixture=[Text.Encoding]::UTF8.GetBytes([IO.File]::ReadAllText($html).Replace("`r`n","`n"))
    if ([BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash($fixture)).Replace('-','') -ne '0F6A9F7DA88E0B560D202549388C6643D16BACC5221FC92AF484E0846F0787C0') {throw 'Fixture mismatch'}
    Copy-Item -LiteralPath $html -Destination (Join-Path $out 'page.html')
    if($PrivateGuide){
        $guide=Join-Path $PSScriptRoot 'guide.html'
        $bytes=[Text.Encoding]::UTF8.GetBytes([IO.File]::ReadAllText($guide).Replace("`r`n","`n"))
        if([BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash($bytes)).Replace('-','') -ne '76D379B2697B7B15260A6DFCF07A838ACFDA86B36636E610D9ECA4ED413E5996'){throw 'Unexpected guide fixture'}
        [IO.File]::WriteAllBytes((Join-Path $out 'guide.html'),$bytes)
    }
    & "$fx\csc.exe" /nologo /optimize+ /platform:x64 /warnaserror+ /codepage:65001 /main:Private /r:System.Management.dll "/out:$testExe" "/lib:$fx\WPF" "/r:$voice" '/r:PresentationCore.dll,PresentationFramework.dll,WindowsBase.dll,System.Xaml.dll,System.Security.dll,System.Windows.Forms.dll,System.Drawing.dll,Accessibility.dll' @resources "$windows\*.cs" "$PSScriptRoot\Verify.cs" "$PSScriptRoot\Speed.cs" "$PSScriptRoot\Private.cs" "$PSScriptRoot\VoiceFixture.cs" "$PSScriptRoot\KeyFixture.cs" "$PSScriptRoot\FieldFixture.cs"
    if ($LASTEXITCODE) { throw "Private build returned $LASTEXITCODE" }
    $mode=if ($PrivateKeys) {'keys'} elseif ($PrivateVoice) {'voice'} elseif ($PrivateTabs) {'tabs'} else {'speed'}
    if($PrivateGuide){$mode='guide'}
    if($PrivateTabChrome -or $PrivateDirtyTab){
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'tabchrome.html') -Destination (Join-Path $out 'tabchrome.html')
        $mode=if($PrivateDirtyTab){'dirtytab'}else{'tabchrome'}
    }
    if($PrivateScroll){
        $html=Join-Path $PSScriptRoot 'scroll.html'
        $bytes=[Text.Encoding]::UTF8.GetBytes([IO.File]::ReadAllText($html).Replace("`r`n","`n"))
        if([BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash($bytes)).Replace('-','') -ne 'AEF855C13FD00E02082F5CBDDCC76E093304A47D85B351B1D1FAD54B1DED1F3D'){throw 'Scroll fixture mismatch'}
        Copy-Item -LiteralPath $html -Destination (Join-Path $out 'scroll.html')
        $mode='scroll'
        if ($ScrollList) {
            $page=[IO.File]::ReadAllText("$PSScriptRoot\scroll-list.html").Replace("`r`n","`n")
            $pin='D5F822CF8863AA98FDDA1B0888F76BF55F80053246BD680197EB63FD6AE95A92'
            if ($ScrollList -eq 'header') {
                $page=$page.Replace('data-layout="plain"','data-layout="header"')
                $pin='5D93ED47AB1EBD5324AB8D88EF7F7D0725E9DAF58919AA898FF62E8ABC06B75D'
            }
            if ($guardList) {
                $pins=@{
                    focusable='A06BE4B22D90A945063713EE0FABF53DBF2691536F8FB3AB5B0328CF8B5784BC'
                    nested='40601D113C73C4E0335CEC3A7AA38C43444667C0B0FD7121F8266E62DD522C6F'
                    links='EABBB3DE0CE46363BA056CD8F726785BA70C09EA669BEE514475F08B46C9C656'
                }
                $pin=$pins[$ScrollList]
                $page=[IO.File]::ReadAllText("$PSScriptRoot\scroll-list-guard.html").Replace("`r`n","`n")
                $page=$page.Replace('data-guard="focusable"',('data-guard="'+$ScrollList.ToLowerInvariant()+'"'))
            }
            $fixture=[Text.Encoding]::UTF8.GetBytes($page)
            if ([BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash($fixture)).Replace('-','') -ne $pin) {throw 'Scroll list fixture mismatch'}
            $listPage=$page
            [IO.File]::WriteAllBytes((Join-Path $out 'scroll.html'),$fixture)
        }
        if ($ScrollSpeechPcm) {
            # Start away from both boundaries, with an immobile navigation link.
            $page=[Text.Encoding]::UTF8.GetString($bytes).Replace('<main id=', '<a href="#story" style="position:fixed;left:8px;top:4px">Contents</a><main id=')
            # The browser can finish sizing its toolbar after the first layout.
            # Disable positioning at the first movement away from the start.
            $startup=[IO.File]::ReadAllText("$PSScriptRoot\scroll-start.js").Replace("`r`n","`n").TrimEnd()
            $fixture=[Text.Encoding]::UTF8.GetBytes($page.Replace('measure();',$startup))
            if ([BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash($fixture)).Replace('-','') -ne '876780FD40BDD3BF68663A34B46C2AF9358BFFBF86CA9F5D900EE4C3C2EAB21F') {throw 'Speech page mismatch'}
            if ($ScrollList) {
                $fixture=[Text.Encoding]::UTF8.GetBytes($listPage.Replace('measure();',$startup))
                if ([BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash($fixture)).Replace('-','') -ne '2F8B6D86E3637354EECB41028867B9688EA5D157CB86A2EAED1864F5F865CBCB') {throw 'Spoken list fixture mismatch'}
            }
            if ($ScrollReplacement) {
                $fixture=[Text.Encoding]::UTF8.GetBytes([IO.File]::ReadAllText("$PSScriptRoot\scroll-replacement.html").Replace("`r`n","`n"))
                if ([BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash($fixture)).Replace('-','') -ne '628D1A400259A659ED663C5FF4FEED9F8E142417A61F4A7C724B8746AC7A0172') {throw 'Replacement page mismatch'}
            }
            if ($ScrollTargets) {
                $fixture=[Text.Encoding]::UTF8.GetBytes([IO.File]::ReadAllText("$PSScriptRoot\scroll-targets.html").Replace("`r`n","`n"))
                if ([BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash($fixture)).Replace('-','') -ne '2B46DE6BB8FDCEFD68CB883CCEF598732AD30A930A522DBE9FB79D43FED29FD9') {throw 'Named pane page mismatch'}
            }
            if ($ScrollNames) {
                $fixture=[Text.Encoding]::UTF8.GetBytes([IO.File]::ReadAllText("$PSScriptRoot\scroll-names.html").Replace("`r`n","`n"))
                if ([BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash($fixture)).Replace('-','') -ne 'B1FAC05F7EAF484F5F27E6538A74B11DABFF0FACDA99AA387F66BB2675BF8A81') {throw 'Named scroll controls mismatch'}
            }
            [IO.File]::WriteAllBytes((Join-Path $out 'scroll.html'),$fixture)
            $oldPcm=$env:BATTO_FIXTURE_PCM
            $oldModel=$env:BATTO_FIXTURE_MODEL
            try {
                $env:BATTO_FIXTURE_PCM=(Get-Item -LiteralPath $ScrollSpeechPcm).FullName
                $env:BATTO_FIXTURE_MODEL=(Get-Item -LiteralPath $PinnedModelFolder).FullName
                & $testExe $PrivateBrowser $mode
                if ($LASTEXITCODE) {throw 'Spoken scroll checks failed'}
            } finally {
                $env:BATTO_FIXTURE_PCM=$oldPcm
                $env:BATTO_FIXTURE_MODEL=$oldModel
            }
            return
        }
    }
    & $testExe $PrivateBrowser $mode
    if ($LASTEXITCODE) { throw "Private test returned $LASTEXITCODE" }
    if ($PrivateScroll -and !$ScrollList) {
        # Keep the original layout and oracle. Only add a stationary first control.
        $variants=@(
            @{name='button';element='<button type="button" style="position:fixed;left:8px;top:4px">Contents</button>';hash='6BCAA857B0FACB6E295376DF76CA976CE10898696105235E9BF24D532107A3B6'}
            @{name='link';element='<a href="#story" style="position:fixed;left:8px;top:4px">Contents</a>';hash='737C2C5939CDDBB4B5D2929360D392E5BD295E95E0B83600D9819903CFB550CF'}
        )
        foreach ($v in $variants) {
            $fixed=Join-Path $out ('scroll-fixed-'+$v.name)
            New-Item -ItemType Directory -Force -Path $fixed | Out-Null
            $page=[Text.Encoding]::UTF8.GetString($bytes).Replace('<main id=', ($v.element+'<main id='))
            $fixture=[Text.Encoding]::UTF8.GetBytes($page)
            if ([BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash($fixture)).Replace('-','') -ne $v.hash) {throw 'Fixed control fixture mismatch'}
            [IO.File]::WriteAllBytes((Join-Path $fixed 'scroll.html'),$fixture)
            $fixedExe=Join-Path $fixed 'Batto.Private.exe'
            Copy-Item -LiteralPath $testExe -Destination $fixedExe
            & $fixedExe $PrivateBrowser scroll
            if ($LASTEXITCODE) { throw "Fixed $($v.name) test returned $LASTEXITCODE" }
        }
    }
    return
}
if ($Speed -or $BuildSpeed) {
    $speedExe=if ($Batch) {Join-Path $out 'Batto.Batch.exe'} else {Join-Path $out 'Batto.Speed.exe'}
    $defines=if ($Batch) { '/define:BASELINE' } else { '/define:STREAM' }
    & "$fx\csc.exe" $defines /nologo /optimize+ /platform:x64 /warnaserror+ /codepage:65001 /main:Speed "/out:$speedExe" "/lib:$fx\WPF" "/r:$voice" '/r:PresentationCore.dll,PresentationFramework.dll,WindowsBase.dll,System.Xaml.dll,System.Security.dll,System.Windows.Forms.dll,System.Drawing.dll,Accessibility.dll' @resources "$windows\*.cs" "$PSScriptRoot\Verify.cs" "$PSScriptRoot\Speed.cs"
    if ($LASTEXITCODE) { throw "Speed build returned $LASTEXITCODE" }
    if ($BuildSpeed) {return}
    & $speedExe
    if ($LASTEXITCODE) { throw "Speed run returned $LASTEXITCODE" }
    return
}
& "$fx\csc.exe" /nologo /optimize+ /platform:x64 /warnaserror+ /codepage:65001 /main:Verify "/out:$exe" "/lib:$fx\WPF" "/r:$voice" '/r:PresentationCore.dll,PresentationFramework.dll,WindowsBase.dll,System.Xaml.dll,System.Security.dll,System.Windows.Forms.dll,System.Drawing.dll,Accessibility.dll' @resources "$windows\*.cs" "$PSScriptRoot\Verify.cs"
if ($LASTEXITCODE) { throw "Build returned $LASTEXITCODE" }
if ($Samples) { & $exe samples } elseif ($Vad) { & $exe vad } elseif ($ApprovalSpeech) { & $exe confirmation-speech } elseif ($AppSpeech) { & $exe app-speech } elseif ($Speech) { & $exe speech } else { & $exe }
if ($LASTEXITCODE) { throw "Tests returned $LASTEXITCODE" }
if ($Browser) {
    & "$fx\csc.exe" /nologo /optimize+ /platform:x64 /warnaserror+ /codepage:65001 /main:Fixture "/out:$out\Batto.Fixture.exe" "/lib:$fx\WPF" "/r:$voice" '/r:PresentationCore.dll,PresentationFramework.dll,WindowsBase.dll,System.Xaml.dll,System.Security.dll,System.Windows.Forms.dll,System.Drawing.dll,Accessibility.dll' @resources "$windows\*.cs" "$PSScriptRoot\Verify.cs" "$PSScriptRoot\Fixture.cs"
    if ($LASTEXITCODE) { throw "Fixture build returned $LASTEXITCODE" }
    & node "$PSScriptRoot\browser.cjs"
    if ($LASTEXITCODE) { throw "Browser checks returned $LASTEXITCODE" }
}
