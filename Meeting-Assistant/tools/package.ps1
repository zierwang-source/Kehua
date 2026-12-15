$ErrorActionPreference='Stop'
Set-Location (Split-Path $PSScriptRoot)
Add-Type -AssemblyName System.IO.Compression.FileSystem
New-Item -ItemType Directory -Force release|Out-Null
function Archive($target,$base,$files){
 $zipPath=[IO.Path]::GetFullPath((Join-Path $pwd $target))
 if(Test-Path -LiteralPath $zipPath){Remove-Item -LiteralPath $zipPath}
 $zip=[IO.Compression.ZipFile]::Open($zipPath,'Create')
 $root=(Resolve-Path $base).Path.TrimEnd('\')+'\'
 try{foreach($file in $files){
  $name=$file.FullName.Substring($root.Length).Replace('\','/')
  [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,$file.FullName,$name,'Optimal')
 }}finally{$zip.Dispose()}
}
$payload=Get-ChildItem out -File -Recurse|Where-Object {$_.Name -notlike 'Fixture*' -and $_.Name -notmatch '\.(db|dat|log|url)$'}
Archive 'packages/app.zip' out $payload
$vs=& "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
& "$vs\MSBuild\Current\Bin\Roslyn\csc.exe" /nologo /codepage:65001 /target:winexe /platform:x64 /optimize /win32icon:app/meeting.ico /r:Microsoft.CSharp.dll /r:System.IO.Compression.dll /r:System.Windows.Forms.dll /resource:packages/app.zip,app.zip /out:release/MeetingDesk-Setup.exe tools/Setup.cs
if($LASTEXITCODE){throw 'Setup build failed'}
$source=@(Get-ChildItem app,web/api,web/constants,web/pages,web/types,web/utils,tools,tests,overlay,prompts -File -Recurse)
$source+=@(Get-ChildItem web -File)
$source+=@(Get-Item README.md,LICENSE,build.ps1,deps.ps1,.gitignore)
Archive 'release/MeetingDesk-Source.zip' . $source
Copy-Item README.md release

