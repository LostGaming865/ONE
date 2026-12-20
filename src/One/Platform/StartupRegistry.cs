using System.ComponentModel;
using System.Diagnostics;
using Microsoft.Win32;
using One.Core.Detection;
using One.Core.Services;

namespace One.Platform;

/// <summary>
/// The real Windows autostart entries: the Run keys and the Startup folders, with Task Manager's
/// on/off state from Explorer\StartupApproved. Entries of all users (HKLM, common Startup folder)
/// are changed through reg.exe with one UAC prompt when ONE does not run as admin.
/// </summary>
public sealed class StartupRegistry : IStartupStore
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved";

    public IReadOnlyList<StartupEntry> ReadAll()
    {
        var list = new List<StartupEntry>();
        ReadRun(list, StartupLocation.UserRun, RegistryHive.CurrentUser, RegistryView.Default);
        ReadRun(list, StartupLocation.MachineRun, RegistryHive.LocalMachine, RegistryView.Registry64);
        if (Environment.Is64BitOperatingSystem)
            ReadRun(list, StartupLocation.MachineRun32, RegistryHive.LocalMachine, RegistryView.Registry32);
        ReadFolder(list, StartupLocation.UserStartupFolder, Environment.GetFolderPath(Environment.SpecialFolder.Startup));
        ReadFolder(list, StartupLocation.CommonStartupFolder, Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup));
        return list;
    }

    private static void ReadRun(List<StartupEntry> list, StartupLocation where, RegistryHive hive, RegistryView view)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, view);
            using var key = baseKey.OpenSubKey(RunKey);
            if (key == null) return;
            foreach (var name in key.GetValueNames())
            {
                if (name.Length == 0 || key.GetValue(name) is not string command) continue;
                if (where == StartupLocation.UserRun && name == "ONE") continue; // ONE itself
                var (exe, args) = StartupApps.SplitCommand(Environment.ExpandEnvironmentVariables(command));
                list.Add(new StartupEntry(where, name, exe, args, IsApproved(where, name)));
            }
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { }
    }

    private static void ReadFolder(List<StartupEntry> list, StartupLocation where, string folder)
    {
        if (folder.Length == 0 || !Directory.Exists(folder)) return;
        IEnumerable<string> files;
        try { files = Directory.EnumerateFiles(folder, "*.lnk").ToList(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return; }
        foreach (var lnk in files)
        {
            try
            {
                var info = LnkParser.Parse(File.ReadAllBytes(lnk));
                if (info == null) continue;
                var target = info.TargetPath != null
                    ? Environment.ExpandEnvironmentVariables(info.TargetPath)
                    : info.RelativePath != null
                        ? Path.GetFullPath(Path.Combine(folder, Environment.ExpandEnvironmentVariables(info.RelativePath)))
                        : null;
                if (target == null) continue;
                var name = Path.GetFileName(lnk);
                list.Add(new StartupEntry(where, name, target, info.Arguments, IsApproved(where, name)));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { }
        }
    }

    // ---- Task Manager's on/off -----------------------------------------

    /// <summary>Which StartupApproved key holds the on/off state of an entry.</summary>
    private static (RegistryHive Hive, string SubKey) ApprovalKey(StartupLocation where) => where switch
    {
        StartupLocation.UserRun => (RegistryHive.CurrentUser, ApprovedKey + @"\Run"),
        StartupLocation.MachineRun => (RegistryHive.LocalMachine, ApprovedKey + @"\Run"),
        StartupLocation.MachineRun32 => (RegistryHive.LocalMachine, ApprovedKey + @"\Run32"),
        StartupLocation.UserStartupFolder => (RegistryHive.CurrentUser, ApprovedKey + @"\StartupFolder"),
        _ => (RegistryHive.LocalMachine, ApprovedKey + @"\StartupFolder"),
    };

    /// <summary>12 bytes: an odd first byte (03, 07) means off, followed by when it was turned off. No value means on.</summary>
    private static bool IsApproved(StartupLocation where, string name)
    {
        try
        {
            var (hive, sub) = ApprovalKey(where);
            using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
            using var key = baseKey.OpenSubKey(sub);
            return key?.GetValue(name) is not byte[] { Length: > 0 } data || (data[0] & 1) == 0;
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return true;
        }
    }

    private static byte[] ApprovalValue(bool enabled)
    {
        var data = new byte[12];
        if (enabled)
        {
            data[0] = 0x02;
        }
        else
        {
            data[0] = 0x03;
            BitConverter.GetBytes(DateTime.UtcNow.ToFileTimeUtc()).CopyTo(data, 4);
        }
        return data;
    }

    public bool SetApproved(StartupEntry entry, bool enabled)
    {
        var (hive, sub) = ApprovalKey(entry.Location);
        var data = ApprovalValue(enabled);
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
            using var key = baseKey.CreateSubKey(sub, writable: true);
            key.SetValue(entry.Name, data, RegistryValueKind.Binary);
            return true;
        }
        catch (Exception e) when (hive == RegistryHive.LocalMachine && e is UnauthorizedAccessException or System.Security.SecurityException)
        {
            // Entries for all users: ask once for admin rights and let reg.exe write the same value.
            if (entry.Name.Contains('"')) throw new InvalidOperationException("This autostart entry has a name ONE cannot change.");
            var hex = Convert.ToHexString(data);
            return RunElevated("reg.exe", $"add \"HKLM\\{sub}\" /v \"{entry.Name}\" /t REG_BINARY /d {hex} /f /reg:64");
        }
    }

    // ---- ONE's own entries ---------------------------------------------

    public void AddUserRun(string name, string command)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey, writable: true);
        key.SetValue(name, command, RegistryValueKind.String);
        // A leftover "off" from Task Manager would keep the new entry from starting.
        using var approved = Registry.CurrentUser.OpenSubKey(ApprovedKey + @"\Run", writable: true);
        approved?.DeleteValue(name, throwOnMissingValue: false);
    }

    public void RemoveUserRun(string name)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
        key?.DeleteValue(name, throwOnMissingValue: false);
        using var approved = Registry.CurrentUser.OpenSubKey(ApprovedKey + @"\Run", writable: true);
        approved?.DeleteValue(name, throwOnMissingValue: false);
    }

    /// <summary>Runs a command with a UAC prompt. False when the user says no.</summary>
    private static bool RunElevated(string file, string args)
    {
        var psi = new ProcessStartInfo(file, args)
        {
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden,
        };
        try
        {
            using var p = Process.Start(psi);
            if (p == null) return false;
            if (!p.WaitForExit(30000)) throw new InvalidOperationException("Windows did not answer in time.");
            if (p.ExitCode != 0) throw new InvalidOperationException("Windows refused to change the autostart entry.");
            return true;
        }
        catch (Win32Exception e) when (e.NativeErrorCode == 1223) // user clicked "No"
        {
            return false;
        }
    }
}
