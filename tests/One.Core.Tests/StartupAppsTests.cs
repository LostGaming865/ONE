using One.Core.Services;

namespace One.Core.Tests;

internal sealed class FakeStartupStore : IStartupStore
{
    public List<StartupEntry> Entries { get; } = new();
    public bool SayNo { get; set; }
    public List<string> Calls { get; } = new();

    public IReadOnlyList<StartupEntry> ReadAll() => Entries.ToList();

    public bool SetApproved(StartupEntry entry, bool enabled)
    {
        if (entry.NeedsAdmin && SayNo) return false;
        Calls.Add($"approve {entry.Name} {enabled}");
        var i = Entries.FindIndex(e => e.Location == entry.Location && e.Name == entry.Name);
        Entries[i] = entry with { Enabled = enabled };
        return true;
    }

    public void AddUserRun(string name, string command)
    {
        Calls.Add($"add {name} {command}");
        var (exe, args) = StartupApps.SplitCommand(command);
        Entries.Add(new StartupEntry(StartupLocation.UserRun, name, exe, args, true));
    }

    public void RemoveUserRun(string name)
    {
        Calls.Add($"remove {name}");
        Entries.RemoveAll(e => e.Location == StartupLocation.UserRun && e.Name == name);
    }
}

public class StartupAppsTests
{
    private const string G61 = @"C:\Users\x\AppData\Local\garage61\app-1.4.2\Garage61.exe";

    private static (StartupApps Apps, FakeStartupStore Store) Make(params StartupEntry[] entries)
    {
        var store = new FakeStartupStore();
        store.Entries.AddRange(entries);
        var apps = new StartupApps(store);
        apps.Refresh();
        return (apps, store);
    }

    [Theory]
    [InlineData("\"C:\\Program Files\\SimHub\\SimHubWPF.exe\" -autostart", @"C:\Program Files\SimHub\SimHubWPF.exe", "-autostart")]
    [InlineData(@"C:\Program Files\SimHub\SimHubWPF.exe -autostart", @"C:\Program Files\SimHub\SimHubWPF.exe", "-autostart")]
    [InlineData(@"C:\Tools\a.exe", @"C:\Tools\a.exe", "")]
    [InlineData("tool --x", "tool", "--x")]
    [InlineData("\"C:\\x\\a.exe", @"C:\x\a.exe", "")]
    public void Splits_run_commands(string command, string exe, string args)
    {
        Assert.Equal((exe, args), StartupApps.SplitCommand(command));
    }

    [Fact]
    public void Same_exe_belongs_to_the_app()
    {
        var e = new StartupEntry(StartupLocation.UserRun, "SimHub", @"c:/program files/simhub/simhubwpf.exe", "", true);
        Assert.True(StartupApps.Belongs(e, @"C:\Program Files\SimHub\SimHubWPF.exe", Array.Empty<string>()));
    }

    [Fact]
    public void Helper_from_the_same_folder_belongs_to_the_app()
    {
        var e = new StartupEntry(StartupLocation.MachineRun, "TP", @"C:\Program Files (x86)\Rhinode LLC\Trading Paints\TPTray.exe", "", true);
        Assert.True(StartupApps.Belongs(e, @"C:\Program Files (x86)\Rhinode LLC\Trading Paints\Trading Paints.exe", Array.Empty<string>()));
    }

    [Fact]
    public void Squirrel_updater_one_folder_up_belongs_when_it_names_the_exe()
    {
        var update = new StartupEntry(StartupLocation.UserRun, "garage61", @"C:\Users\x\AppData\Local\garage61\Update.exe", "--processStart \"Garage61.exe\"", true);
        var other = update with { Arguments = "--processStart \"Other.exe\"" };
        Assert.True(StartupApps.Belongs(update, G61, Array.Empty<string>()));
        Assert.False(StartupApps.Belongs(other, G61, Array.Empty<string>()));
    }

    [Fact]
    public void Shared_short_folders_need_the_exact_exe()
    {
        var e = new StartupEntry(StartupLocation.UserRun, "Other", @"C:\Tools\other.exe", "", true);
        Assert.False(StartupApps.Belongs(e, @"C:\Tools\irffb.exe", Array.Empty<string>()));
        Assert.False(StartupApps.Belongs(e with { TargetPath = @"C:\other.exe" }, @"C:\irffb.exe", Array.Empty<string>()));
        Assert.True(StartupApps.Belongs(e with { TargetPath = @"C:\Tools\irffb.exe" }, @"C:\Tools\irffb.exe", Array.Empty<string>()));
    }

    [Fact]
    public void Unrelated_entries_do_not_belong()
    {
        var e = new StartupEntry(StartupLocation.UserRun, "Discord", @"C:\Users\x\AppData\Local\Discord\Update.exe", "--processStart Discord.exe", true);
        Assert.False(StartupApps.Belongs(e, G61, new[] { "Garage61" }));
    }

    [Fact]
    public void Turning_off_an_apps_own_entry_only_switches_it_off()
    {
        var (apps, store) = Make(new StartupEntry(StartupLocation.UserRun, "SimHub", @"C:\Program Files\SimHub\SimHubWPF.exe", "-autostart", true));
        const string exe = @"C:\Program Files\SimHub\SimHubWPF.exe";
        Assert.True(apps.StatusFor(exe, Array.Empty<string>()).Enabled);

        Assert.True(apps.Set("SimHub", exe, "", Array.Empty<string>(), on: false));

        Assert.Equal(new[] { "approve SimHub False" }, store.Calls);
        Assert.Single(store.Entries); // still there, like Task Manager
        Assert.False(apps.StatusFor(exe, Array.Empty<string>()).Enabled);

        apps.Set("SimHub", exe, "", Array.Empty<string>(), on: true);
        Assert.True(apps.StatusFor(exe, Array.Empty<string>()).Enabled);
        Assert.Equal("approve SimHub True", store.Calls[^1]);
    }

    [Fact]
    public void Without_an_entry_ONE_adds_its_own_and_removes_it_again()
    {
        var (apps, store) = Make();
        const string exe = @"C:\Program Files\irFFB\irFFB.exe";
        var status = apps.StatusFor(exe, Array.Empty<string>());
        Assert.False(status.Enabled);
        Assert.Empty(status.Entries);

        apps.Set("irFFB", exe, "-min", Array.Empty<string>(), on: true);
        Assert.Equal("add irFFB (ONE) \"C:\\Program Files\\irFFB\\irFFB.exe\" -min", store.Calls.Single());
        status = apps.StatusFor(exe, Array.Empty<string>());
        Assert.True(status.Enabled);
        Assert.True(status.AddedByOne);

        apps.Set("irFFB", exe, "-min", Array.Empty<string>(), on: false);
        Assert.Equal("remove irFFB (ONE)", store.Calls[^1]);
        Assert.Empty(store.Entries);
    }

    [Fact]
    public void Turning_on_a_switched_off_entry_does_not_add_a_second_one()
    {
        var (apps, store) = Make(new StartupEntry(StartupLocation.UserStartupFolder, "Garage 61.lnk", G61, "", false));
        apps.Set("Garage 61", G61, "", Array.Empty<string>(), on: true);
        Assert.Equal(new[] { "approve Garage 61.lnk True" }, store.Calls);
        Assert.Single(store.Entries);
    }

    [Fact]
    public void Off_switches_every_entry_of_the_app()
    {
        var (apps, store) = Make(
            new StartupEntry(StartupLocation.UserRun, "G61", G61, "", true),
            new StartupEntry(StartupLocation.UserStartupFolder, "Garage 61.lnk", G61, "", true),
            new StartupEntry(StartupLocation.UserRun, "Discord", @"C:\Discord\Discord.exe", "", true));
        apps.Set("Garage 61", G61, "", Array.Empty<string>(), on: false);
        Assert.False(apps.StatusFor(G61, Array.Empty<string>()).Enabled);
        Assert.True(store.Entries.Single(e => e.Name == "Discord").Enabled);
    }

    [Fact]
    public void A_no_in_the_admin_prompt_changes_nothing_and_says_so()
    {
        const string exe = @"C:\Program Files (x86)\Rhinode LLC\Trading Paints\Trading Paints.exe";
        var (apps, store) = Make(new StartupEntry(StartupLocation.MachineRun32, "Trading Paints", exe, "", true));
        store.SayNo = true;
        Assert.True(apps.StatusFor(exe, Array.Empty<string>()).NeedsAdmin);
        Assert.False(apps.Set("Trading Paints", exe, "", Array.Empty<string>(), on: false));
        Assert.True(apps.StatusFor(exe, Array.Empty<string>()).Enabled);
    }

    [Theory]
    [InlineData("Garage 61", "Garage 61 (ONE)")]
    [InlineData("A\\B", "AB (ONE)")]
    [InlineData("  ", "App (ONE)")]
    public void Run_names_are_marked_as_ONEs(string name, string expected)
    {
        Assert.Equal(expected, StartupApps.RunName(name));
    }
}
