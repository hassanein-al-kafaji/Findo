@echo off
rem Build with the C# compiler that ships with Windows - nothing to install
cd /d "%~dp0"
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /target:winexe /optimize+ /out:Findo.exe /win32manifest:app.manifest /win32icon:app.ico /r:System.Windows.Forms.dll /r:System.Drawing.dll *.cs
if errorlevel 1 (echo BUILD FAILED & exit /b 1)
echo Built: Findo.exe
