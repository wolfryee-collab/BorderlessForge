using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace BorderlessForge
{
    public class ReleaseUpdateInfo
    {
        public string LatestVersionString { get; set; }
        public Version LatestVersion { get; set; }
        public string ReleaseTitle { get; set; }
        public string ReleaseNotes { get; set; }
        public string HtmlUrl { get; set; }
        public string ExeDownloadUrl { get; set; }
        public bool IsUpdateAvailable { get; set; }
    }

    public static class AutoUpdater
    {
        public const string CurrentVersionString = "1.2.0";
        public static readonly Version CurrentVersion = new Version(CurrentVersionString);

        private const string LatestReleaseApiUrl = "https://api.github.com/repos/wolfryee-collab/BorderlessForge/releases/latest";

        /// <summary>
        /// Checks GitHub Releases asynchronously for a newer version of BorderlessForge.
        /// </summary>
        public static void CheckForUpdatesAsync(Action<ReleaseUpdateInfo, string> callback)
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    // Ensure TLS 1.2 is enabled on .NET Framework 4.x
                    ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;

                    HttpWebRequest req = (HttpWebRequest)WebRequest.Create(LatestReleaseApiUrl);
                    req.Method = "GET";
                    req.UserAgent = "BorderlessForge-Updater/" + CurrentVersionString;
                    req.Accept = "application/vnd.github+json";
                    req.Timeout = 10000;
                    req.ReadWriteTimeout = 10000;

                    string json;
                    using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                    using (Stream stream = resp.GetResponseStream())
                    using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
                    {
                        json = reader.ReadToEnd();
                    }

                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    Dictionary<string, object> data = ser.Deserialize<Dictionary<string, object>>(json);
                    if (data == null || !data.ContainsKey("tag_name"))
                    {
                        if (callback != null) callback(null, "Некорректный ответ сервера обновлений.");
                        return;
                    }

                    string tagName = Convert.ToString(data["tag_name"]).Trim();
                    string cleanVer = tagName.TrimStart('v', 'V').Split('-')[0];

                    Version remoteVer;
                    if (!Version.TryParse(cleanVer, out remoteVer))
                    {
                        if (callback != null) callback(null, "Не удалось распознать номер версии: " + tagName);
                        return;
                    }

                    string exeUrl = null;
                    if (data.ContainsKey("assets") && data["assets"] is System.Collections.ArrayList)
                    {
                        var assets = (System.Collections.ArrayList)data["assets"];
                        foreach (object item in assets)
                        {
                            var assetDict = item as Dictionary<string, object>;
                            if (assetDict != null && assetDict.ContainsKey("name") && assetDict.ContainsKey("browser_download_url"))
                            {
                                string name = Convert.ToString(assetDict["name"]);
                                if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                                {
                                    exeUrl = Convert.ToString(assetDict["browser_download_url"]);
                                    break;
                                }
                            }
                        }
                    }

                    ReleaseUpdateInfo info = new ReleaseUpdateInfo
                    {
                        LatestVersionString = cleanVer,
                        LatestVersion = remoteVer,
                        ReleaseTitle = data.ContainsKey("name") ? Convert.ToString(data["name"]) : tagName,
                        ReleaseNotes = data.ContainsKey("body") ? Convert.ToString(data["body"]) : "",
                        HtmlUrl = data.ContainsKey("html_url") ? Convert.ToString(data["html_url"]) : "https://github.com/wolfryee-collab/BorderlessForge/releases",
                        ExeDownloadUrl = exeUrl,
                        IsUpdateAvailable = remoteVer > CurrentVersion
                    };

                    if (callback != null) callback(info, null);
                }
                catch (Exception ex)
                {
                    if (callback != null) callback(null, ex.Message);
                }
            });
        }

        /// <summary>
        /// Downloads the new BorderlessForge.exe, writes an atomic self-replacing updater script,
        /// triggers it in the background, and exits the current instance so it restarts updated.
        /// </summary>
        public static void DownloadAndInstallAsync(
            ReleaseUpdateInfo info,
            Action<string> progressStatus,
            Action<string> onError,
            Action onReadyToExit)
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    if (info == null || string.IsNullOrEmpty(info.ExeDownloadUrl))
                    {
                        if (onError != null) onError("В релизе не найден файл BorderlessForge.exe для скачивания.");
                        return;
                    }

                    ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;

                    string currentExe = Application.ExecutablePath;
                    string dir = Path.GetDirectoryName(currentExe);
                    string tempNewExe = Path.Combine(dir, "BorderlessForge.update.tmp");

                    if (progressStatus != null) progressStatus("Скачивание v" + info.LatestVersionString + "...");

                    HttpWebRequest req = (HttpWebRequest)WebRequest.Create(info.ExeDownloadUrl);
                    req.UserAgent = "BorderlessForge-Updater/" + CurrentVersionString;
                    req.Timeout = 20000;
                    req.AllowAutoRedirect = true;

                    using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                    using (Stream netStream = resp.GetResponseStream())
                    using (FileStream fs = new FileStream(tempNewExe, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        byte[] buffer = new byte[16384];
                        int read;
                        long totalRead = 0;
                        long totalLen = resp.ContentLength;

                        while ((read = netStream.Read(buffer, 0, buffer.Length)) > 0)
                        {
                            fs.Write(buffer, 0, read);
                            totalRead += read;
                            if (totalLen > 0 && progressStatus != null)
                            {
                                int pct = (int)((totalRead * 100L) / totalLen);
                                progressStatus("Скачивание обновления: " + pct + "%");
                            }
                        }
                    }

                    // Basic sanity check on downloaded PE binary ("MZ" header & > 30 KB)
                    FileInfo fi = new FileInfo(tempNewExe);
                    if (!fi.Exists || fi.Length < 30720)
                    {
                        if (File.Exists(tempNewExe)) File.Delete(tempNewExe);
                        if (onError != null) onError("Скачанный файл поврежден или неполный.");
                        return;
                    }

                    byte[] header = new byte[2];
                    using (FileStream checkFs = new FileStream(tempNewExe, FileMode.Open, FileAccess.Read))
                    {
                        checkFs.Read(header, 0, 2);
                    }
                    if (header[0] != (byte)'M' || header[1] != (byte)'Z')
                    {
                        File.Delete(tempNewExe);
                        if (onError != null) onError("Скачанный файл не является исполняемым приложением Windows.");
                        return;
                    }

                    if (progressStatus != null) progressStatus("Установка и перезапуск...");

                    int currentPid = Process.GetCurrentProcess().Id;
                    string updaterBat = Path.Combine(Path.GetTempPath(), "bf_updater_" + currentPid + ".cmd");

                    // Wait for current PID to exit, swap binary, relaunch, and clean up .cmd
                    StringBuilder bat = new StringBuilder();
                    bat.AppendLine("@echo off");
                    bat.AppendLine("chcp 65001 >nul");
                    bat.AppendLine("set /a tries=0");
                    bat.AppendLine(":waitloop");
                    bat.AppendLine("tasklist /FI \"PID eq " + currentPid + "\" 2>NUL | find /I \"" + currentPid + "\" >NUL");
                    bat.AppendLine("if \"%ERRORLEVEL%\"==\"0\" (");
                    bat.AppendLine("    set /a tries+=1");
                    bat.AppendLine("    if %tries% GEQ 25 goto replace");
                    bat.AppendLine("    ping 127.0.0.1 -n 2 >NUL");
                    bat.AppendLine("    goto waitloop");
                    bat.AppendLine(")");
                    bat.AppendLine(":replace");
                    bat.AppendLine("move /Y \"" + tempNewExe + "\" \"" + currentExe + "\" >NUL 2>&1");
                    bat.AppendLine("if exist \"" + tempNewExe + "\" (");
                    bat.AppendLine("    ping 127.0.0.1 -n 2 >NUL");
                    bat.AppendLine("    copy /Y \"" + tempNewExe + "\" \"" + currentExe + "\" >NUL 2>&1");
                    bat.AppendLine("    del /F /Q \"" + tempNewExe + "\" >NUL 2>&1");
                    bat.AppendLine(")");
                    bat.AppendLine("start \"\" \"" + currentExe + "\"");
                    bat.AppendLine("del /F /Q \"%~f0\" >NUL 2>&1");

                    File.WriteAllText(updaterBat, bat.ToString(), new UTF8Encoding(false));

                    ProcessStartInfo psi = new ProcessStartInfo
                    {
                        FileName = "cmd.exe",
                        Arguments = "/C \"" + updaterBat + "\"",
                        CreateNoWindow = true,
                        UseShellExecute = false,
                        WindowStyle = ProcessWindowStyle.Hidden
                    };
                    Process.Start(psi);

                    if (onReadyToExit != null) onReadyToExit();
                }
                catch (Exception ex)
                {
                    if (onError != null) onError("Ошибка обновления: " + ex.Message);
                }
            });
        }
    }
}
