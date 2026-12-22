@echo off
rem Builds ULink.exe with the C# compiler that ships inside Windows. Nothing to install.
cd /d "%~dp0"
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
"%CSC%" /nologo /codepage:65001 /optimize+ /target:winexe /out:ULink.exe /win32icon:ulink.ico /resource:assets\controller.png,controller.png /resource:assets\controller-small.png,controller-small.png /resource:assets\logo.png,logo.png /r:System.Windows.Forms.dll /r:System.Drawing.dll src\*.cs
if errorlevel 1 exit /b 1
echo OK: ULink.exe
