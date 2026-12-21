$ErrorActionPreference='Stop'
$src=Join-Path $PSScriptRoot 'src'
$app=Join-Path $src 'Cam-Usage-v2.exe'
$prev=Join-Path $src 'Cam-Usage-v2.prev.exe'
$failed=$false
$copied=$false
$running=Get-Process -Name Cam-Usage-v2 -ErrorAction SilentlyContinue | Where-Object {$_.Path -eq $app}
foreach ($proc in $running) {
    if (!$proc.WaitForExit(6000)) {
        throw 'Cam is open. Use the update command inside Cam or close it first.'
    }
}
try {
    if(Test-Path -LiteralPath $app) {
        Copy-Item -LiteralPath $app -Destination $prev -Force
        $copied=$true
    }
    & (Join-Path $src 'build.ps1')
    $check=Start-Process -FilePath $app -ArgumentList '--check' -WorkingDirectory $src -PassThru -Wait -WindowStyle Hidden
    if($check.ExitCode -ne 0){throw "Test failed. See src/test-result.txt"}
    Write-Output 'Build and checks passed.'
} catch {
    Write-Output $_.Exception.Message
    if(!$copied){throw}
    Copy-Item -LiteralPath $prev -Destination $app -Force
    $failed=$true
}
Start-Process -FilePath $app -WorkingDirectory $src
if($failed){exit 1}
