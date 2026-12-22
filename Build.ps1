$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
New-Item -ItemType Directory -Path bin,dist -Force | Out-Null
$nsis=Join-Path $PSScriptRoot 'tools\nsis-3.13\makensis.exe'
if(!(Test-Path $nsis)){
    $nsis=(Get-Command makensis.exe -ErrorAction SilentlyContinue).Source
    if(!$nsis){throw 'Place NSIS 3.13 in tools\nsis-3.13 or add makensis.exe to PATH.'}
}
$fx="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
if((Get-FileHash src/VirtualDesktopAccessor.dll).Hash -ne '8740C572A1C000E3B87FFEB1E4C397EAE9AF3BD4A2ABDC3BCFFACAB4493F8FF5'){throw 'Unexpected VirtualDesktopAccessor DLL'}
$refs=@('/nologo','/optimize+','/platform:x64','/codepage:65001','/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/r:System.Web.Extensions.dll',"/r:$fx\WPF\UIAutomationClient.dll","/r:$fx\WPF\UIAutomationTypes.dll","/r:$fx\WPF\WindowsBase.dll")
& "$fx\csc.exe" @refs /target:library /out:bin\SessionAccess.dll src\SessionAccess.cs src\LayoutNative.cs src\MonitorMap.cs
if($LASTEXITCODE){throw 'DLL build error'}
foreach($name in 'CodexLayout','SessionTracker'){
 $file=if($name -eq 'CodexLayout'){'CodexLayoutLauncher'}else{$name}
 & "$fx\csc.exe" @refs /target:winexe /r:bin\SessionAccess.dll /win32icon:src\CodexLayout.ico "/out:bin\$name.exe" "src\$file.cs"
 if($LASTEXITCODE){throw "$file build error"}
}
foreach($file in 'CodexLayout.ico','Restore-SavedLayout.ps1','VirtualDesktopAccessor.dll','VirtualDesktopAccessor-LICENSE.txt','saved-layout.json','사용법.txt'){Copy-Item -LiteralPath "src\$file" -Destination bin -Force}
& $nsis /V2 .\Widget.nsi
if($LASTEXITCODE){throw 'Installer build error'}
Get-FileHash dist/CodexLayout-Setup.exe

