$ErrorActionPreference='Stop'
$dir=Join-Path $env:TEMP 'KehuaRelease'
New-Item -ItemType Directory -Path $dir -Force | Out-Null
& "$PSScriptRoot\build.ps1" -Distribute -Output (Join-Path $dir '可划.exe')
if($LASTEXITCODE){throw 'Application build failed'}
& "$env:ProgramFiles\Inno Setup 7\ISCC.exe" /Q "$PSScriptRoot\可划.iss"
exit $LASTEXITCODE
