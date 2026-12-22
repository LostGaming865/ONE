using System.ComponentModel;
using System.Diagnostics;
using System.Security;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using One.Core.Models;

namespace One.Platform;

/// <summary>
/// Lets ONE start apps that need administrator rights without a UAC prompt every time.
/// <para>
/// Turning it on creates two Windows scheduled tasks (one confirmation by the user):
/// "ONE\Start …" runs the app with highest rights in the user's session,
/// "ONE\Stop …" ends it again (as SYSTEM, invisible). ONE only runs these tasks;
/// they have no trigger of their own and never start by themselves.
/// </para>
/// </summary>
public static class ElevatedTasks
{
    private const string Folder = @"\ONE\";

    public static string IdFor(AppEntry app)
    {
        var hash = SHA1.HashData(Encoding.UTF8.GetBytes(app.ExePath.Trim().ToLowerInvariant()));
        return Convert.ToHexString(hash)[..8];
    }

    private static string StartTask(AppEntry app) => $"{Folder}Start {IdFor(app)}";
    private static string StopTask(AppEntry app) => $"{Folder}Stop {IdFor(app)}";

    public static bool IsInstalled(AppEntry app) =>
        RunSchtasks($"/Query /TN \"{StartTask(app)}\"").ExitCode == 0 &&
        RunSchtasks($"/Query /TN \"{StopTask(app)}\"").ExitCode == 0;

    /// <summary>Creates both tasks. Shows one UAC prompt. Returns false if the user said no.</summary>
    public static bool Install(AppEntry app)
    {
        if (!File.Exists(app.ExePath)) throw new FileNotFoundException($"File not found: {app.ExePath}");
        var sid = WindowsIdentity.GetCurrent().User?.Value ?? throw new InvalidOperationException("Unknown user.");

        var dir = Path.Combine(Path.GetTempPath(), "ONE");
        Directory.CreateDirectory(dir);
        var startXml = Path.Combine(dir, $"start-{IdFor(app)}.xml");
        var stopXml = Path.Combine(dir, $"stop-{IdFor(app)}.xml");
        // schtasks wants UTF-16 XML files.
        File.WriteAllText(startXml, BuildStartXml(app, sid), Encoding.Unicode);
        File.WriteAllText(stopXml, BuildStopXml(app, sid), Encoding.Unicode);
        try
        {
            var cmd = $"/c \"schtasks /Create /TN \"{StartTask(app)}\" /XML \"{startXml}\" /F " +
                      $"&& schtasks /Create /TN \"{StopTask(app)}\" /XML \"{stopXml}\" /F\"";
            if (!RunElevated("cmd.exe", cmd)) return false;
        }
        finally
        {
            TryDelete(startXml);
            TryDelete(stopXml);
        }
        if (!IsInstalled(app)) throw new InvalidOperationException("The Windows task could not be created.");
        return true;
    }

    /// <summary>Removes both tasks. Shows one UAC prompt. Returns false if the user said no.</summary>
    public static bool Uninstall(AppEntry app)
    {
        var cmd = $"/c \"schtasks /Delete /TN \"{StartTask(app)}\" /F & schtasks /Delete /TN \"{StopTask(app)}\" /F\"";
        if (!RunElevated("cmd.exe", cmd)) return false;
        if (RunSchtasks($"/Query /TN \"{StartTask(app)}\"").ExitCode == 0)
            throw new InvalidOperationException("The Windows task could not be removed.");
        return true;
    }

    public static void Start(AppEntry app)
    {
        var r = RunSchtasks($"/Run /TN \"{StartTask(app)}\"");
        if (r.ExitCode != 0)
            throw new InvalidOperationException(
                "The admin task for this app is missing or failed. Turn \"As admin\" off and on again for the app. " + r.Output.Trim());
    }

    public static void Stop(AppEntry app)
    {
        var r = RunSchtasks($"/Run /TN \"{StopTask(app)}\"");
        if (r.ExitCode != 0) throw new InvalidOperationException("The app could not be closed. " + r.Output.Trim());
    }

    // ---- XML -----------------------------------------------------------

    private static string Esc(string s) => SecurityElement.Escape(s) ?? "";

    /// <summary>Admins and SYSTEM may change the task; the user may read and run it.</summary>
    private static string Sddl(string sid) => $"D:(A;;FA;;;BA)(A;;FA;;;SY)(A;;GRGX;;;{sid})";

    private static string BuildStartXml(AppEntry app, string sid) => $"""
        <?xml version="1.0" encoding="UTF-16"?>
        <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
          <RegistrationInfo>
            <Author>ONE</Author>
            <Description>{Esc($"Starts {app.Name} for ONE with administrator rights without a prompt.")}</Description>
            <SecurityDescriptor>{Sddl(sid)}</SecurityDescriptor>
          </RegistrationInfo>
          <Principals>
            <Principal id="Author">
              <UserId>{sid}</UserId>
              <LogonType>InteractiveToken</LogonType>
              <RunLevel>HighestAvailable</RunLevel>
            </Principal>
          </Principals>
          <Settings>
            <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
            <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
            <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
            <AllowStartOnDemand>true</AllowStartOnDemand>
            <Enabled>true</Enabled>
            <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
            <Priority>4</Priority>
          </Settings>
          <Actions Context="Author">
            <Exec>
              <Command>{Esc(app.ExePath)}</Command>
              <Arguments>{Esc(app.Arguments ?? "")}</Arguments>
              <WorkingDirectory>{Esc(Path.GetDirectoryName(app.ExePath) ?? "")}</WorkingDirectory>
            </Exec>
          </Actions>
        </Task>
        """;

    private static string BuildStopXml(AppEntry app, string sid)
    {
        // As SYSTEM taskkill ends every process with these names: never a helper many programs use
        // (cmd, taskkill itself), a sim or a program of the user's own that the app once opened.
        var names = app.EffectiveProcessNames
            .Where(n => !ProcessName.IsGeneric(n) && !ProcessName.IsForeign(app.ExePath, n, App.Current.Host.SimNames)).ToList();
        if (names.Count == 0) names.Add(ProcessName.FromPath(app.ExePath));
        var images = string.Join(" ", names.Select(n => $"/IM \"{n}.exe\""));
        return $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <RegistrationInfo>
                <Author>ONE</Author>
                <Description>{Esc($"Closes {app.Name} for ONE.")}</Description>
                <SecurityDescriptor>{Sddl(sid)}</SecurityDescriptor>
              </RegistrationInfo>
              <Principals>
                <Principal id="Author">
                  <UserId>S-1-5-18</UserId>
                  <RunLevel>HighestAvailable</RunLevel>
                </Principal>
              </Principals>
              <Settings>
                <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <AllowStartOnDemand>true</AllowStartOnDemand>
                <Enabled>true</Enabled>
                <ExecutionTimeLimit>PT1M</ExecutionTimeLimit>
              </Settings>
              <Actions Context="Author">
                <Exec>
                  <Command>%SystemRoot%\System32\taskkill.exe</Command>
                  <Arguments>{Esc($"/F /T {images}")}</Arguments>
                </Exec>
              </Actions>
            </Task>
            """;
    }

    // ---- helpers -------------------------------------------------------

    private static (int ExitCode, string Output) RunSchtasks(string args)
    {
        var psi = new ProcessStartInfo("schtasks.exe", args)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        using var p = Process.Start(psi)!;
        // Both streams at the same time and with a limit: a hanging schtasks must not hold up ONE.
        var output = p.StandardOutput.ReadToEndAsync();
        var error = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(15000))
        {
            try { p.Kill(); } catch (Exception e) when (e is Win32Exception or InvalidOperationException) { }
            return (-1, "Windows did not answer in time.");
        }
        return (p.ExitCode, Task.WaitAll(new Task[] { output, error }, 2000) ? output.Result + error.Result : "");
    }

    /// <summary>Runs a command with a UAC prompt. False when the user cancels.</summary>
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
            p?.WaitForExit(30000);
            return true;
        }
        catch (Win32Exception e) when (e.NativeErrorCode == 1223) // user clicked "No"
        {
            return false;
        }
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); } catch { /* temp file */ }
    }
}
