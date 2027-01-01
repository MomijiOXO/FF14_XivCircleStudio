param([string]$Compiler,[string]$Hooks="$env:APPDATA\XIVLauncherCN\addon\Hooks\dev")
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
if(!$Compiler){$sdk=dotnet --list-sdks|Select-Object -Last 1;if($sdk -match '^(\S+) \[(.+)\]'){$Compiler=Join-Path $Matches[2] "$($Matches[1])\Roslyn\bincore\csc.dll"}else{throw 'Install .NET SDK 10'}}
$rt=(Get-ChildItem "$env:ProgramFiles\dotnet\shared\Microsoft.NETCore.App\10.0.*"|Sort-Object {[version]$_.Name}|Select-Object -Last 1).FullName
$refs=Get-ChildItem "$rt\*.dll"|Where-Object {$_.Name -match '^(System\.|netstandard|mscorlib|Microsoft\.CSharp|Microsoft\.Win32)' -and $_.Name -notmatch 'Native|System.IO.Compression.Native'}|ForEach-Object {"/r:$($_.FullName)"}
$extra='Dalamud','Dalamud.Bindings.ImGui','FFXIVClientStructs','InteropGenerator.Runtime','Newtonsoft.Json','TerraFX.Interop.Windows','Lumina','Lumina.Excel'|ForEach-Object {"/r:$Hooks\$_.dll"}
$orig=Join-Path $env:APPDATA "XIVLauncherCN\installedPlugins\XivMediaPlayer\0.1.7.6"
$desk=(Get-ChildItem "$env:ProgramFiles\dotnet\shared\Microsoft.WindowsDesktop.App\10.0.*"|Sort-Object {[version]$_.Name}|Select-Object -Last 1).FullName
$libs=Get-ChildItem "$orig\*.dll"|Where-Object {$_.Name -notin @('XivMediaPlayer.dll','Newtonsoft.Json.dll','vulkan-1.dll','MediaPlayerCore.dll')}
$extra+=@($libs|ForEach-Object {"/r:$($_.FullName)"})
$extra+=@('System.Windows.Forms','System.Windows.Forms.Primitives','System.Drawing.Common','Microsoft.Win32.SystemEvents','System.Private.Windows.Core','System.Private.Windows.GdiPlus'|ForEach-Object {"/r:$desk\$_.dll"})
$all=@(Get-ChildItem up -Recurse -Filter '*.cs'|Where-Object Name -notin @('ControllerService.cs','EmulationClient.cs','DiscordAuthClient.cs','WatchPartyWindow.cs','script.cs','Scratch.cs') |ForEach-Object FullName)
New-Item -Force -Type Directory bin/worker|Out-Null
$qr=Join-Path $PSScriptRoot 'bin\QRCoder.nupkg'
if(!(Test-Path $qr)){Invoke-WebRequest -UseBasicParsing https://api.nuget.org/v3-flatcontainer/qrcoder/1.6.0/qrcoder.1.6.0.nupkg -OutFile $qr}
if((Get-FileHash $qr).Hash -ne 'D84BFFE9DECF1FA2B8755610407959F998209029C3B6B95A1B282CEB9983A36F'){throw 'Invalid QRCoder package'}
Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive=[IO.Compression.ZipFile]::OpenRead($qr)
try{[IO.Compression.ZipFileExtensions]::ExtractToFile($archive.GetEntry('lib/net6.0/QRCoder.dll'),(Join-Path $PSScriptRoot 'bin\QRCoder.dll'),$true)}finally{$archive.Dispose()}
Copy-Item QRCoder-LICENSE.txt bin/
$extra+="/r:bin/QRCoder.dll"
$extra+="/r:$desk\System.Security.Cryptography.ProtectedData.dll"
dotnet $Compiler /nologo /unsafe /optimize /platform:x64 /target:exe /out:bin/worker/CirclePlayer.dll $refs src/Player.cs src/IwaraInput.cs core/YtDlp/MediaProxy.cs
if($LASTEXITCODE){throw 'Player build failed'}
$cef="$env:APPDATA\XIVLauncherCN\pluginConfigs\XivMediaPlayer\Dependencies\cef"
$cefrefs='CefSharp','CefSharp.Core','CefSharp.OffScreen'|ForEach-Object {"/r:$cef\$_.dll"}
$core=@(Get-ChildItem core -Recurse -Filter '*.cs'|ForEach-Object FullName)
dotnet $Compiler /nologo /unsafe /optimize /platform:x64 /target:library /nullable:enable /out:bin/MediaPlayerCore.dll $refs $extra $cefrefs $core
if($LASTEXITCODE){throw 'Core build failed'}
$extra+="/r:bin/MediaPlayerCore.dll"
dotnet $Compiler /nologo /unsafe /optimize /platform:x64 /target:library /nowarn:8632,0618,0649,0169,0414,1998,4014 /out:bin/XivCircleStudio.dll $refs $extra src/Plugin.cs $all
if($LASTEXITCODE){throw 'Plugin build failed'}
Copy-Item src/XivCircle.json bin/XivCircleStudio.json
Copy-Item src/CirclePlayer.runtimeconfig.json bin/worker





