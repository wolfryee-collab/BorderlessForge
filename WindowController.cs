using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Media;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace BorderlessForge
{
    public class WindowStateRecord
    {
        public IntPtr Handle { get; set; }
        public long OriginalStyle { get; set; }
        public long OriginalExStyle { get; set; }
        public Win32.RECT OriginalRect { get; set; }
        public bool WasMaximized { get; set; }
        public string ProcessName { get; set; }
        public string WindowTitle { get; set; }
        public DateTime AppliedTime { get; set; }
    }

    public class WindowInfo
    {
        public IntPtr Handle { get; set; }
        public string Title { get; set; }
        public string ProcessName { get; set; }
        public int ProcessId { get; set; }
        public bool IsBorderless { get; set; }
        public Win32.RECT Rect { get; set; }
        public Icon WindowIcon { get; set; }

        public override string ToString()
        {
            return string.Format("{0} ({1})", Title, ProcessName);
        }
    }

    public static class WindowController
    {
        private static readonly Dictionary<IntPtr, WindowStateRecord> _trackedWindows =
            new Dictionary<IntPtr, WindowStateRecord>();

        public static event Action WindowListChanged;

        public static ICollection<WindowStateRecord> TrackedWindows
        {
            get { return _trackedWindows.Values; }
        }

        public static int TrackedCount
        {
            get { return _trackedWindows.Count; }
        }

        public static bool IsBorderless(IntPtr hWnd)
        {
            if (hWnd == IntPtr.Zero || !Win32.IsWindow(hWnd)) return false;
            if (_trackedWindows.ContainsKey(hWnd)) return true;

            // Style check
            long style = Win32.GetWindowLongPtr(hWnd, Win32.GWL_STYLE).ToInt64();
            bool hasCaption = (style & Win32.WS_CAPTION) == Win32.WS_CAPTION;
            bool hasThickFrame = (style & Win32.WS_THICKFRAME) == Win32.WS_THICKFRAME;

            if (!hasCaption && !hasThickFrame)
            {
                // Check if dimensions match monitor
                Win32.RECT r;
                if (Win32.GetWindowRect(hWnd, out r))
                {
                    IntPtr hMon = Win32.MonitorFromWindow(hWnd, Win32.MONITOR_DEFAULTTONEAREST);
                    Win32.MONITORINFO mi = new Win32.MONITORINFO();
                    mi.cbSize = System.Runtime.InteropServices.Marshal.SizeOf(typeof(Win32.MONITORINFO));
                    if (Win32.GetMonitorInfo(hMon, ref mi))
                    {
                        if (r.Left <= mi.rcMonitor.Left && r.Top <= mi.rcMonitor.Top &&
                            r.Right >= mi.rcMonitor.Right && r.Bottom >= mi.rcMonitor.Bottom)
                        {
                            return true;
                        }
                    }
                }
            }

            return false;
        }

        public static bool ToggleActiveWindow()
        {
            IntPtr hWnd = Win32.GetForegroundWindow();
            if (hWnd == IntPtr.Zero) return false;
            return ToggleWindow(hWnd);
        }

        public static bool ToggleWindow(IntPtr hWnd)
        {
            if (hWnd == IntPtr.Zero || !Win32.IsWindow(hWnd)) return false;

            if (IsBorderless(hWnd))
            {
                RestoreWindow(hWnd);
                return false;
            }
            else
            {
                return MakeBorderless(hWnd, ConfigManager.Current.TargetMonitorIndex);
            }
        }

        public static bool MakeBorderless(IntPtr hWnd, int targetMonitorIndex = -1)
        {
            if (hWnd == IntPtr.Zero || !Win32.IsWindow(hWnd)) return false;

            // NEVER borderless self or processes of BorderlessForge
            uint currentPid = (uint)Process.GetCurrentProcess().Id;
            uint windowPid;
            Win32.GetWindowThreadProcessId(hWnd, out windowPid);
            if (windowPid == currentPid) return false;

            string className = Win32.GetWindowClassName(hWnd);
            if (IsIgnoredClass(className)) return false;

            string title = Win32.GetWindowTitle(hWnd);
            string procName = GetProcessName(hWnd);

            // Record current state if not already recorded
            WindowStateRecord record;
            if (!_trackedWindows.TryGetValue(hWnd, out record))
            {
                record = new WindowStateRecord
                {
                    Handle = hWnd,
                    OriginalStyle = Win32.GetWindowLongPtr(hWnd, Win32.GWL_STYLE).ToInt64(),
                    OriginalExStyle = Win32.GetWindowLongPtr(hWnd, Win32.GWL_EXSTYLE).ToInt64(),
                    WasMaximized = Win32.IsZoomed(hWnd),
                    ProcessName = procName,
                    WindowTitle = title,
                    AppliedTime = DateTime.Now
                };

                Win32.RECT currentRect;
                Win32.GetWindowRect(hWnd, out currentRect);
                record.OriginalRect = currentRect;

                _trackedWindows[hWnd] = record;
            }

            // If window was maximized, restore it first so Windows removes maximize constraint
            if (Win32.IsZoomed(hWnd))
            {
                Win32.ShowWindow(hWnd, Win32.SW_RESTORE);
                Thread.Sleep(30);
            }

            // Strip window frame and caption styles
            long style = Win32.GetWindowLongPtr(hWnd, Win32.GWL_STYLE).ToInt64();
            long newStyle = style & ~(
                Win32.WS_CAPTION |
                Win32.WS_THICKFRAME |
                Win32.WS_MINIMIZEBOX |
                Win32.WS_MAXIMIZEBOX |
                Win32.WS_SYSMENU |
                Win32.WS_BORDER |
                Win32.WS_DLGFRAME |
                Win32.WS_MAXIMIZE
            );
            newStyle |= Win32.WS_VISIBLE;

            long exStyle = Win32.GetWindowLongPtr(hWnd, Win32.GWL_EXSTYLE).ToInt64();
            long newExStyle = exStyle & ~(
                Win32.WS_EX_DLGMODALFRAME |
                Win32.WS_EX_CLIENTEDGE |
                Win32.WS_EX_STATICEDGE |
                Win32.WS_EX_WINDOWEDGE
            );

            if (ConfigManager.Current.ForceTopMost)
            {
                newExStyle |= Win32.WS_EX_TOPMOST;
            }

            Win32.SetWindowLongPtr(hWnd, Win32.GWL_STYLE, new IntPtr(newStyle));
            Win32.SetWindowLongPtr(hWnd, Win32.GWL_EXSTYLE, new IntPtr(newExStyle));

            // Determine target monitor coordinates
            int targetX = 0, targetY = 0, targetW = 1920, targetH = 1080;

            if (targetMonitorIndex >= 0 && targetMonitorIndex < Screen.AllScreens.Length)
            {
                Screen targetScreen = Screen.AllScreens[targetMonitorIndex];
                targetX = targetScreen.Bounds.Left;
                targetY = targetScreen.Bounds.Top;
                targetW = targetScreen.Bounds.Width;
                targetH = targetScreen.Bounds.Height;
            }
            else
            {
                // Auto: nearest monitor
                IntPtr hMon = Win32.MonitorFromWindow(hWnd, Win32.MONITOR_DEFAULTTONEAREST);
                Win32.MONITORINFO mi = new Win32.MONITORINFO();
                mi.cbSize = System.Runtime.InteropServices.Marshal.SizeOf(typeof(Win32.MONITORINFO));
                if (Win32.GetMonitorInfo(hMon, ref mi))
                {
                    targetX = mi.rcMonitor.Left;
                    targetY = mi.rcMonitor.Top;
                    targetW = mi.rcMonitor.Width;
                    targetH = mi.rcMonitor.Height;
                }
                else
                {
                    Screen s = Screen.FromHandle(hWnd);
                    targetX = s.Bounds.Left;
                    targetY = s.Bounds.Top;
                    targetW = s.Bounds.Width;
                    targetH = s.Bounds.Height;
                }
            }

            IntPtr zOrder = ConfigManager.Current.ForceTopMost ? Win32.HWND_TOPMOST : Win32.HWND_TOP;

            // Apply size & position
            Win32.SetWindowPos(
                hWnd,
                zOrder,
                targetX,
                targetY,
                targetW,
                targetH,
                Win32.SWP_FRAMECHANGED | Win32.SWP_SHOWWINDOW | Win32.SWP_ASYNCWINDOWPOS
            );

            // Re-apply after small delay for 3D/DirectX engines that reset during frame change
            ThreadPool.QueueUserWorkItem(state =>
            {
                Thread.Sleep(75);
                if (Win32.IsWindow(hWnd))
                {
                    Win32.SetWindowPos(
                        hWnd,
                        zOrder,
                        targetX,
                        targetY,
                        targetW,
                        targetH,
                        Win32.SWP_FRAMECHANGED | Win32.SWP_SHOWWINDOW | Win32.SWP_ASYNCWINDOWPOS
                    );
                }
            });

            // Feedback
            if (ConfigManager.Current.PlaySound)
            {
                SystemSounds.Asterisk.Play();
            }

            if (ConfigManager.Current.ShowNotification)
            {
                string displayName = string.IsNullOrEmpty(title) ? procName : title;
                NotificationOverlay.ShowToast("Borderless Fullscreen: ВКЛ", displayName, true);
            }

            if (WindowListChanged != null) WindowListChanged();
            return true;
        }



        public static bool RestoreWindow(IntPtr hWnd)
        {
            if (hWnd == IntPtr.Zero || !Win32.IsWindow(hWnd)) return false;

            WindowStateRecord record;
            if (_trackedWindows.TryGetValue(hWnd, out record))
            {
                Win32.SetWindowLongPtr(hWnd, Win32.GWL_STYLE, new IntPtr(record.OriginalStyle));
                Win32.SetWindowLongPtr(hWnd, Win32.GWL_EXSTYLE, new IntPtr(record.OriginalExStyle));

                if (record.WasMaximized)
                {
                    Win32.ShowWindow(hWnd, Win32.SW_MAXIMIZE);
                }
                else
                {
                    Win32.SetWindowPos(
                        hWnd,
                        Win32.HWND_NOTOPMOST,
                        record.OriginalRect.Left,
                        record.OriginalRect.Top,
                        record.OriginalRect.Width,
                        record.OriginalRect.Height,
                        Win32.SWP_FRAMECHANGED | Win32.SWP_SHOWWINDOW
                    );
                }

                _trackedWindows.Remove(hWnd);
            }
            else
            {
                // Fallback restore for unknown windows: restore standard window border
                long style = Win32.GetWindowLongPtr(hWnd, Win32.GWL_STYLE).ToInt64();
                style |= (Win32.WS_CAPTION | Win32.WS_THICKFRAME | Win32.WS_SYSMENU | Win32.WS_MINIMIZEBOX | Win32.WS_MAXIMIZEBOX);
                Win32.SetWindowLongPtr(hWnd, Win32.GWL_STYLE, new IntPtr(style));

                Screen primary = Screen.PrimaryScreen;
                int w = (int)(primary.WorkingArea.Width * 0.75);
                int h = (int)(primary.WorkingArea.Height * 0.75);
                int x = primary.WorkingArea.Left + (primary.WorkingArea.Width - w) / 2;
                int y = primary.WorkingArea.Top + (primary.WorkingArea.Height - h) / 2;

                Win32.SetWindowPos(
                    hWnd,
                    Win32.HWND_NOTOPMOST,
                    x, y, w, h,
                    Win32.SWP_FRAMECHANGED | Win32.SWP_SHOWWINDOW
                );
            }

            if (ConfigManager.Current.PlaySound)
            {
                SystemSounds.Hand.Play();
            }

            if (ConfigManager.Current.ShowNotification)
            {
                string title = Win32.GetWindowTitle(hWnd);
                string procName = GetProcessName(hWnd);
                string displayName = string.IsNullOrEmpty(title) ? procName : title;
                NotificationOverlay.ShowToast("Окно восстановлено", displayName, false);
            }

            if (WindowListChanged != null) WindowListChanged();
            return true;
        }

        public static int RestoreAllWindows()
        {
            var handles = new List<IntPtr>(_trackedWindows.Keys);
            int count = 0;
            foreach (var hWnd in handles)
            {
                if (Win32.IsWindow(hWnd))
                {
                    RestoreWindow(hWnd);
                    count++;
                }
                else
                {
                    _trackedWindows.Remove(hWnd);
                }
            }

            // Also check open desktop windows in case any was modified
            try
            {
                var openWins = GetOpenWindows();
                uint currentPid = (uint)Process.GetCurrentProcess().Id;
                foreach (var win in openWins)
                {
                    if (win.IsBorderless && !_trackedWindows.ContainsKey(win.Handle))
                    {
                        if ((uint)win.ProcessId != currentPid)
                        {
                            RestoreWindow(win.Handle);
                            count++;
                        }
                    }
                }
            }
            catch {}

            if (WindowListChanged != null) WindowListChanged();
            return count;
        }



        private static readonly uint _selfPid = (uint)Process.GetCurrentProcess().Id;

        public static List<WindowInfo> GetOpenWindows()
        {
            List<WindowInfo> list = new List<WindowInfo>();
            HashSet<IntPtr> seen = new HashSet<IntPtr>();

            Win32.EnumWindowsProc proc = (hWnd, lParam) =>
            {
                if (seen.Contains(hWnd)) return true;
                seen.Add(hWnd);

                if (!Win32.IsWindow(hWnd)) return true;
                if (!Win32.IsWindowVisible(hWnd)) return true;
                if (Win32.IsIconic(hWnd)) return true; // minimized

                uint pid;
                Win32.GetWindowThreadProcessId(hWnd, out pid);
                if (pid == _selfPid) return true;

                Win32.RECT rect;
                Win32.GetWindowRect(hWnd, out rect);
                if (rect.Width < 100 || rect.Height < 100) return true;

                string title = Win32.GetWindowTitle(hWnd);
                if (string.IsNullOrEmpty(title) || title.Trim().Length == 0) return true;

                string className = Win32.GetWindowClassName(hWnd);
                if (IsIgnoredClass(className)) return true;

                string procName = GetProcessNameByPid(pid);

                list.Add(new WindowInfo
                {
                    Handle = hWnd,
                    Title = title,
                    ProcessName = procName,
                    ProcessId = (int)pid,
                    IsBorderless = IsBorderless(hWnd),
                    Rect = rect,
                    WindowIcon = null
                });

                return true;
            };

            Win32.EnumWindows(proc, IntPtr.Zero);

            return list;
        }

        public static string GetProcessNameByPid(uint pid)
        {
            string exePath = Win32.GetProcessExePathFast(pid);
            if (!string.IsNullOrEmpty(exePath))
            {
                return System.IO.Path.GetFileNameWithoutExtension(exePath);
            }

            try
            {
                using (Process p = Process.GetProcessById((int)pid))
                {
                    return p.ProcessName;
                }
            }
            catch
            {
                return "Unknown";
            }
        }

        public static string GetProcessName(IntPtr hWnd)
        {
            try
            {
                uint pid;
                Win32.GetWindowThreadProcessId(hWnd, out pid);
                return GetProcessNameByPid(pid);
            }
            catch
            {
                return "Unknown";
            }
        }

        private static bool IsIgnoredClass(string className)
        {
            if (string.IsNullOrEmpty(className)) return true;
            string c = className.ToLowerInvariant();
            return c == "progman" ||
                   c == "workerw" ||
                   c == "shell_traywnd" ||
                   c == "shell_secondarytraywnd" ||
                   c == "windows.ui.core.corewindow" ||
                   c == "applicationframewindow" && false || // allow some modern apps
                   c.Contains("tooltip") ||
                   c == "combobox" ||
                   c == "menu" ||
                   c == "tooltips_class32";
        }
    }
}
