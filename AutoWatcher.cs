using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Forms;

namespace BorderlessForge
{
    public static class AutoWatcher
    {
        private static Timer _timer;
        private static readonly HashSet<IntPtr> _processedWindows = new HashSet<IntPtr>();
        private static IntPtr _lastCheckedFg = IntPtr.Zero;
        private static int _tickCounter = 0;

        public static bool IsEnabled { get; set; }

        public static void Start()
        {
            if (_timer == null)
            {
                _timer = new Timer();
                _timer.Interval = 2000;
                _timer.Tick += OnTick;
            }
            IsEnabled = true;
            _timer.Start();
        }

        public static void Stop()
        {
            IsEnabled = false;
            if (_timer != null)
            {
                _timer.Stop();
            }
        }

        private static void OnTick(object sender, EventArgs e)
        {
            if (!IsEnabled) return;
            var rules = ConfigManager.Current.AutoRules;
            if (rules == null || rules.Count == 0) return;

            try
            {
                // Clean up closed windows occasionally (every ~30s) so HashSet never grows unbounded
                _tickCounter++;
                if (_tickCounter >= 15)
                {
                    _tickCounter = 0;
                    _processedWindows.RemoveWhere(h => !Win32.IsWindow(h));
                }

                // Fast path: 99% of game launches bring the game window to the foreground.
                // Check only the foreground window if it changed — virtually zero CPU and zero allocations!
                IntPtr fg = Win32.GetForegroundWindow();
                if (fg != IntPtr.Zero && fg != _lastCheckedFg)
                {
                    _lastCheckedFg = fg;
                    CheckAndApplyRule(fg, rules);
                }
            }
            catch {}
        }

        private static void CheckAndApplyRule(IntPtr hWnd, List<string> rules)
        {
            if (_processedWindows.Contains(hWnd)) return;
            if (!Win32.IsWindow(hWnd) || !Win32.IsWindowVisible(hWnd) || Win32.IsIconic(hWnd)) return;

            Win32.RECT rect;
            if (!Win32.GetWindowRect(hWnd, out rect)) return;
            if (rect.Width < 120 || rect.Height < 120) return;

            string pName = WindowController.GetProcessName(hWnd);
            if (string.IsNullOrEmpty(pName) || pName == "Unknown") return;
            pName = pName.ToLowerInvariant();

            bool matched = false;
            for (int i = 0; i < rules.Count; i++)
            {
                string r = rules[i];
                if (string.IsNullOrEmpty(r)) continue;
                r = r.ToLowerInvariant();
                if (r.EndsWith(".exe")) r = Path.GetFileNameWithoutExtension(r);

                if (pName == r || pName.Contains(r))
                {
                    matched = true;
                    break;
                }
            }

            if (matched && !WindowController.IsBorderless(hWnd))
            {
                _processedWindows.Add(hWnd);
                WindowController.MakeBorderless(hWnd, ConfigManager.Current.TargetMonitorIndex);
            }
        }

        public static void ResetProcessed(IntPtr hWnd)
        {
            _processedWindows.Remove(hWnd);
        }

        public static void ClearProcessed()
        {
            _processedWindows.Clear();
            _lastCheckedFg = IntPtr.Zero;
        }
    }
}
