@echo off
setlocal
echo ========================================================
echo       Building BorderlessForge (Windows Fullscreen)
echo ========================================================
set CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe

if not exist "%CSC%" (
    echo Error: C# compiler not found at %CSC%
    pause
    exit /b 1
)

"%CSC%" /target:winexe /optimize+ /out:BorderlessForge.exe /win32icon:app.ico /resource:app.ico,app.ico /r:System.dll,System.Drawing.dll,System.Windows.Forms.dll,System.Web.Extensions.dll Win32.cs Config.cs AutoUpdater.cs GlobalHotkeyReceiver.cs NotificationOverlay.cs HelpDialog.cs WindowController.cs QuickLauncher.cs AutoWatcher.cs MainForm.cs Program.cs

if %ERRORLEVEL% equ 0 (
    echo.
    echo [SUCCESS] BorderlessForge.exe built successfully!
    echo Size: 
    for %%I in (BorderlessForge.exe) do echo %%~zI bytes
) else (
    echo.
    echo [ERROR] Compilation failed!
)
pause
