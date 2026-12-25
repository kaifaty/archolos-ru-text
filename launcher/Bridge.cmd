@echo off
setlocal
if not exist "%~1" exit /b 1
if not exist bridge mkdir bridge
set "LAUNCHER_FILE=%~1"
powershell.exe -NoProfile -Command "(Get-FileHash -LiteralPath $env:LAUNCHER_FILE -Algorithm SHA256).Hash | Set-Content -Encoding ASCII bridge\launcher.sha256"
if errorlevel 1 exit /b 1
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /codepage:65001 /r:System.Windows.Forms.dll /resource:bridge\launcher.sha256,launcher.sha256 /out:bridge\Archolos-RU-Setup.exe Bridge.cs
exit /b %errorlevel%
