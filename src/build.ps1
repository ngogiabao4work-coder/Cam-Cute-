$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
$framework=Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$wpf="$framework/WPF"

# Codex path baked in at build time (Cam still searches npm / PATH at run time).
$codex=Get-Command 'codex.exe' -ErrorAction SilentlyContinue
$cli=if($codex){$codex.Source}else{'__CODEX_EXE__'}
if(!$codex -and (Get-Command Get-AppxPackage -ErrorAction SilentlyContinue)){
    try {
        $package=Get-AppxPackage -Name OpenAI.Codex -ErrorAction Stop | Select-Object -First 1
        if($package){
            $candidate=Join-Path $package.InstallLocation 'app\resources\codex.exe'
            if(Test-Path -LiteralPath $candidate){$cli=$candidate}
        }
    } catch { }
}
(Get-Content "$PSScriptRoot/Usage.cs" -Raw -Encoding utf8).Replace('__CODEX_EXE__',$cli) | Set-Content "$PSScriptRoot/LocalUsage.cs" -Encoding utf8

& "$framework/csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 /out:CamCodexHook.exe /r:System.Runtime.Serialization.dll CodexHook.cs CodexSignal.cs
if($LASTEXITCODE -ne 0){throw 'Build CamCodexHook.exe failed'}

# Build the isolated OCR helper when its local dependencies are available.
$lib=Join-Path $PSScriptRoot 'lib'
if(Test-Path -LiteralPath "$lib\Tesseract.dll"){
    & "$framework/csc.exe" /nologo /target:exe /platform:x64 /optimize+ /utf8output /codepage:65001 "/out:$lib\CamReader.exe" "/r:$lib\Tesseract.dll" Reader.cs
    if($LASTEXITCODE -ne 0){throw 'Build CamReader.exe failed'}
}

# Icon from the sprite (row 0, first frame), 128 px PNG-in-ICO.
Add-Type -AssemblyName System.Drawing
$src=[Drawing.Bitmap]::FromFile((Resolve-Path Cam.png))
$icon=New-Object Drawing.Bitmap 128,128
$g=[Drawing.Graphics]::FromImage($icon)
$g.InterpolationMode=[Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
$g.DrawImage($src,[Drawing.Rectangle]::new(0,12,128,104),0,47,192,156,[Drawing.GraphicsUnit]::Pixel)
$g.Dispose(); $src.Dispose()
$ms=[IO.MemoryStream]::new()
$icon.Save($ms,[Drawing.Imaging.ImageFormat]::Png)
$dest=[IO.BinaryWriter]::new([IO.File]::Create((Join-Path (Get-Location) Cam.ico)))
$dest.Write([byte[]](0,0,1,0,1,0,128,128,0,0,1,0,32,0))
$dest.Write([int]$ms.Length)
$dest.Write([int]22)
$dest.Write($ms.ToArray())
$dest.Dispose(); $ms.Dispose(); $icon.Dispose()

$refs=@("/r:$wpf/WindowsBase.dll","/r:$wpf/PresentationCore.dll","/r:$wpf/PresentationFramework.dll",'/r:System.Xaml.dll','/r:System.Web.Extensions.dll','/r:System.Drawing.dll','/r:System.Windows.Forms.dll')

& "$framework/csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /utf8output /codepage:65001 /out:Cam-Usage-v2.exe /resource:Cam.png,cam.png /win32icon:Cam.ico @refs LocalUsage.cs Settings.cs FocusClock.cs CamFocus.cs Pointer.cs Desk.cs Life.cs CamLines.cs CamComedy.cs MemoryStore.cs ActivityRecorder.cs MemoryQuery.cs MemoryWindow.cs MemoryActions.cs MemoryChecks.cs WatchChecks.cs WatchRules.cs WatchPixels.cs WatchSource.cs WatchSession.cs WatchPicker.cs WatchDialog.cs CamWatch.cs CodexSignal.cs CodexRegistration.cs CodexTurns.cs CamCodex.cs CodexChecks.cs Cam.cs
if($LASTEXITCODE -ne 0){throw 'Build Cam-Usage-v2.exe failed'}

Write-Host 'OK: Cam-Usage-v2.exe (Cam + Codex)'
