param([string]$Game=(Resolve-Path (Join-Path $PSScriptRoot '../..')).Path)
$ErrorActionPreference='Stop'
$root=(Resolve-Path (Join-Path $PSScriptRoot '..')).Path
& (Join-Path $PSScriptRoot 'build.ps1') -Managed (Join-Path $Game 'Hollow Knight Silksong_Data/Managed') -BepInEx (Join-Path $Game 'BepInEx/core/BepInEx.dll')
$bin=Join-Path $root 'miaomiaoSilkSong'
$plugin='Optional/BepInEx/plugins/SilkLoom.Keeper.dll'
$version=[Reflection.AssemblyName]::GetAssemblyName((Join-Path $bin 'miaomiaoSilkSong.exe')).Version
if ([Reflection.AssemblyName]::GetAssemblyName((Join-Path $bin $plugin)).Version -ne $version) {throw 'Keeper version mismatch'}
$dist=[IO.Directory]::CreateDirectory((Join-Path $root 'dist')).FullName
$zip=Join-Path $dist ("miaomiaoSilkSong-v"+$version.ToString(3)+"-win-x64.zip")
if ((Test-Path -LiteralPath $zip) -or (Test-Path -LiteralPath "$zip.sha256")) {throw "Release already exists: $zip"}
$manual=[string]::Concat([char[]](0x4f7f,0x7528,0x8bf4,0x660e))+'.txt'
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive=[IO.Compression.ZipFile]::Open($zip,[IO.Compression.ZipArchiveMode]::Create)
try {
    foreach($file in @('miaomiaoSilkSong.exe',$plugin,$manual,'CHANGELOG.md')) {
        [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive,(Join-Path $bin $file),"miaomiaoSilkSong/$file")
    }
} finally { $archive.Dispose() }
$hash=(Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash
[IO.File]::WriteAllText("$zip.sha256",$hash,[Text.Encoding]::ASCII)
Write-Output $zip
Write-Output "SHA256 $hash"
