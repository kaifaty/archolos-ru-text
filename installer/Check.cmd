@echo off
setlocal
cd /d "%~dp0"
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /resource:..\build\Data\Archolos_RU_Maps.vdf,Archolos_RU_Maps.vdf /target:exe /codepage:65001 /r:System.Runtime.Serialization.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /out:Checks.exe Installer.cs Plugins.cs Renderer.cs Performance.cs Download.cs Update.cs Font.cs Menu.cs Checks.cs
if errorlevel 1 exit /b 1
Checks.exe "%~1" "%~2"
exit /b %errorlevel%
