#requires -Version 7.0
param(
    [string] $Zig = "zig",
    [switch] $Test,
    [switch] $RimeTest
)
$ErrorActionPreference = 'Stop'
if (!$IsWindows -or ![Environment]::Is64BitProcess) { throw 'Use PowerShell 7 x64 on Windows.' }
$zigPath = (Get-Command $Zig -CommandType Application -ErrorAction Stop | Select-Object -First 1).Source
if ((& $zigPath version) -ne '0.14.1') { throw 'Use Zig 0.14.1.' }
$oldGlobal = $env:ZIG_GLOBAL_CACHE_DIR
$oldLocal = $env:ZIG_LOCAL_CACHE_DIR
Push-Location -LiteralPath $PSScriptRoot
try {
    $directory = (Resolve-Path .\ScrollIME).ProviderPath
    $out = (New-Item -ItemType Directory -Force -Path .\out).FullName
    $qa = (New-Item -ItemType Directory -Force -Path .\out\qa).FullName
    $dest = (New-Item -ItemType Directory -Force -Path .\out\components).FullName
    $env:ZIG_GLOBAL_CACHE_DIR = Join-Path $out 'zig-cache'
    $env:ZIG_LOCAL_CACHE_DIR = Join-Path $out 'zig-local'
    $net = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
    $x86 = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319'
    $refs = @('System','System.Core','System.Xaml','System.Drawing','System.Windows.Forms','WPF\WindowsBase','WPF\PresentationCore','WPF\PresentationFramework') | ForEach-Object { '/reference:'+(Join-Path $net ($_+'.dll')) }
    $cs = @('/nologo','/platform:x64','/codepage:65001','/optimize+',"/win32icon:$directory\ScrollLab.ico","/win32manifest:$directory\ScrollLab.manifest","/resource:$directory\logo.png,logo.png") + $refs
    $native = @('-std=c++17','-O2','-Wno-dll-attribute-on-redeclaration','-fno-exceptions','-fno-rtti','-nostdinc++','-nostdlib++','-s',"-I$directory")
    $libs = @('-lgdi32','-luser32','-ladvapi32','-lole32','-loleaut32','-luuid')
    foreach ($bits in 64,32) {
        $cpu = if ($bits -eq 64) { 'x86_64' } else { 'x86' }
        $extra = @()
        if ($bits -eq 32) { $extra += '.\ScrollIME\win32.def' }
        Write-Host "Building $bits-bit TSF component and probe"
        & $zigPath cc -target "$cpu-windows-gnu" @native -fvisibility=hidden -shared .\ScrollIME\Tip.cpp @extra @libs -o "$dest\Scroll$bits.dll"
        if ($LASTEXITCODE) { throw "TSF build failed ($bits)" }
        $arch = if ($bits -eq 64) { 'x64' } else { 'x86' }
        $compiler = if ($bits -eq 64) { "$net\csc.exe" } else { "$x86\csc.exe" }
        & $compiler /nologo /target:winexe /codepage:65001 "/platform:$arch" /optimize+ "/win32icon:$directory\ScrollLab.ico" "/out:$dest\Probe$bits.exe" "$directory\Peer.cs"
        if ($LASTEXITCODE) { throw "Probe build failed ($bits)" }
    }
    $hostFiles = @('Profile.cs','Rime.cs','Strip.cs','Roll.cs','Host.cs','Server.cs','Prefs.cs','Terms.cs','Checks.cs','Preview.cs') | ForEach-Object {Join-Path $directory $_}
    & "$net\csc.exe" @cs /target:winexe "/out:$dest\ScrollHost.exe" @hostFiles
    if ($LASTEXITCODE) { throw 'Host build failed' }

    # Bind the elevated helper to this build's actual 32-bit DLL.
    $digest = (Get-FileHash "$dest\Scroll32.dll" -Algorithm SHA256).Hash
    $bridge = Get-Content -Raw -Encoding utf8 "$directory\Bridge32.cs"
    if (($bridge.Split('__SCROLL32_SHA256__').Length -ne 2) -or ($digest -notmatch '^[A-F0-9]{64}$')) { throw 'Invalid bridge template' }
    $bridge.Replace('__SCROLL32_SHA256__',$digest) | Set-Content -Encoding utf8 "$qa\Bridge32.cs"
    & "$x86\csc.exe" /nologo /target:winexe /platform:x86 /codepage:65001 /optimize+ "/out:$qa\Bridge32.exe" "$qa\Bridge32.cs"
    if ($LASTEXITCODE) { throw 'Bridge build failed' }
    $emb = @('Scroll32.dll','Scroll64.dll','ScrollHost.exe','Probe32.exe','Probe64.exe') | ForEach-Object {"/resource:$dest\$_,$_"}
    $emb += "/resource:$qa\Bridge32.exe,Bridge32.exe"
    $mgr = @('Package.cs','Legacy.cs','Maintenance.cs','Manage.cs','Practice.cs','Home.cs','Dashboard.cs','Prefs.cs') | ForEach-Object {Join-Path $directory $_}
    & "$net\csc.exe" @cs /target:winexe "/out:$out\ScrollPinyin.exe" @emb @mgr
    if ($LASTEXITCODE) { throw 'Manager build failed' }
    Write-Host "Built $out\ScrollPinyin.exe"
    if ($Test) {
        foreach ($cpu in 'x86_64','x86') {
            foreach ($suite in 'ModesTest','IndicatorTest') {
                $exe = Join-Path $qa "$suite-$cpu.exe"
                & $zigPath cc -target "$cpu-windows-gnu" @native "$directory\$suite.cpp" @libs -o $exe
                if ($LASTEXITCODE) { throw "$suite compile failed ($cpu)" }
                & $exe
                if ($LASTEXITCODE) { throw "$suite failed ($cpu, $LASTEXITCODE)" }
            }
        }
        . .\Simulation.ps1
        & .\tests\candidates.ps1
    }
    if ($RimeTest) {
        & "$net\csc.exe" @cs /target:exe /define:LAB "/out:$dest\TestHost.exe" @hostFiles
        if ($LASTEXITCODE) { throw 'Test host build failed' }
        & "$dest\TestHost.exe" --terms
        if ($LASTEXITCODE) { throw "Rime tests failed ($LASTEXITCODE)" }
    }
} finally {
    $env:ZIG_GLOBAL_CACHE_DIR = $oldGlobal
    $env:ZIG_LOCAL_CACHE_DIR = $oldLocal
    Pop-Location
}
