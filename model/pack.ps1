# Run explicitly on Windows x64. The ordinary Cargo build never downloads a model.
param([string]$Zig='zig', [string]$Cache, [string]$Output)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
if(!$Cache){$Cache=Join-Path $root 'target\needle-cache'}
if(!$Output){$Output=Join-Path $root 'target\package'}
$Cache=[IO.Path]::GetFullPath($Cache)
$Output=[IO.Path]::GetFullPath($Output)
if(Test-Path -LiteralPath $Output){throw 'Choose a new, empty output path'}
$Zig=(Get-Command $Zig -CommandType Application).Source
if((& $Zig version) -ne '0.16.0'){throw 'Use Zig 0.16.0 for the Cactus Windows library'}
$runtime='https://huggingface.co/Cactus-Compute/cactus/resolve/d5ad8824d2f5305114f9b2eceb1e7c682b4edfc1/releases/4.2.2/windows-x86_64'
$weights='https://huggingface.co/Cactus-Compute/needle3/resolve/c95d25b4efa1e9601e785d92438e4ade0dbddbf8'
New-Item -ItemType Directory -Force -Path $Cache | Out-Null
function Get-PinnedFile($base,$name,$hash) {
    $file=Join-Path $Cache $name
    if(!(Test-Path -LiteralPath $file)){Invoke-WebRequest -Uri "$base/$name" -OutFile $file}
    if((Get-FileHash -LiteralPath $file).Hash -ne $hash){throw "Unexpected $name in $Cache"}
}
Get-PinnedFile $runtime 'cactus.h' '79d1afac0ae2945590b55253de71a69c4e8ac79bd4e7d5d53bafd4ece36bab1b'
Get-PinnedFile $runtime 'libcactus.a' '04ae67ce862fbace794087689d8fb8d6e1b28a36cabf3eada39948cc3c902c4d'
Get-PinnedFile $weights 'needle3.cact' 'c9d915eca282ed42d1a09b143b592adb4cc6744ffe2d294adf5cfc5548170c38'
Get-PinnedFile $weights 'LICENSE' 'cfc7749b96f63bd31c3c42b5c471bf756814053e847c10f3eb003417bc523d30'
$potion='https://huggingface.co/minishlab/potion-base-8M/resolve/bf8b056651a2c21b8d2565580b8569da283cab23'
Get-PinnedFile $potion 'model.safetensors' 'F65D0F325FAADC1E121C319E2FAA41170D3FA07D8C89ABD48CA5358D9A223DE2'
Get-PinnedFile $potion 'vocab.txt' '1394523A67DDD404A825428018C0582A6998BCFA044ECBCBF1F4D71ADB94C61C'
$intentDir=Join-Path $Output 'Intent'
New-Item -ItemType Directory -Path $intentDir | Out-Null
$intent=Join-Path $intentDir 'Batto.Intent.exe'
$oldDirectory=$env:BATTO_MODEL_DIR
try {
    $env:BATTO_MODEL_DIR=$Cache
    rustc --edition=2021 -O -C strip=symbols -C debuginfo=0 "$PSScriptRoot\intent.rs" -o $intent
    if($LASTEXITCODE){throw 'Intent helper failed to build'}
    Copy-Item -LiteralPath "$PSScriptRoot\Intent-LICENSE.txt" -Destination $intentDir
} finally {
    $env:BATTO_MODEL_DIR=$oldDirectory
}
$dir=Join-Path $Output 'Needle'
$runner=Join-Path $dir 'Batto.Needle.exe'
New-Item -ItemType Directory -Path $dir | Out-Null
& $Zig c++ -target x86_64-windows-gnu -O2 -Wno-nullability-completeness -s -std=c++17 "-I$Cache" "$PSScriptRoot\suggest.cpp" "$Cache\libcactus.a" -o $runner -lws2_32 -lbcrypt
if($LASTEXITCODE){throw 'Needle helper failed to build'}
Copy-Item -LiteralPath "$Cache\needle3.cact","$Cache\LICENSE" -Destination $dir
$base=Split-Path -Parent $Zig
foreach($lib in 'libcxx','libcxxabi','libunwind'){
    Copy-Item -LiteralPath "$base\lib\$lib\LICENSE.TXT" -Destination "$dir\$lib.txt"
}
Copy-Item -LiteralPath "$base\lib\libc\mingw\COPYING" -Destination "$dir\mingw.txt"
Copy-Item -LiteralPath "$base\LICENSE" -Destination "$dir\zig.txt"
Copy-Item -LiteralPath "$root\LICENSE","$root\THIRD_PARTY.md" -Destination $Output
$oldIntent=$env:BATTO_INTENT_SHA256
$oldPin=$env:BATTO_NEEDLE_SHA256
$oldTarget=$env:CARGO_TARGET_DIR
Push-Location $root
try {
    $env:BATTO_INTENT_SHA256=(Get-FileHash $intent).Hash
    $env:BATTO_NEEDLE_SHA256=(Get-FileHash $runner).Hash
    $env:CARGO_TARGET_DIR=Join-Path $Cache 'build'
    cargo build --locked --offline -j1 --release
    if($LASTEXITCODE){throw 'Launcher build failed'}
    $files=@(Get-ChildItem "$env:CARGO_TARGET_DIR\release\build" -Recurse -Filter Batto.Windows.exe)
    if($files.Count -ne 1){throw 'Expected exactly one native build. Use a fresh cache.'}
    Copy-Item -LiteralPath $files[0].FullName -Destination $Output
} finally {
    Pop-Location
    $env:BATTO_INTENT_SHA256=$oldIntent
    $env:BATTO_NEEDLE_SHA256=$oldPin
    $env:CARGO_TARGET_DIR=$oldTarget
}
