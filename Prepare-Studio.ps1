param([string]$Launcher="$env:APPDATA\XIVLauncherCN")
$ErrorActionPreference='Stop'
$bin=Join-Path $PSScriptRoot 'bin'
$orig=Join-Path $Launcher 'installedPlugins\XivMediaPlayer\0.1.7.6'
$deps=Join-Path $Launcher 'pluginConfigs\XivMediaPlayer\Dependencies'
foreach($item in @("$bin\XivCircleStudio.dll","$orig\yt-dlp.exe","$orig\ffmpeg.exe","$deps\cef\libcef.dll","$deps\libvlc\win-x64\libvlc.dll")){
 if(!(Test-Path -LiteralPath $item)){throw "Missing file: $item"}
}
Get-ChildItem $orig -File -Filter *.dll |Where-Object Name -notin @('XivMediaPlayer.dll','MediaPlayerCore.dll','Newtonsoft.Json.dll')|Copy-Item -Destination $bin -Force
foreach($f in 'yt-dlp.exe','ffmpeg.exe','deno.exe'){if(Test-Path "$orig\$f"){Copy-Item "$orig\$f" $bin -Force}}
foreach($dir in 'cef','libvlc\win-x64','yt-dlp-plugins'){New-Item -ItemType Directory -Path "$bin\$dir" -Force|Out-Null}
Get-ChildItem "$deps\cef" -File |Where-Object Extension -in @('.dll','.exe','.pak','.json','.dat','.bin')|Copy-Item -Destination "$bin\cef" -Force
Copy-Item "$deps\cef\locales" "$bin\cef" -Recurse -Force
Copy-Item "$deps\libvlc\win-x64\*" "$bin\libvlc\win-x64" -Recurse -Force
if(Test-Path "$orig\yt-dlp-plugins\bgutil-ytdlp-pot-provider.zip"){Copy-Item "$orig\yt-dlp-plugins\bgutil-ytdlp-pot-provider.zip" "$bin\yt-dlp-plugins" -Force}
Write-Output "Ready: $bin\XivCircleStudio.dll"
