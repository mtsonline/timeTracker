@echo off
rem Zeiterfassung (timeTracker) bauen - nutzt den in Windows enthaltenen C#-Compiler (.NET Framework 4.x).
rem Es muss nichts installiert werden. Ergebnis: Zeiterfassung.exe in diesem Ordner.
rem Die Daten (json, worklogs) liegen im selben Ordner wie Zeiterfassung.exe - die exe also in den
rem Datenordner kopieren (dorthin, wo auch zeiterfassung.ps1 liegt).
rem Die Meldungen des Compilers stehen zusaetzlich in build.log.
rem Aufruf mit dem Parameter "still" wartet am Ende nicht auf einen Tastendruck.
setlocal
set "LOG=%~dp0build.log"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo FEHLER: csc.exe wurde nicht gefunden. Bitte .NET Framework 4.8 installieren.
  echo FEHLER: csc.exe wurde nicht gefunden.> "%LOG%"
  goto :ende_fehler
)
tasklist /FI "IMAGENAME eq Zeiterfassung.exe" 2>nul | find /I "Zeiterfassung.exe" >nul
if not errorlevel 1 (
  echo FEHLER: Die Zeiterfassung laeuft noch. Bitte zuerst ueber das Menue beenden und dann erneut bauen.
  echo FEHLER: Die Zeiterfassung laeuft noch.> "%LOG%"
  goto :ende_fehler
)
"%CSC%" /nologo /codepage:65001 /target:winexe /optimize+ /platform:anycpu /warn:3 ^
  /out:"%~dp0Zeiterfassung.exe" ^
  /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll ^
  /r:Accessibility.dll ^
  "%~dp0src\*.cs" > "%LOG%" 2>&1
set "RC=%ERRORLEVEL%"
type "%LOG%"
if not "%RC%"=="0" (
  echo BUILD-FEHLER>> "%LOG%"
  echo.
  echo FEHLER: Der Bau ist fehlgeschlagen. Die Meldungen stehen in build.log.
  goto :ende_fehler
)
echo BUILD-OK>> "%LOG%"
echo.
echo Fertig: Zeiterfassung.exe wurde erstellt. Start per Doppelklick oder Eingabetaste auf Zeiterfassung.exe.
if /I not "%~1"=="still" pause
exit /b 0

:ende_fehler
if /I not "%~1"=="still" pause
exit /b 1
