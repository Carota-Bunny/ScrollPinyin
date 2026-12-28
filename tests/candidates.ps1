#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$out = (New-Item -ItemType Directory -Force -Path (Join-Path $root 'out\demo')).FullName
$net = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$refs = @('System','System.Core','System.Xaml','WPF\WindowsBase','WPF\PresentationCore','WPF\PresentationFramework') | ForEach-Object { '/reference:'+(Join-Path $net ($_+'.dll')) }
$files = @('Roll.cs','Strip.cs','Prefs.cs','Terms.cs') | ForEach-Object {Join-Path $root "ScrollIME\$_"}
& "$net\csc.exe" /nologo /target:exe /codepage:65001 /platform:x64 /optimize+ "/out:$out\Candidates.exe" @refs @files "$PSScriptRoot\Candidates.cs"
if ($LASTEXITCODE) { throw 'Cannot compile the candidate test.' }
Set-Content -Path "$out\fixture.yaml" -Encoding utf8 -Value 'style: {}'
& "$out\Candidates.exe" "$out\fixture.yaml" "$out\candidates.png"
if ($LASTEXITCODE) { throw "Candidate test failed ($LASTEXITCODE)." }
