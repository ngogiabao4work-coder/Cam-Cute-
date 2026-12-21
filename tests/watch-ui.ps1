$ErrorActionPreference='Stop'
Set-Location (Split-Path -Parent $PSScriptRoot)
New-Item -ItemType Directory -Force -Path watch-evidence | Out-Null
[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false)
$fx="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$refs=@("/r:$fx\WPF\WindowsBase.dll","/r:$fx\WPF\PresentationCore.dll","/r:$fx\WPF\PresentationFramework.dll",'/r:System.IO.Compression.dll','/r:System.Xml.Linq.dll','/r:System.Xaml.dll','/r:System.Web.Extensions.dll','/r:System.Drawing.dll','/r:System.Windows.Forms.dll')
$files=Get-ChildItem src -Filter '*.cs' | Where-Object Name -notin @('LocalUsage.cs','Reader.cs','CodexHook.cs','MapHost.cs','OfficeProbe.cs') | ForEach-Object FullName
& "$fx\csc.exe" /nologo /platform:x64 /optimize+ /codepage:65001 "/out:src\WatchTarget.exe" @refs "$PSScriptRoot\WatchTarget.cs"
if($LASTEXITCODE){throw 'target'}
& "$fx\csc.exe" /nologo /platform:x64 /optimize+ /main:CamWidget.WatchUi /codepage:65001 "/out:src\WatchUi.exe" "/resource:src\Cam.png,cam.png" @refs @files "$PSScriptRoot\WatchUi.cs"
if($LASTEXITCODE){throw 'test host'}
& .\src\WatchUi.exe | Tee-Object watch-evidence\windows.txt
exit $LASTEXITCODE
