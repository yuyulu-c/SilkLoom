param([string]$Managed, [string]$BepInEx)
$ErrorActionPreference = "Stop"
$src=$PSScriptRoot
$out=[IO.Directory]::CreateDirectory((Join-Path $src '../miaomiaoSilkSong')).FullName
$sdk=(dotnet --list-sdks | Select-Object -Last 1)
if ($sdk -notmatch '^(\S+) \[(.+)\]') { throw "Install .NET SDK." }
$csc=Join-Path $Matches[2] "$($Matches[1])/Roslyn/bincore/csc.dll"
$fw=Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$refs=@('mscorlib','System','System.Core','System.Web.Extensions','System.Xml','System.Xaml','System.Windows.Forms','WPF/PresentationFramework','WPF/PresentationCore','WPF/WindowsBase') | ForEach-Object { "/r:$fw/$_.dll" }
$common=@('/nologo','/noconfig','/nostdlib+','/optimize+','/codepage:65001','/deterministic')
dotnet $csc @common @refs /t:exe "/out:$src/Icon.exe" "$src/Icon.cs"
if ($LASTEXITCODE) {throw 'Icon build failed'}
& "$src/Icon.exe" "$src/SilkLoom.ico"
if ($LASTEXITCODE) {throw 'Icon generation failed'}
dotnet $csc @common @refs /t:winexe "/out:$out/miaomiaoSilkSong.exe" "/win32icon:$src/SilkLoom.ico" "/resource:$src/Main.xaml,Main.xaml" "$src/Progress.cs" "$src/Save.cs" "$src/Recovery.cs" "$src/Catalog.cs" "$src/Client.cs" "$src/Misc.cs" "$src/Extras.cs" "/resource:$src/Journal.txt,Journal.txt" "/resource:$src/Collections.txt,Collections.txt" "$src/Live.cs" "$src/Bridge.cs" "$src/Version.cs" "/r:$fw/System.IO.Compression.dll" "$src/Packages.cs" "$src/Updates.cs"
if ($LASTEXITCODE) {throw 'Client build failed'}
$manual = [string]::Concat([char[]](0x4f7f,0x7528,0x8bf4,0x660e)) + '.txt'
Copy-Item -LiteralPath (Join-Path $src '../README.md') -Destination (Join-Path $out $manual)
Copy-Item -LiteralPath (Join-Path $src '../CHANGELOG.md') -Destination $out
if($Managed -and $BepInEx) {
    $plugin=[IO.Directory]::CreateDirectory((Join-Path $out 'Optional/BepInEx/plugins')).FullName
    $grefs=@('mscorlib','System','System.Core','UnityEngine','UnityEngine.CoreModule','UnityEngine.Physics2DModule','Unity.InputSystem','PlayMaker','UnityEngine.AudioModule','Assembly-CSharp','netstandard') | ForEach-Object {"/r:$Managed/$_.dll"}
    $harmony=Join-Path (Split-Path -Parent $BepInEx) '0Harmony.dll'
    dotnet $csc @common @grefs "/r:$harmony" "$src/Effects.cs" "$src/Extras.cs" "/r:$BepInEx" /t:library "$src/Online.cs" "$src/Progress.cs" "/resource:$src/Journal.txt,Journal.txt" "/resource:$src/Collections.txt,Collections.txt" "/out:$plugin/SilkLoom.Keeper.dll" "$src/Catalog.cs" "$src/Keeper.cs" "$src/Runtime.cs" "$src/Bridge.cs" "$src/Version.cs"
    if ($LASTEXITCODE) {throw 'Plugin build failed'}
}
