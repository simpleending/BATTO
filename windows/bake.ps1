param([Parameter(Mandatory=$true)][string]$Out)
$ErrorActionPreference='Stop'
$tool=Join-Path $Out 'optics.exe'
& rustc --edition=2021 -C opt-level=2 -C debuginfo=0 "$PSScriptRoot\optics.rs" -o $tool
if($LASTEXITCODE){throw 'Cannot compile lens generator'}
& $tool $Out
if($LASTEXITCODE){throw 'Lens verification failed'}
# Standard Deflate streams are read in-process by .NET Framework, one per surface.
foreach($surface in 'Panel','Dialog','Pill','Note'){
    foreach($theme in 'Day','Night'){
        $base=Join-Path $Out "$surface$theme"
        $file=[IO.File]::Create("$base.deflate")
        try {
            $zip=[IO.Compression.DeflateStream]::new($file,[IO.Compression.CompressionMode]::Compress)
            try {
                $bytes=[IO.File]::ReadAllBytes("$base.bgra")
                $zip.Write($bytes,0,$bytes.Length)
            } finally {$zip.Dispose()}
        } finally {$file.Dispose()}
    }
}
