using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

namespace BorderlessForge
{
    public class HotkeyConfig
    {
        public bool Enabled { get; set; }
        public bool Ctrl { get; set; }
        public bool Alt { get; set; }
        public bool Shift { get; set; }
        public bool Win { get; set; }
        public int KeyCode { get; set; }

        public HotkeyConfig()
        {
            Enabled = true;
            Ctrl = false;
            Alt = true;
            Shift = false;
            Win = false;
            KeyCode = (int)Keys.F11;
        }

        public uint GetModifiers()
        {
            uint mod = Win32.MOD_NOREPEAT;
            if (Alt) mod |= Win32.MOD_ALT;
            if (Ctrl) mod |= Win32.MOD_CONTROL;
            if (Shift) mod |= Win32.MOD_SHIFT;
            if (Win) mod |= Win32.MOD_WIN;
            return mod;
        }

        public string ToDisplayString()
        {
            if (!Enabled) return "Отключено";
            List<string> parts = new List<string>();
            if (Ctrl) parts.Add("Ctrl");
            if (Alt) parts.Add("Alt");
            if (Shift) parts.Add("Shift");
            if (Win) parts.Add("Win");

            Keys k = (Keys)KeyCode;
            parts.Add(FormatKey(k));
            return string.Join(" + ", parts.ToArray());
        }

        public static string FormatKey(Keys key)
        {
            switch (key)
            {
                case Keys.Return: return "Enter";
                case Keys.Capital: return "CapsLock";
                case Keys.Escape: return "Esc";
                case Keys.Back: return "Backspace";
                default: return key.ToString();
            }
        }
    }

    public class AppSettings
    {
        public List<string> AutoRules { get; set; }
        public List<string> RecentGames { get; set; }
        public bool PlaySound { get; set; }
        public bool ShowNotification { get; set; }
        public bool StartWithWindows { get; set; }
        public bool StartMinimized { get; set; }
        public bool ForceTopMost { get; set; }
        public bool AutoCheckUpdates { get; set; }
        public int TargetMonitorIndex { get; set; } // -1 = Auto/Current
        public HotkeyConfig PrimaryHotkey { get; set; }
        public HotkeyConfig SecondaryHotkey { get; set; }

        public AppSettings()
        {
            AutoRules = new List<string>();
            RecentGames = new List<string>();
            PlaySound = true;
            ShowNotification = true;
            StartWithWindows = false;
            StartMinimized = false;
            ForceTopMost = false;
            AutoCheckUpdates = true;
            TargetMonitorIndex = -1;

            PrimaryHotkey = new HotkeyConfig
            {
                Enabled = true,
                Alt = true,
                Ctrl = false,
                Shift = false,
                Win = false,
                KeyCode = (int)Keys.F11
            };

            SecondaryHotkey = new HotkeyConfig
            {
                Enabled = true,
                Alt = true,
                Ctrl = true,
                Shift = false,
                Win = false,
                KeyCode = (int)Keys.F
            };
        }
    }

    public static class ConfigManager
    {
        private static readonly string ConfigPath = Path.Combine(
            AppDomain.CurrentDomain.BaseDirectory,
            "borderless_config.json"
        );

        private const string RunRegistryKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string AppRegistryName = "BorderlessForge";

        public static AppSettings Current { get; private set; }

        static ConfigManager()
        {
            Load();
        }

        public static void Load()
        {
            try
            {
                if (File.Exists(ConfigPath))
                {
                    string json = File.ReadAllText(ConfigPath);
                    JavaScriptSerializer serializer = new JavaScriptSerializer();
                    Current = serializer.Deserialize<AppSettings>(json);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("Config load error: " + ex.Message);
            }

            if (Current == null)
            {
                Current = new AppSettings();
            }

            if (Current.AutoRules == null) Current.AutoRules = new List<string>();
            if (Current.RecentGames == null) Current.RecentGames = new List<string>();

            if (Current.PrimaryHotkey == null)
            {
                Current.PrimaryHotkey = new HotkeyConfig
                {
                    Enabled = true,
                    Alt = true,
                    KeyCode = (int)Keys.F11
                };
            }

            if (Current.SecondaryHotkey == null)
            {
                Current.SecondaryHotkey = new HotkeyConfig
                {
                    Enabled = true,
                    Ctrl = true,
                    Alt = true,
                    KeyCode = (int)Keys.F
                };
            }

            // Check actual registry state for autostart
            Current.StartWithWindows = CheckAutostartRegistry();
        }

        public static void Save()
        {
            try
            {
                JavaScriptSerializer serializer = new JavaScriptSerializer();
                string json = serializer.Serialize(Current);
                File.WriteAllText(ConfigPath, json);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("Config save error: " + ex.Message);
            }
        }

        public static bool CheckAutostartRegistry()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunRegistryKey, false))
                {
                    if (key != null)
                    {
                        object val = key.GetValue(AppRegistryName);
                        return val != null;
                    }
                }
            }
            catch {}
            return false;
        }

        public static void SetAutostart(bool enable)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunRegistryKey, true))
                {
                    if (key != null)
                    {
                        if (enable)
                        {
                            string exePath = "\"" + Application.ExecutablePath + "\" -minimized";
                            key.SetValue(AppRegistryName, exePath);
                        }
                        else
                        {
                            key.DeleteValue(AppRegistryName, false);
                        }
                    }
                }
                Current.StartWithWindows = enable;
                Save();
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Не удалось изменить автозагрузку: " + ex.Message,
                    "Ошибка реестра",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning
                );
            }
        }

        public static void AddRecentGame(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            if (Current.RecentGames.Contains(path))
            {
                Current.RecentGames.Remove(path);
            }
            Current.RecentGames.Insert(0, path);
            if (Current.RecentGames.Count > 10)
            {
                Current.RecentGames.RemoveAt(Current.RecentGames.Count - 1);
            }
            Save();
        }
    }
}
