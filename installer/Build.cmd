@echo off
setlocal
cd /d "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
"%CSC%" /nologo /resource:..\build\Data\Archolos_RU_Maps.vdf,Archolos_RU_Maps.vdf /target:winexe /win32icon:Archolos.ico /platform:anycpu /optimize+ /codepage:65001 /r:System.Runtime.Serialization.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Management.dll /out:Archolos-RU-Setup.exe Installer.cs Plugins.cs Renderer.cs Performance.cs Download.cs Update.cs Font.cs Menu.cs Window.cs
exit /b %errorlevel%
