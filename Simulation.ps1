# This test only ever uses the in-memory fake keys and a per-run test directory.
$files=@()
foreach($name in 'Package.cs','Legacy.cs','Maintenance.cs','Home.cs'){
    $text=Get-Content -LiteralPath (Join-Path $directory $name) -Raw -Encoding utf8
    $text=$text.Replace('RegistryKey','FakeKey')
    $text=$text.Replace('string dir=Environment.GetFolderPath(x86?Environment.SpecialFolder.ProgramFilesX86:Environment.SpecialFolder.ProgramFiles);','string dir=Path.Combine(FakeKey.Folder,x86?"32":"64");')
    $text=$text.Replace('Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)','Path.Combine(FakeKey.Folder,"app")').Replace('Environment.GetFolderPath(Environment.SpecialFolder.Programs)','Path.Combine(FakeKey.Folder,"menu")')
    if($text.Contains('SpecialFolder.LocalApplicationData') -or $text.Contains('SpecialFolder.Program') -or $text.Contains('RegistryKey')){throw 'unsafe simulation paths'}
    $file=Join-Path $qa ('Mock'+$name)
    Set-Content -LiteralPath $file -Value $text -Encoding utf8BOM
    $files+=$file
}
& "$net\csc.exe" /nologo /codepage:65001 /platform:x64 /target:exe /define:FIXTURE "/out:$qa\Simulation.exe" $refs $emb $files .\Simulation.cs
if($LASTEXITCODE){throw 'Simulation build failed'}
& "$qa\Simulation.exe"
if($LASTEXITCODE){throw 'Simulation unsuccessful'}
