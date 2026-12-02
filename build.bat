@echo off
rem Compile PowerTray.cs en PowerTray.exe avec le csc.exe natif de Windows.
rem Usage : build.bat          (pause a la fin)
rem         build.bat nopause  (sans pause, pour l'automatisation)
cd /d "%~dp0"
set CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe
"%CSC%" /nologo /target:winexe /optimize+ /warnaserror+ /codepage:65001 /out:PowerTray.exe /reference:System.Windows.Forms.dll /reference:System.Drawing.dll PowerTray.cs
if %errorlevel% equ 0 (
    echo Compilation reussie : PowerTray.exe genere.
) else (
    echo Erreur de compilation.
)
if /i not "%~1"=="nopause" pause
