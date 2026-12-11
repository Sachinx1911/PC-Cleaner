@echo off
rem Builds "PC Cleaner.exe" with the C# compiler that is already part of Windows (.NET Framework 4). Nothing to install.
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
"%CSC%" /nologo /target:winexe /optimize+ /platform:anycpu /win32manifest:"%~dp0src\app.manifest" /win32icon:"%~dp0src\app.ico" /out:"%~dp0PC Cleaner.exe" /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Core.dll "%~dp0src\Core.cs" "%~dp0src\MainForm.cs"
