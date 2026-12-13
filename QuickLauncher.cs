using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace BorderlessForge
{
    public static class QuickLauncher
    {
        public static void LaunchAndBorderlessAsync(
            string exePath,
            string arguments,
            int targetMonitorIndex,
            Action<string> statusCallback,
            Action<bool, string> onComplete)
        {
            ThreadPool.QueueUserWorkItem(state =>
            {
                try
                {
                    if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath))
                    {
                        if (onComplete != null) onComplete(false, "Файл не найден: " + exePath);
                        return;
                    }

                    if (statusCallback != null) statusCallback("Запуск процесса...");

                    ProcessStartInfo psi = new ProcessStartInfo
                    {
                        FileName = exePath,
                        Arguments = arguments ?? "",
                        WorkingDirectory = Path.GetDirectoryName(exePath),
                        UseShellExecute = true
                    };

                    Process proc = Process.Start(psi);
                    if (proc == null)
                    {
                        if (onComplete != null) onComplete(false, "Не удалось запустить процесс.");
                        return;
                    }

                    ConfigManager.AddRecentGame(exePath);

                    int targetPid = proc.Id;
                    string targetProcessName = Path.GetFileNameWithoutExtension(exePath).ToLowerInvariant();

                    if (statusCallback != null) statusCallback("Ожидание окна приложения...");

                    // Poll for window handle up to 45 seconds (some games take time to boot)
                    IntPtr targetHwnd = IntPtr.Zero;
                    DateTime deadline = DateTime.Now.AddSeconds(45);

                    while (DateTime.Now < deadline)
                    {
                        Thread.Sleep(250);

                        // 1. Direct MainWindowHandle
                        try
                        {
                            proc.Refresh();
                            if (!proc.HasExited && proc.MainWindowHandle != IntPtr.Zero)
                            {
                                if (Win32.IsWindowVisible(proc.MainWindowHandle))
                                {
                                    targetHwnd = proc.MainWindowHandle;
                                    break;
                                }
                            }
                        }
                        catch {}

                        // 2. Scan open windows by PID or executable name
                        var openWindows = WindowController.GetOpenWindows();
                        foreach (var win in openWindows)
                        {
                            if (win.ProcessId == targetPid ||
                                win.ProcessName.ToLowerInvariant() == targetProcessName)
                            {
                                if (win.Rect.Width > 150 && win.Rect.Height > 150)
                                {
                                    targetHwnd = win.Handle;
                                    break;
                                }
                            }
                        }

                        if (targetHwnd != IntPtr.Zero) break;
                    }

                    if (targetHwnd == IntPtr.Zero)
                    {
                        if (onComplete != null)
                            onComplete(false, "Таймаут: Окно игры не появилось за 45 секунд.");
                        return;
                    }

                    if (statusCallback != null) statusCallback("Окно найдено! Инициализация...");

                    // Wait 400ms for game render context (DirectX swapchain) to stabilize
                    Thread.Sleep(400);

                    bool success = WindowController.MakeBorderless(targetHwnd, targetMonitorIndex);

                    if (statusCallback != null) statusCallback(success ? "Готово! Полноэкранное окно активно." : "Не удалось применить стиль.");
                    if (onComplete != null) onComplete(success, success ? "Успешно!" : "Ошибка изменения окна.");
                }
                catch (Exception ex)
                {
                    if (onComplete != null) onComplete(false, "Ошибка: " + ex.Message);
                }
            });
        }

        public static bool CreateDesktopShortcut(string exePath, out string error)
        {
            error = null;
            try
            {
                if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath))
                {
                    error = "Указанный исполняемый файл не существует.";
                    return false;
                }

                string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                string gameName = Path.GetFileNameWithoutExtension(exePath);
                string shortcutPath = Path.Combine(desktop, gameName + " (Borderless).lnk");

                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType == null)
                {
                    error = "WScript.Shell недоступен.";
                    return false;
                }

                dynamic shell = Activator.CreateInstance(shellType);
                dynamic shortcut = shell.CreateShortcut(shortcutPath);
                shortcut.TargetPath = Application.ExecutablePath;
                shortcut.Arguments = string.Format("-launch \"{0}\"", exePath);
                shortcut.WorkingDirectory = Path.GetDirectoryName(exePath);
                shortcut.IconLocation = string.Format("{0},0", exePath);
                shortcut.Description = string.Format("Запуск {0} в полноэкранном окне (BorderlessForge)", gameName);
                shortcut.Save();

                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }
    }
}
