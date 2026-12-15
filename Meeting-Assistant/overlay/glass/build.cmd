@echo off
setlocal
set "VS="
for /f "usebackq tokens=*" %%i in (`"%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath`) do set "VS=%%i"
if not defined VS exit /b 1
call "%VS%\VC\Auxiliary\Build\vcvars64.bat" >nul || exit /b 1
if not exist "%~1" mkdir "%~1"
pushd "%~1" || exit /b 1
fxc /nologo /T vs_5_0 /E vertex /Vn vertexCode /Fh vertex.h "%~dp0lens.hlsl" || exit /b 1
fxc /nologo /T ps_5_0 /E pixel /Vn pixelCode /Fh pixel.h "%~dp0lens.hlsl" || exit /b 1
cl /nologo /std:c++17 /EHsc /O2 /MT /LD /I. "%~dp0glass.cpp" /link /out:MeetingGlass.dll d3d11.lib dxgi.lib user32.lib gdi32.lib windowsapp.lib || exit /b 1
if /i "%~2"=="test" (
  cl /nologo /std:c++17 /EHsc /O2 /MT /I. "%~dp0optics-test.cpp" /link d3d11.lib dxgi.lib user32.lib gdi32.lib windowsapp.lib || exit /b 1
  optics-test.exe || exit /b 1
)
popd
