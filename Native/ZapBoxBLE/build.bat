@echo off
rem Builds ZapBoxBLE.dll (x64) and copies it into the Unity project.
rem Needs Visual Studio 2022 with the C++ workload and the Windows 10/11 SDK.
rem Close the Unity Editor first: it locks the DLL once loaded.
setlocal
set VCVARS=C:\Program Files\Microsoft Visual Studio\2022\Community\VC\Auxiliary\Build\vcvars64.bat
if not exist "%VCVARS%" (
  echo vcvars64.bat not found at "%VCVARS%"
  exit /b 1
)
call "%VCVARS%" >nul || exit /b 1
cd /d "%~dp0"
if not exist obj mkdir obj
rem /MT links the C++ runtime statically so players don't need the VC++ redistributable.
cl /nologo /std:c++17 /EHsc /O2 /MT /W3 /DWIN32_LEAN_AND_MEAN /DNOMINMAX /Foobj\ ZapBoxBLE.cpp /LD /Fe:obj\ZapBoxBLE.dll /link windowsapp.lib || exit /b 1
if not exist "..\..\Assets\Plugins\x86_64" mkdir "..\..\Assets\Plugins\x86_64"
copy /y obj\ZapBoxBLE.dll "..\..\Assets\Plugins\x86_64\ZapBoxBLE.dll" >nul || exit /b 1
echo Built Assets\Plugins\x86_64\ZapBoxBLE.dll
