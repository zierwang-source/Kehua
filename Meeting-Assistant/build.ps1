param([switch]$Quick,[switch]$Fixture)
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$vs=& "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
$csc="$vs\MSBuild\Current\Bin\Roslyn\csc.exe"
$fx="${env:ProgramFiles(x86)}\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8"
if(!$Quick){& ./deps.ps1}
New-Item -ItemType Directory -Force out,out/overlay/glass|Out-Null
$libs=@(Get-ChildItem packages/*/lib/net462/*.dll,packages/naudio*/lib/netstandard2.0/*.dll,packages/newtonsoft*/lib/net45/*.dll|Where-Object Name -notmatch 'Forms')
$libs|Copy-Item -Destination out
Copy-Item packages/microsoft.web*/runtimes/win-x64/native/WebView2Loader.dll out
$refs=@('mscorlib','System','System.Core','System.Net.Http','System.Security','System.Xml','System.Xml.Linq','System.IO.Compression','System.Xaml','WindowsBase','PresentationCore','PresentationFramework','Facades/netstandard','System.Runtime.Serialization','System.Data','System.Drawing')|%{"/r:$fx\$_.dll"}
$refs+=@($libs|%{"/r:$($_.FullName)"})
$flags=@()
if($Fixture){$flags+= '/define:AUDIO_FIXTURE';if(!$Quick){throw 'Fixture requires Quick'}}
$exe=if($Fixture){'Fixture.exe'}else{'MeetingDesk.exe'}
& $csc @flags /nologo /codepage:65001 /nostdlib /target:winexe /platform:x64 /optimize /win32icon:app/meeting.ico /out:out/$exe $refs app/*.cs
if($LASTEXITCODE){throw 'C# build failed'}
Copy-Item app/App.config "out/$exe.config"
Copy-Item prompts out -Recurse -Force
Copy-Item overlay/mini.ps1,overlay/meeting-window.ps1 out/overlay
Copy-Item overlay/glass/host.ps1 out/overlay/glass
if(!$Quick){
 & .\overlay\glass\build.cmd "$PSScriptRoot\packages\glass" test
 if($LASTEXITCODE){throw 'Glass build failed'}
 Copy-Item packages/Glass/MeetingGlass.dll out/overlay/glass
 Push-Location web
 try{npm ci --no-audit --no-fund;if($LASTEXITCODE){throw 'npm ci'};npm run build;if($LASTEXITCODE){throw 'frontend'}}finally{Pop-Location}
 Copy-Item LICENSE,README.md out
 New-Item -ItemType Directory -Force out/licenses|Out-Null
 Get-ChildItem packages/*/* -File|Where-Object Name -match "^(LICENSE|NOTICE|COPYING|ThirdPartyNotices)"|ForEach-Object {Copy-Item $_.FullName ("out/licenses/"+$_.Directory.Name+"-"+$_.Name)}
 foreach($module in 'react','react-dom','react-router','react-router-dom','scheduler','loose-envify','js-tokens','cookie','set-cookie-parser'){
  Get-ChildItem "web/node_modules/$module/LICENSE*" -File -ErrorAction SilentlyContinue | ForEach-Object {Copy-Item $_.FullName "out/licenses/$module.txt"}
 }
 Copy-Item tools/third-party.txt out/licenses
 & ./tools/package.ps1
}

