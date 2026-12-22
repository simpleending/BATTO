param([Parameter(Mandatory=$true)][string]$BundleSource,[Parameter(Mandatory=$true)][string]$Destination)
# Offline-only package operation. Inputs are reviewed binaries/model produced or fetched separately.
$ErrorActionPreference='Stop'
$pin=[ordered]@{
  'ggml-base.en.bin'=@(147964211,'a03779c86df3323075f5e796cb2ce5029f00ec8869eee3fdfb897afe36c6d002')
  'batto-stt-worker.exe'=@(1839104,'328b25a0b0b81235a6bfbed83f66a618224335d26fb8c4b29660c63ff996fd4c')
  'batto-stt-worker-avx2.exe'=@(1877504,'ef00f01a5ae1e4d416c3e50e1e58fde98a809f024390a0ce9806d27e191e15a9')
}
$source=(Get-Item -LiteralPath $BundleSource).FullName;$destinationFull=[IO.Path]::GetFullPath($Destination)
if(Test-Path -LiteralPath $destinationFull){throw 'Choose a new empty destination for Speech. Existing files are never overwritten.'}
function Verify([string]$file,[array]$spec){
 $item=Get-Item -LiteralPath $file;if($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or $item.Length -ne $spec[0] -or (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ine $spec[1]){throw "Wrong speech artifact: $($item.Name)"}
}
foreach($entry in $pin.GetEnumerator()){Verify (Join-Path $source $entry.Key) $entry.Value}
$null=[IO.Directory]::CreateDirectory($destinationFull)
foreach($entry in $pin.GetEnumerator()){
 $dest=Join-Path $destinationFull $entry.Key
 [IO.File]::Copy((Join-Path $source $entry.Key),$dest,$false)
 Verify $dest $entry.Value
}
foreach($rel in @('NOTICE.txt','licenses/OpenAI-Whisper-MIT.txt','licenses/whisper.cpp-and-ggml-MIT.txt','licenses/YaRN-MIT.txt')){
 $in=Join-Path $PSScriptRoot $rel;$to=Join-Path $destinationFull $rel
 $null=[IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($to))
 [IO.File]::Copy($in,$to,$false)
 if((Get-FileHash -LiteralPath $to).Hash -ne (Get-FileHash -LiteralPath $in).Hash){throw 'Notice copy mismatch'}
}
Write-Output 'Verified both native workers, local model and notices. No network or runtime installation was used.'
