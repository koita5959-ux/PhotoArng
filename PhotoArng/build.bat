@echo off
echo === PhotoArng Build Script ===
echo.

echo [1/3] Cleaning previous publish output...
if exist publish rmdir /s /q publish
mkdir publish

echo [2/3] Publishing MonitorViewer...
dotnet publish MonitorViewer -c Release -r win-x64 --self-contained true -o publish
if errorlevel 1 (
    echo.
    echo ERROR: publish failed.
    pause
    exit /b 1
)

echo [3/3] Publishing TestRunner...
dotnet publish TestRunner -c Release -r win-x64 --self-contained true -o publish\TestRunner
if errorlevel 1 (
    echo.
    echo ERROR: publish failed.
    pause
    exit /b 1
)

echo.
echo === Build Complete ===
echo MonitorViewer: publish\MonitorViewer.exe
echo TestRunner:    publish\TestRunner\TestRunner.exe
echo.
echo Next: Run Inno Setup with setup.iss to create the installer.
pause
