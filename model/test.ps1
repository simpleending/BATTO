param([Parameter(Mandatory=$true)][string]$Package)
$ErrorActionPreference='Stop'
# Use Windows PowerShell 5.1 for the same .NET Framework as the app.
$file=(Resolve-Path -LiteralPath (Join-Path $Package 'Batto.Windows.exe')).Path
$test=Join-Path $Package ('Check-'+[guid]::NewGuid().ToString('N')+'.exe')
$fx="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$source=Join-Path $PSScriptRoot 'test.cs'
& "$fx\csc.exe" /nologo /platform:x64 "/out:$test" $source
if($LASTEXITCODE){throw 'Test compilation failed'}
try {
    & $test $file
    if($LASTEXITCODE){throw 'Packaged inference checks failed'}
} finally { Remove-Item -LiteralPath $test }
