using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace BorderlessForge
{
    /// <summary>
    /// Dedicated Win32 Message-Only NativeWindow for receiving WM_HOTKEY messages.
    /// Its handle is created once at startup and NEVER recreated when MainForm changes
    /// ShowInTaskbar, WindowState, or FormBorderStyle (unlike WinForms Form.Handle).
    /// Also implements automatic retry if a hotkey is temporarily busy during Windows boot.
    /// </summary>
    public sealed class GlobalHotkeyReceiver : NativeWindow, IDisposable
    {
        private const int HOTKEY_ID_PRIMARY = 9001;
        private const int HOTKEY_ID_SECONDARY = 9002;
        private static readonly IntPtr HWND_MESSAGE = new IntPtr(-3);

        public event Action HotkeyPressed;

        public bool PrimaryRegistered { get; private set; }
        public bool SecondaryRegistered { get; private set; }
        public int PrimaryLastError { get; private set; }
        public int SecondaryLastError { get; private set; }

        private Timer _retryTimer;
        private int _retryAttempts = 0;

        public GlobalHotkeyReceiver()
        {
            CreateParams cp = new CreateParams
            {
                Caption = "BorderlessForge_HotkeySink",
                Parent = HWND_MESSAGE
            };
            CreateHandle(cp);
        }

        public void RegisterConfiguredHotkeys()
        {
            if (Handle == IntPtr.Zero) return;

            Win32.UnregisterHotKey(Handle, HOTKEY_ID_PRIMARY);
            Win32.UnregisterHotKey(Handle, HOTKEY_ID_SECONDARY);

            PrimaryRegistered = false;
            SecondaryRegistered = false;
            PrimaryLastError = 0;
            SecondaryLastError = 0;

            var s = ConfigManager.Current;
            if (s == null) return;

            bool needRetry = false;

            if (s.PrimaryHotkey != null && s.PrimaryHotkey.Enabled && s.PrimaryHotkey.KeyCode > 0)
            {
                uint mod = s.PrimaryHotkey.GetModifiers();
                uint vk = (uint)s.PrimaryHotkey.KeyCode;
                PrimaryRegistered = Win32.RegisterHotKey(Handle, HOTKEY_ID_PRIMARY, mod, vk);
                if (!PrimaryRegistered)
                {
                    PrimaryLastError = Marshal.GetLastWin32Error();
                    // Fallback without MOD_NOREPEAT on older builds or specific drivers
                    PrimaryRegistered = Win32.RegisterHotKey(Handle, HOTKEY_ID_PRIMARY, mod & ~Win32.MOD_NOREPEAT, vk);
                    if (!PrimaryRegistered) needRetry = true;
                }
            }

            if (s.SecondaryHotkey != null && s.SecondaryHotkey.Enabled && s.SecondaryHotkey.KeyCode > 0)
            {
                // Avoid duplicate registration if secondary is identical to primary
                bool sameAsPrimary = s.PrimaryHotkey != null &&
                                     s.PrimaryHotkey.Enabled &&
                                     s.PrimaryHotkey.KeyCode == s.SecondaryHotkey.KeyCode &&
                                     s.PrimaryHotkey.GetModifiers() == s.SecondaryHotkey.GetModifiers();

                if (!sameAsPrimary)
                {
                    uint mod = s.SecondaryHotkey.GetModifiers();
                    uint vk = (uint)s.SecondaryHotkey.KeyCode;
                    SecondaryRegistered = Win32.RegisterHotKey(Handle, HOTKEY_ID_SECONDARY, mod, vk);
                    if (!SecondaryRegistered)
                    {
                        SecondaryLastError = Marshal.GetLastWin32Error();
                        SecondaryRegistered = Win32.RegisterHotKey(Handle, HOTKEY_ID_SECONDARY, mod & ~Win32.MOD_NOREPEAT, vk);
                        if (!SecondaryRegistered) needRetry = true;
                    }
                }
                else
                {
                    SecondaryRegistered = PrimaryRegistered;
                }
            }

            if (needRetry)
            {
                StartRetryTimer();
            }
            else
            {
                StopRetryTimer();
            }
        }

        private void StartRetryTimer()
        {
            _retryAttempts = 0;
            if (_retryTimer == null)
            {
                _retryTimer = new Timer();
                _retryTimer.Interval = 2500;
                _retryTimer.Tick += (s, e) =>
                {
                    _retryAttempts++;
                    if (_retryAttempts > 8)
                    {
                        StopRetryTimer();
                        return;
                    }
                    RegisterConfiguredHotkeys();
                };
            }
            _retryTimer.Start();
        }

        private void StopRetryTimer()
        {
            if (_retryTimer != null)
            {
                _retryTimer.Stop();
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Win32.WM_HOTKEY)
            {
                int id = m.WParam.ToInt32();
                if (id == HOTKEY_ID_PRIMARY || id == HOTKEY_ID_SECONDARY)
                {
                    if (HotkeyPressed != null)
                    {
                        HotkeyPressed();
                    }
                    return;
                }
            }
            base.WndProc(ref m);
        }

        public void UnregisterAll()
        {
            StopRetryTimer();
            if (Handle != IntPtr.Zero)
            {
                Win32.UnregisterHotKey(Handle, HOTKEY_ID_PRIMARY);
                Win32.UnregisterHotKey(Handle, HOTKEY_ID_SECONDARY);
            }
        }

        public void Dispose()
        {
            UnregisterAll();
            if (_retryTimer != null)
            {
                _retryTimer.Dispose();
                _retryTimer = null;
            }
            if (Handle != IntPtr.Zero)
            {
                DestroyHandle();
            }
        }
    }
}
