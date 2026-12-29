using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("Strawberry Launcher 安装程序")]
[assembly: AssemblyDescription("Strawberry Launcher 安装程序")]
[assembly: AssemblyCompany("Strawberry")]
[assembly: AssemblyProduct("Strawberry Launcher")]
[assembly: AssemblyCopyright("Copyright (c) Strawberry")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

internal static class NativeMethods
{
    [DllImport("shell32.dll")]
    internal static extern void SHChangeNotify(int eventId, uint flags, IntPtr item1, IntPtr item2);
}

public static class InstallerLogic
{
    public const string AppName = "Strawberry Launcher";
    public const string AppVersion = "1.12.7";
    public const string ExeName = "StrawberryLauncher.exe";
    public const string DefaultUrl = "https://simplemcserver.com/api/download/launcher/windows/release";
    public const string Publisher = "Strawberry";
    public const string Website = "https://simplemcserver.com/";
    public const string UninstallKeyName = "StrawberryLauncher";

    public static string DefaultInstallDir()
    {
        // Always resolve the current Windows user at runtime; never hard-code a profile path.
        string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (string.IsNullOrEmpty(profile)) profile = Environment.GetEnvironmentVariable("USERPROFILE");
        if (string.IsNullOrEmpty(profile))
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            profile = Path.GetFullPath(Path.Combine(local, "..", ".."));
        }
        return Path.Combine(profile, "StrawberryLauncher");
    }

    public static void Install(string url, string installDir, Action<int, string> report)
    {
        if (string.IsNullOrEmpty(url))
            throw new InvalidOperationException("下载地址不能为空。");
        Uri uri;
        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            throw new InvalidOperationException("下载地址无效，必须是 http 或 https 地址。");
        if (string.IsNullOrEmpty(installDir))
            throw new InvalidOperationException("安装目录不能为空。");

        installDir = Path.GetFullPath(installDir);
        CheckNotRunning();

        if (report != null) report(0, "准备下载软件本体...");
        string tempZip = Path.Combine(Path.GetTempPath(), "strawberry-" + Guid.NewGuid().ToString("N") + ".zip");
        try
        {
            DownloadWithRetry(url.Trim(), tempZip, report);

            if (report != null) report(5, "正在校验压缩包...");
            string prefix;
            string exeEntryName;
            FindExecutableEntry(tempZip, out prefix, out exeEntryName);

            if (report != null) report(8, "正在解压软件本体...");
            ExtractZip(tempZip, installDir, prefix, report);

            string exePath = Path.Combine(installDir, ExeName);
            if (!File.Exists(exePath))
                throw new InvalidOperationException("解压后没有找到 " + ExeName + "，压缩包结构不正确。");

            if (report != null) report(92, "正在写入注册表与快捷方式...");
            CopyUninstaller(installDir);
            CreateShortcuts(installDir);
            WriteRegistry(installDir);
            NativeMethods.SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);

            if (report != null) report(100, "安装完成");
        }
        finally
        {
            try { if (File.Exists(tempZip)) File.Delete(tempZip); } catch { }
        }
    }

    static void CheckNotRunning()
    {
        foreach (Process p in Process.GetProcessesByName("StrawberryLauncher"))
        {
            try { p.Dispose(); } catch { }
            throw new InvalidOperationException("Strawberry Launcher 正在运行，请先关闭后再安装。");
        }
        foreach (Process p in Process.GetProcessesByName("theseus_gui"))
        {
            try { p.Dispose(); } catch { }
            throw new InvalidOperationException("Strawberry Launcher 正在运行，请先关闭后再安装。");
        }
    }

    static void DownloadWithRetry(string url, string destination, Action<int, string> report)
    {
        ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | SecurityProtocolType.Tls11 | SecurityProtocolType.Tls;
        Exception lastError = null;
        for (int attempt = 1; attempt <= 3; attempt++)
        {
            try
            {
                HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url);
                request.UserAgent = "StrawberryLauncherInstaller/1.0";
                request.Timeout = 30000;
                request.ReadWriteTimeout = 60000;
                request.AllowAutoRedirect = true;
                request.AutomaticDecompression = DecompressionMethods.None;
                using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
                {
                    long total = response.ContentLength;
                    long done = 0;
                    DateTime lastReport = DateTime.MinValue;
                    using (Stream input = response.GetResponseStream())
                    using (FileStream output = File.Create(destination))
                    {
                        byte[] buffer = new byte[81920];
                        int read;
                        while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                        {
                            output.Write(buffer, 0, read);
                            done += read;
                            DateTime now = DateTime.UtcNow;
                            if (report != null && (now - lastReport).TotalMilliseconds >= 120)
                            {
                                lastReport = now;
                                int percent = total > 0 ? (int)Math.Min(4, done * 4L / total) : 0;
                                string message = total > 0
                                    ? string.Format("正在下载软件本体... {0:N1} / {1:N1} MB", done / 1048576.0, total / 1048576.0)
                                    : string.Format("正在下载软件本体... {0:N1} MB", done / 1048576.0);
                                report(percent, message);
                            }
                        }
                    }
                }
                return;
            }
            catch (Exception ex)
            {
                lastError = ex;
                try { if (File.Exists(destination)) File.Delete(destination); } catch { }
                if (attempt < 3)
                {
                    Thread.Sleep(1500);
                }
            }
        }
        throw new InvalidOperationException("下载安装包失败：" + (lastError != null ? lastError.Message : "未知错误"), lastError);
    }

    static void FindExecutableEntry(string zipPath, out string prefix, out string exeEntryName)
    {
        prefix = "";
        exeEntryName = null;
        using (ZipArchive archive = ZipFile.OpenRead(zipPath))
        {
            ZipArchiveEntry found = null;
            foreach (ZipArchiveEntry entry in archive.Entries)
            {
                string normalized = entry.FullName.Replace('\\', '/');
                if (normalized.EndsWith("/", StringComparison.Ordinal)) continue;
                string fileName = normalized.Substring(normalized.LastIndexOf('/') + 1);
                if (string.Equals(fileName, ExeName, StringComparison.OrdinalIgnoreCase))
                {
                    if (found == null || normalized.Length < found.FullName.Replace('\\', '/').Length)
                        found = entry;
                }
            }
            if (found == null)
                throw new InvalidOperationException("安装包中缺少 " + ExeName + "。");
            string foundName = found.FullName.Replace('\\', '/');
            int slash = foundName.LastIndexOf('/');
            prefix = slash >= 0 ? foundName.Substring(0, slash + 1) : "";
            exeEntryName = foundName;
            if (prefix.Length > 0)
            {
                bool allMatch = true;
                foreach (ZipArchiveEntry entry in archive.Entries)
                {
                    string name = entry.FullName.Replace('\\', '/');
                    if (!name.StartsWith(prefix, StringComparison.Ordinal)) { allMatch = false; break; }
                }
                if (!allMatch) prefix = "";
            }
        }
    }

    static void ExtractZip(string zipPath, string installDir, string prefix, Action<int, string> report)
    {
        Directory.CreateDirectory(installDir);
        string root = Path.GetFullPath(installDir);
        string rootWithSeparator = root.EndsWith(Path.DirectorySeparatorChar.ToString()) ? root : root + Path.DirectorySeparatorChar;

        using (ZipArchive archive = ZipFile.OpenRead(zipPath))
        {
            long totalBytes = 0;
            foreach (ZipArchiveEntry entry in archive.Entries) totalBytes += entry.Length;
            long doneBytes = 0;
            DateTime lastReport = DateTime.MinValue;
            foreach (ZipArchiveEntry entry in archive.Entries)
            {
                string name = entry.FullName.Replace('\\', '/');
                if (prefix.Length > 0)
                {
                    if (!name.StartsWith(prefix, StringComparison.Ordinal)) continue;
                    name = name.Substring(prefix.Length);
                }
                if (name.Length == 0) continue;
                if (name.IndexOf("..", StringComparison.Ordinal) >= 0)
                    throw new InvalidOperationException("压缩包中包含非法路径：" + entry.FullName);
                string relative = name.Replace('/', Path.DirectorySeparatorChar);
                string destination = Path.GetFullPath(Path.Combine(root, relative));
                if (!destination.StartsWith(rootWithSeparator, StringComparison.OrdinalIgnoreCase) && !string.Equals(destination, root, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("压缩包中包含越界路径：" + entry.FullName);
                if (name.EndsWith("/", StringComparison.Ordinal) || entry.Length == 0 && entry.Name.Length == 0)
                {
                    Directory.CreateDirectory(destination);
                    continue;
                }
                string parent = Path.GetDirectoryName(destination);
                if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                entry.ExtractToFile(destination, true);
                doneBytes += entry.Length;
                DateTime now = DateTime.UtcNow;
                if (report != null && (now - lastReport).TotalMilliseconds >= 150)
                {
                    lastReport = now;
                    int percent = totalBytes > 0 ? 10 + (int)Math.Min(80, doneBytes * 80L / totalBytes) : 10;
                    report(percent, "正在解压软件本体...");
                }
            }
        }
    }

    static void CopyUninstaller(string installDir)
    {
        string source = Application.ExecutablePath;
        string destination = Path.Combine(installDir, "Uninstall.exe");
        if (!string.Equals(Path.GetFullPath(source), Path.GetFullPath(destination), StringComparison.OrdinalIgnoreCase))
            File.Copy(source, destination, true);
    }

    static void CreateShortcut(string linkPath, string targetPath, string workingDir, string arguments, string description)
    {
        string parent = Path.GetDirectoryName(linkPath);
        if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
        Type shellType = Type.GetTypeFromProgID("WScript.Shell");
        if (shellType == null) throw new InvalidOperationException("无法创建快捷方式：系统缺少 WScript.Shell。");
        dynamic shell = Activator.CreateInstance(shellType);
        dynamic shortcut = shell.CreateShortcut(linkPath);
        shortcut.TargetPath = targetPath;
        shortcut.WorkingDirectory = workingDir;
        shortcut.Description = description;
        shortcut.IconLocation = targetPath + ",0";
        if (!string.IsNullOrEmpty(arguments)) shortcut.Arguments = arguments;
        shortcut.Save();
    }

    static void CreateShortcuts(string installDir)
    {
        string exePath = Path.Combine(installDir, ExeName);
        string uninstaller = Path.Combine(installDir, "Uninstall.exe");
        string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        CreateShortcut(Path.Combine(desktop, "Strawberry Launcher.lnk"), exePath, installDir, "", "Strawberry Launcher");
        string programs = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
        string folder = Path.Combine(programs, "Strawberry Launcher");
        Directory.CreateDirectory(folder);
        try { DeleteFileIfExists(Path.Combine(folder, "Uninstall Strawberry Launcher.lnk")); } catch { }
        CreateShortcut(Path.Combine(folder, "Strawberry Launcher.lnk"), exePath, installDir, "", "Strawberry Launcher");
    }

    static void WriteRegistry(string installDir)
    {
        string exePath = Path.Combine(installDir, ExeName);
        string uninstaller = Path.Combine(installDir, "Uninstall.exe");
        long sizeBytes = DirectorySize(installDir);
        int sizeKb = (int)Math.Max(1L, (sizeBytes + 1023L) / 1024L);

        using (RegistryKey key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + UninstallKeyName))
        {
            if (key == null) throw new InvalidOperationException("无法写入卸载注册表项。");
            key.SetValue("DisplayName", AppName, RegistryValueKind.String);
            key.SetValue("DisplayVersion", AppVersion, RegistryValueKind.String);
            key.SetValue("Publisher", Publisher, RegistryValueKind.String);
            key.SetValue("InstallLocation", installDir, RegistryValueKind.String);
            key.SetValue("DisplayIcon", exePath + ",0", RegistryValueKind.String);
            key.SetValue("UninstallString", "\"" + uninstaller + "\" /uninstall", RegistryValueKind.String);
            key.SetValue("QuietUninstallString", "\"" + uninstaller + "\" /uninstall", RegistryValueKind.String);
            key.SetValue("URLInfoAbout", Website, RegistryValueKind.String);
            key.SetValue("NoModify", 1, RegistryValueKind.DWord);
            key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            key.SetValue("EstimatedSize", sizeKb, RegistryValueKind.DWord);
        }

        using (RegistryKey key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\App Paths\" + ExeName))
        {
            if (key != null)
            {
                key.SetValue("", exePath, RegistryValueKind.String);
                key.SetValue("Path", installDir, RegistryValueKind.String);
            }
        }

        using (RegistryKey key = Registry.CurrentUser.CreateSubKey(@"Software\Classes\strawberry"))
        {
            if (key != null)
            {
                key.SetValue("", "URL:Strawberry Launcher Protocol", RegistryValueKind.String);
                key.SetValue("URL Protocol", "", RegistryValueKind.String);
                using (RegistryKey cmd = key.CreateSubKey(@"shell\open\command"))
                    if (cmd != null) cmd.SetValue("", "\"" + exePath + "\" \"%1\"", RegistryValueKind.String);
                using (RegistryKey icon = key.CreateSubKey("DefaultIcon"))
                    if (icon != null) icon.SetValue("", exePath + ",0", RegistryValueKind.String);
            }
        }

        RegisterFileAssociation(".mrpack", "StrawberryLauncher.mrpack", "Strawberry Launcher Modpack", exePath);
        RegisterFileAssociation(".schem", "StrawberryLauncher.schematic", "Strawberry Launcher Schematic", exePath);
        RegisterFileAssociation(".schematic", "StrawberryLauncher.schematic", "Strawberry Launcher Schematic", exePath);
        RegisterFileAssociation(".litematic", "StrawberryLauncher.schematic", "Strawberry Launcher Schematic", exePath);
    }

    static void RegisterFileAssociation(string extension, string progId, string description, string exePath)
    {
        using (RegistryKey key = Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + extension))
            if (key != null) key.SetValue("", progId, RegistryValueKind.String);
        using (RegistryKey key = Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + progId))
        {
            if (key == null) return;
            key.SetValue("", description, RegistryValueKind.String);
            using (RegistryKey icon = key.CreateSubKey("DefaultIcon"))
                if (icon != null) icon.SetValue("", exePath + ",0", RegistryValueKind.String);
            using (RegistryKey cmd = key.CreateSubKey(@"shell\open\command"))
                if (cmd != null) cmd.SetValue("", "\"" + exePath + "\" \"%1\"", RegistryValueKind.String);
        }
    }

    static long DirectorySize(string path)
    {
        long size = 0;
        try
        {
            foreach (string file in Directory.GetFiles(path, "*", SearchOption.AllDirectories))
            {
                try { size += new FileInfo(file).Length; } catch { }
            }
        }
        catch { }
        return size;
    }

    public static string ReadInstallDir()
    {
        try
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + UninstallKeyName))
            {
                if (key != null)
                {
                    string value = key.GetValue("InstallLocation") as string;
                    if (!string.IsNullOrEmpty(value)) return value;
                }
            }
        }
        catch { }
        return Path.GetDirectoryName(Application.ExecutablePath);
    }

    static void DeleteRegistryKeyIfExists(string subkey)
    {
        try { Registry.CurrentUser.DeleteSubKeyTree(subkey, false); } catch { }
    }

    static void DeleteFileIfExists(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }

    static void DeleteDirectoryIfExists(string path, bool recursive)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, recursive); } catch { }
    }

    static void RemoveFileAssociation(string extension, string progId)
    {
        try
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Classes\" + extension, true))
            {
                if (key != null)
                {
                    string current = key.GetValue("") as string;
                    if (string.Equals(current, progId, StringComparison.OrdinalIgnoreCase))
                        key.DeleteValue("", false);
                }
            }
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Classes\" + extension, false))
            {
                if (key != null && key.ValueCount == 0 && key.SubKeyCount == 0)
                    Registry.CurrentUser.DeleteSubKey(@"Software\Classes\" + extension, false);
            }
        }
        catch { }
    }

    public static void Uninstall(bool silent)
    {
        if (!silent)
        {
            DialogResult answer = MessageBox.Show(
                "确定要卸载 Strawberry Launcher 吗？\n\n用户数据（游戏实例、存档、设置）会保留在 %APPDATA%\\com.simplemcserver.strawberrylauncher。",
                "卸载 Strawberry Launcher",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);
            if (answer != DialogResult.Yes) return;
        }

        string installDir = ReadInstallDir();
        if (string.IsNullOrEmpty(installDir))
            installDir = Path.GetDirectoryName(Application.ExecutablePath);

        foreach (Process p in Process.GetProcessesByName("StrawberryLauncher"))
        {
            try { p.Dispose(); } catch { }
            if (!silent)
            {
                MessageBox.Show("Strawberry Launcher 正在运行，请先关闭后再卸载。", "卸载", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            throw new InvalidOperationException("Strawberry Launcher 正在运行，请先关闭后再卸载。");
        }

        DeleteFileIfExists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Strawberry Launcher.lnk"));
        DeleteDirectoryIfExists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Strawberry Launcher"), true);

        DeleteRegistryKeyIfExists(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + UninstallKeyName);
        DeleteRegistryKeyIfExists(@"Software\Microsoft\Windows\CurrentVersion\App Paths\" + ExeName);
        DeleteRegistryKeyIfExists(@"Software\Classes\strawberry");
        DeleteRegistryKeyIfExists(@"Software\Classes\StrawberryLauncher.mrpack");
        DeleteRegistryKeyIfExists(@"Software\Classes\StrawberryLauncher.schematic");
        RemoveFileAssociation(".mrpack", "StrawberryLauncher.mrpack");
        RemoveFileAssociation(".schem", "StrawberryLauncher.schematic");
        RemoveFileAssociation(".schematic", "StrawberryLauncher.schematic");
        RemoveFileAssociation(".litematic", "StrawberryLauncher.schematic");
        NativeMethods.SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);

        if (!silent)
        {
            MessageBox.Show("Strawberry Launcher 已卸载。\n用户数据已保留。", "卸载完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        ScheduleDeleteDirectory(installDir);
    }

    static void ScheduleDeleteDirectory(string directory)
    {
        try
        {
            if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory)) return;
            string bat = Path.Combine(Path.GetTempPath(), "strawberry-uninstall-" + Guid.NewGuid().ToString("N") + ".bat");
            string quoted = directory.Replace("\"", "");
            string content =
                "@echo off\r\n" +
                "setlocal\r\n" +
                "set /a tries=0\r\n" +
                "ping -n 3 127.0.0.1 >nul\r\n" +
                ":retry\r\n" +
                "if not exist \"" + quoted + "\" goto done\r\n" +
                "rmdir /s /q \"" + quoted + "\" >nul 2>&1\r\n" +
                "if not exist \"" + quoted + "\" goto done\r\n" +
                "set /a tries+=1\r\n" +
                "if %tries% GEQ 10 goto done\r\n" +
                "ping -n 2 127.0.0.1 >nul\r\n" +
                "goto retry\r\n" +
                ":done\r\n" +
                "del \"%~f0\" >nul 2>&1\r\n";
            File.WriteAllText(bat, content, Encoding.Default);
            ProcessStartInfo info = new ProcessStartInfo("cmd.exe", "/c \"" + bat + "\"");
            info.WindowStyle = ProcessWindowStyle.Hidden;
            info.CreateNoWindow = true;
            Process.Start(info);
        }
        catch { }
    }
}

internal static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        UiScale.Initialize();
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        string exeName = Path.GetFileName(Application.ExecutablePath);
        bool uninstall = string.Equals(exeName, "Uninstall.exe", StringComparison.OrdinalIgnoreCase);
        bool silent = false;
        string url = InstallerLogic.DefaultUrl;
        string dir = InstallerLogic.DefaultInstallDir();
        foreach (string arg in args)
        {
            if (string.Equals(arg, "/uninstall", StringComparison.OrdinalIgnoreCase) || string.Equals(arg, "--uninstall", StringComparison.OrdinalIgnoreCase)) uninstall = true;
            else if (string.Equals(arg, "/silent", StringComparison.OrdinalIgnoreCase) || string.Equals(arg, "--silent", StringComparison.OrdinalIgnoreCase)) silent = true;
            else if (arg.StartsWith("--url=", StringComparison.OrdinalIgnoreCase)) url = arg.Substring(6);
            else if (arg.StartsWith("--dir=", StringComparison.OrdinalIgnoreCase)) dir = arg.Substring(6);
        }

        if (uninstall)
        {
            try
            {
                InstallerLogic.Uninstall(silent);
                return 0;
            }
            catch (Exception ex)
            {
                if (silent) LogError(ex.ToString());
                else MessageBox.Show("卸载失败：" + ex.Message, "Strawberry Launcher", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }

        if (silent)
        {
            try
            {
                InstallerLogic.Install(url, dir, null);
                return 0;
            }
            catch (Exception ex)
            {
                LogError(ex.ToString());
                return 1;
            }
        }

        Application.ThreadException += delegate(object sender, System.Threading.ThreadExceptionEventArgs e)
        {
            LogError(e.Exception.ToString());
            MessageBox.Show("安装器异常：" + e.Exception.Message, "Strawberry Launcher", MessageBoxButtons.OK, MessageBoxIcon.Error);
        };
        try
        {
            Application.Run(new InstallerForm(url, dir));
        }
        catch (Exception ex)
        {
            LogError(ex.ToString());
            MessageBox.Show("安装器启动失败：" + ex.Message, "Strawberry Launcher", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
        return 0;
    }

    static void LogError(string text)
    {
        try
        {
            File.AppendAllText(Path.Combine(Path.GetTempPath(), "StrawberryLauncherSetup.log"), DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + text + Environment.NewLine, Encoding.UTF8);
        }
        catch { }
    }
}
