$ErrorActionPreference='Stop'
Set-Location (Split-Path -Parent $PSScriptRoot)
New-Item -ItemType Directory -Force -Path watch-evidence | Out-Null
$fx="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$refs=@("/r:$fx\WPF\WindowsBase.dll","/r:$fx\WPF\PresentationCore.dll","/r:$fx\WPF\PresentationFramework.dll",'/r:System.IO.Compression.dll','/r:System.Xml.Linq.dll','/r:System.Xaml.dll','/r:System.Web.Extensions.dll','/r:System.Drawing.dll','/r:System.Windows.Forms.dll')
$files=Get-ChildItem src -Filter '*.cs' | Where-Object Name -notin @('LocalUsage.cs','Reader.cs','CodexHook.cs','MapHost.cs','OfficeProbe.cs') | ForEach-Object FullName
$folder=Join-Path ([IO.Path]::GetTempPath()) ('WatchFaults-'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $folder | Out-Null
try {
    New-Item -ItemType File -Path "$folder\test-only.flag" | Out-Null
    & "$fx\csc.exe" /nologo /platform:x64 /optimize+ /codepage:65001 "/out:$folder\WatchTarget.exe" @refs "$PSScriptRoot\WatchTarget.cs"
    if($LASTEXITCODE){throw 'target'}
    & "$fx\csc.exe" /nologo /platform:x64 /optimize+ /main:CamWidget.WatchFaults /codepage:65001 "/out:$folder\WatchFaults.exe" @refs @files "$PSScriptRoot\WatchFaults.cs"
    if($LASTEXITCODE){throw 'test host'}
    & "$folder\WatchFaults.exe" | Tee-Object watch-evidence\faults.txt
    if($LASTEXITCODE){throw 'fault checks'}
} finally {
    if((Resolve-Path -LiteralPath $folder).Path -eq $folder -and (Test-Path -LiteralPath "$folder\test-only.flag")){
        Remove-Item -LiteralPath $folder -Recurse -Force
    }
}
