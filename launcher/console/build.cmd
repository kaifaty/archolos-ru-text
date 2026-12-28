@echo off
setlocal
if not exist "%UNION_SDK%\GothicAPI\zGothicAPI.h" exit /b 2
if not exist "%~1" exit /b 3
for /f "usebackq tokens=*" %%V in (`"%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath`) do set "VSROOT=%%V"
call "%VSROOT%\VC\Auxiliary\Build\vcvarsall.bat" x86 || exit /b 4
cd /d "%~1" || exit /b 5
cl /nologo /LD /MT /O2 /Oy- /EHsc /std:c++17 /source-charset:utf-8 /execution-charset:.1251 /D__G2A /DNDEBUG /I"%UNION_SDK%" /I"%UNION_SDK%\GothicAPI" /I"%UNION_SDK%\GothicAPI\Gothic_UserAPI" /I"%UNION_SDK%\UnionSDK" "%~dp0Console.cpp" "%UNION_SDK%\GothicAPI\Gothic_II_Addon\G2A_GlobalVariables.cpp" "%UNION_SDK%\GothicAPI\Gothic_II_Addon\G2A_StaticsProperties.cpp" "%UNION_SDK%\GothicAPI\Gothic_II_Addon\G2A_ClassDef.cpp" user32.lib /link /LIBPATH:"%UNION_SDK%\GothicAPI\Libraries" /OUT:ArcholosConsole.dll /Brepro 1>&2
exit /b %errorlevel%
