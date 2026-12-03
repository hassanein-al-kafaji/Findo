@echo off
rem Build with the C# compiler that ships with Windows - nothing to install
cd /d "%~dp0"
set CSC="%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /target:winexe /optimize+ /win32manifest:app.manifest /win32icon:app.ico /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:Microsoft.VisualBasic.dll
%CSC% /out:Findo.exe *.cs
if errorlevel 1 (echo BUILD FAILED & exit /b 1)
echo Built: Findo.exe
rem The installer carries Findo.exe, the license and the icon inside it
%CSC% /out:FindoSetup.exe /main:Findo.SetupProgram /resource:Findo.exe,Findo.exe /resource:LICENSE,LICENSE /resource:app.ico,app.ico *.cs setup\Setup.cs
if errorlevel 1 (echo SETUP BUILD FAILED & exit /b 1)
echo Built: FindoSetup.exe
