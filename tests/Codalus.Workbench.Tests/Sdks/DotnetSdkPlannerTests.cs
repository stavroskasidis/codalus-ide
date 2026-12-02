using Codalus.Platform;
using Codalus.Workbench.Sdks;
using Codalus.Workbench.Setup;

namespace Codalus.Workbench.Tests.Sdks;

/// <summary>
/// The SDK manager's logic (ADR 0113) on described machines and the samples' release metadata: feature bands and
/// updates, what's available, the install, update and removal plans for each kind of folder, and every removal guard.
/// Nothing runs: the plans are only read.
/// </summary>
public sealed class DotnetSdkPlannerTests
{
    private const string Home = "/home/u/.dotnet";
    private static readonly DateOnly s_today = new(2026, 11, 26);
    private static readonly string[] s_channels = ["8.0", "9.0", "10.0", "11.0"];

    private static DotnetSdkFacts Facts(FakeDotnetMachine machine, string inUse = Home, params string[] others)
    {
        var channels = DotnetReleaseParser.ParseIndex(File.ReadAllText(Path.Combine(DotnetReleasesTests.Samples, "releases-index.json")));
        var releases = s_channels.ToDictionary(c => c, c => DotnetReleaseParser.ParseChannel(File.ReadAllText(Path.Combine(DotnetReleasesTests.Samples, c, "releases.json"))));
        return new DotnetSdkFacts(machine, DotnetInstallations.Read(machine, [inUse, .. others], inUse), s_today)
        {
            Channels = channels,
            Releases = releases,
            Install = new DotnetInstallFacts(machine.Platform, machine.Home) { LinuxDistribution = "ubuntu debian", HasWinget = machine.Platform == PlatformKind.Windows },
        };
    }

    [Theory]
    [InlineData("10.0.104", "10.0.1xx", "10.0.100")]
    [InlineData("10.0.401", "10.0.4xx", "10.0.400")]
    [InlineData("11.0.100-rc.2.26504.105", "11.0.1xx", "11.0.100")]
    public void A_version_has_a_feature_band(string sdk, string band, string folder)
    {
        Assert.Equal(band, DotnetSdkPlanner.BandOf(sdk));
        Assert.Equal(folder, DotnetSdkPlanner.BandFolderOf(sdk));
    }

    [Fact]
    public void An_sdk_updates_to_the_newest_of_its_band_and_says_when_that_fixes_security_issues()
    {
        var machine = new FakeDotnetMachine().WithRoot(Home, ["10.0.110", "10.0.400", "11.0.100"], (DotnetFrameworks.NetCore, "10.0.11"), (DotnetFrameworks.NetCore, "11.0.0"));

        var rows = DotnetSdkPlanner.InstalledSdks(Facts(machine)).ToDictionary(r => r.Version);

        Assert.Equal(("10.0.112", true), (rows["10.0.110"].Update, rows["10.0.110"].SecurityUpdate));
        Assert.Equal(("10.0.401", true), (rows["10.0.400"].Update, rows["10.0.400"].SecurityUpdate));
        Assert.Null(rows["11.0.100"].Update);
        Assert.Equal("Until 2028-11-14 (LTS)", rows["10.0.110"].Support);
        Assert.Equal("Until 2028-11-14 (STS)", rows["11.0.100"].Support);
        var runtime = DotnetSdkPlanner.InstalledRuntimes(Facts(machine)).Single(r => r.Runtime.Version == "10.0.11");
        Assert.Equal(("10.0.12", true), (runtime.Update, runtime.SecurityUpdate));
    }

    [Fact]
    public void Available_offers_another_channels_sdk_and_runtimes_with_previews_and_old_channels_only_when_asked()
    {
        var machine = new FakeDotnetMachine().WithRoot(Home, ["11.0.100"], (DotnetFrameworks.NetCore, "11.0.0"), (DotnetFrameworks.AspNetCore, "11.0.0"));
        var facts = Facts(machine);

        var titles = DotnetSdkPlanner.Available(facts, showPreviews: false, showOutOfSupport: false).Select(a => a.Title).ToList();
        Assert.Equal([".NET SDK 10.0.401", ".NET Runtime 10.0.12", "ASP.NET Core Runtime 10.0.12"], titles);

        var all = DotnetSdkPlanner.Available(facts, showPreviews: true, showOutOfSupport: true);
        Assert.Contains(all, a => a is { Title: ".NET SDK 12.0.100-preview.1.27060.1", Preview: true });
        Assert.Contains(all, a => a is { Title: ".NET SDK 9.0.308", OutOfSupport: true });
        Assert.DoesNotContain(all, a => a.Framework == DotnetFrameworks.WindowsDesktop); // Windows only
    }

    [Fact]
    public void Available_offers_a_newer_band_of_an_installed_channel_but_not_its_update()
    {
        var machine = new FakeDotnetMachine().WithRoot(Home, ["10.0.110"], (DotnetFrameworks.NetCore, "10.0.10"));

        var sdks = DotnetSdkPlanner.Available(Facts(machine), false, false).Where(a => a.IsSdk).Select(a => a.Version).ToList();

        Assert.Contains("10.0.401", sdks);
        Assert.DoesNotContain("10.0.112", sdks);
    }

    [Fact]
    public void An_install_into_the_users_folder_is_dotnet_install_of_that_exact_version_with_no_password()
    {
        var machine = new FakeDotnetMachine().WithRoot(Home, ["11.0.100"], (DotnetFrameworks.NetCore, "11.0.0"));

        var sdk = Assert.Single(DotnetSdkPlanner.InstallOptions(Facts(machine), AvailableDotnet.Sdk, "10.0.401"));
        Assert.Equal(InstallKind.Run, sdk.Kind);
        Assert.Equal("curl -sSL https://dot.net/v1/dotnet-install.sh | bash -s -- --version 10.0.401 --install-dir \"/home/u/.dotnet\"", sdk.Command);
        Assert.Equal(["-c", sdk.Command], sdk.Arguments);

        var runtime = Assert.Single(DotnetSdkPlanner.InstallOptions(Facts(machine), DotnetFrameworks.AspNetCore, "10.0.12"));
        Assert.Contains("--version 10.0.12 --runtime aspnetcore", runtime.Command, StringComparison.Ordinal);
    }

    [Fact]
    public void A_package_folder_offers_the_distributions_package_and_dotnet_install_for_the_exact_version()
    {
        var machine = new FakeDotnetMachine().WithRoot("/usr/lib/dotnet", ["11.0.100"], (DotnetFrameworks.NetCore, "11.0.0"));

        var options = DotnetSdkPlanner.InstallOptions(Facts(machine, "/usr/lib/dotnet"), AvailableDotnet.Sdk, "10.0.401");

        Assert.Equal(["package", "dotnet-install"], options.Select(o => o.Option));
        Assert.Equal("sudo apt-get install -y dotnet-sdk-10.0", options[0].Command);
        Assert.True(options[0].Recommended);
        Assert.Contains("--install-dir \"/home/u/.dotnet\"", options[1].Command, StringComparison.Ordinal);
        Assert.Contains("/usr/lib/dotnet", options[1].Note, StringComparison.Ordinal);
    }

    [Fact]
    public void With_no_dotnet_yet_the_systems_own_way_comes_first_then_dotnet_install()
    {
        var linux = Facts(new FakeDotnetMachine());
        Assert.Null(linux.Target);
        var options = DotnetSdkPlanner.InstallOptions(linux, AvailableDotnet.Sdk, "11.0.100");
        Assert.Equal(["package", "dotnet-install"], options.Select(o => o.Option));
        Assert.Equal("sudo apt-get install -y dotnet-sdk-11.0", options[0].Command);

        var mac = Facts(new FakeDotnetMachine(PlatformKind.MacOS, "/Users/u"), "/Users/u/.dotnet");
        Assert.Equal(["pkg", "dotnet-install"], DotnetSdkPlanner.InstallOptions(mac, AvailableDotnet.Sdk, "11.0.100").Select(o => o.Option));
    }

    private const string ProgramFiles = @"C:\Program Files\dotnet";
    private const string PackageCache = @"C:\ProgramData\Package Cache";

    /// <summary>Windows' entry for an installer of .NET's own, its copy in the Package Cache (still there, unless said).</summary>
    private static WindowsUninstallEntry Entry(string name, string file, bool exists = true) =>
        new(name) { Installer = $@"{PackageCache}\{{0f5d3c1a}}\{file}", InstallerExists = exists };

    /// <summary>Program Files' .NET (x64), not the folder the IDE uses, so nothing in it is the last SDK it has.</summary>
    private static (DotnetSdkFacts Facts, DotnetInstallation Installation) WindowsFacts(string[] sdks, (string, string)[] runtimes, params WindowsUninstallEntry[] entries)
    {
        var machine = new FakeDotnetMachine(PlatformKind.Windows, @"C:\Users\u").WithRoot(ProgramFiles, sdks, runtimes);
        var facts = Facts(machine, ProgramFiles);
        var installation = facts.Target! with { InUse = false };
        return (facts with { Installations = [installation], UninstallEntries = entries, Install = facts.Install with { Arm64 = false } }, installation);
    }

    [Fact]
    public void Windows_installs_with_winget_by_version()
    {
        var (facts, installation) = WindowsFacts(["10.0.110"], [(DotnetFrameworks.NetCore, "10.0.10")]);
        Assert.Equal(DotnetRootOwner.WindowsInstaller, installation.Owner);

        var install = Assert.Single(DotnetSdkPlanner.InstallOptions(facts, AvailableDotnet.Sdk, "11.0.100"));
        Assert.StartsWith("winget install --id Microsoft.DotNet.SDK.11 --exact --version 11.0.100", install.Command, StringComparison.Ordinal);
        Assert.Equal("Microsoft.DotNet.SDK.Preview", DotnetSdkPlanner.WingetId(AvailableDotnet.Sdk, "12.0.100-preview.1.27060.1"));
        Assert.Equal("Microsoft.DotNet.DesktopRuntime.10", DotnetSdkPlanner.WingetId(DotnetFrameworks.WindowsDesktop, "10.0.12"));
    }

    [Fact]
    public void Windows_removes_with_the_installer_of_its_entry_whoever_installed_it()
    {
        // Issue 611: an SDK from Microsoft's installer, not winget's, was "removed" with winget, which didn't know it.
        var (facts, installation) = WindowsFacts(["10.0.110", "10.0.112"], [(DotnetFrameworks.NetCore, "10.0.10"), (DotnetFrameworks.NetCore, "10.0.12")],
            Entry("Microsoft .NET SDK 10.0.110 (x86)", "dotnet-sdk-10.0.110-win-x86.exe"),
            Entry("Microsoft .NET SDK 10.0.110 (x64)", "dotnet-sdk-10.0.110-win-x64.exe"),
            Entry("Microsoft .NET SDK 10.0.112 (x64)", "dotnet-sdk-10.0.112-win-x64.exe"));

        var removal = DotnetSdkPlanner.RemoveSdk(facts, installation, "10.0.110");

        Assert.Null(removal.Refused);
        var command = Assert.Single(removal.Commands);
        Assert.Equal(InstallKind.Run, command.Kind);
        Assert.Equal(DotnetSdkPlanner.WindowsUninstallOption, command.Option);
        Assert.Equal($@"{PackageCache}\{{0f5d3c1a}}\dotnet-sdk-10.0.110-win-x64.exe", command.Program);
        Assert.Equal(["/uninstall", "/quiet", "/norestart"], command.Arguments);
        Assert.Equal($@"""{PackageCache}\{{0f5d3c1a}}\dotnet-sdk-10.0.110-win-x64.exe"" /uninstall /quiet /norestart", command.Command);
        Assert.DoesNotContain("winget", command.Command, StringComparison.Ordinal);
        Assert.Equal([ProgramFiles + @"\sdk\10.0.110"], removal.Checked);
        Assert.Contains(removal.Kept, k => k.Contains("Its installer removes the runtimes", StringComparison.Ordinal));
    }

    [Fact]
    public void Windows_refuses_without_an_entry_and_offers_settings()
    {
        var (facts, installation) = WindowsFacts(["10.0.110", "10.0.112"], [(DotnetFrameworks.NetCore, "10.0.10"), (DotnetFrameworks.NetCore, "10.0.12")],
            Entry("Microsoft .NET SDK 10.0.112 (x64)", "dotnet-sdk-10.0.112-win-x64.exe"));

        var removal = DotnetSdkPlanner.RemoveSdk(facts, installation, "10.0.110");

        Assert.Contains("no uninstaller registered for .NET SDK 10.0.110", removal.Refused, StringComparison.Ordinal);
        Assert.Empty(removal.Commands);
        var offer = Assert.Single(removal.Offers);
        Assert.Equal(InstallKind.OpenPage, offer.Kind);
        Assert.Equal(DotnetSdkPlanner.AppsSettingsPage, offer.Command);
    }

    [Fact]
    public void Windows_refuses_an_sdk_the_classic_ides_installer_brought()
    {
        // Its installer names its entry "… (x64) from <its name>" and would install it again.
        var (facts, installation) = WindowsFacts(["10.0.110", "10.0.112"], [(DotnetFrameworks.NetCore, "10.0.10"), (DotnetFrameworks.NetCore, "10.0.12")],
            new WindowsUninstallEntry("Microsoft .NET SDK 10.0.110 (x64) from Contoso Studio"));

        var removal = DotnetSdkPlanner.RemoveSdk(facts, installation, "10.0.110");

        Assert.Contains("came with the classic IDE", removal.Refused, StringComparison.Ordinal);
        Assert.DoesNotContain("Contoso", removal.Refused, StringComparison.Ordinal);
        Assert.Empty(removal.Offers);
    }

    [Fact]
    public void Windows_refuses_when_its_installers_copy_is_gone_and_offers_settings_and_the_download_page()
    {
        var (facts, installation) = WindowsFacts(["10.0.110", "10.0.112"], [(DotnetFrameworks.NetCore, "10.0.10"), (DotnetFrameworks.NetCore, "10.0.12")],
            Entry("Microsoft .NET SDK 10.0.110 (x64)", "dotnet-sdk-10.0.110-win-x64.exe", exists: false));

        var removal = DotnetSdkPlanner.RemoveSdk(facts, installation, "10.0.110");

        Assert.Contains("copy of the installer of .NET SDK 10.0.110 is missing", removal.Refused, StringComparison.Ordinal);
        Assert.Equal([DotnetSdkPlanner.AppsSettingsPage, "https://dotnet.microsoft.com/download/dotnet/10.0"], removal.Offers.Select(o => o.Command));
    }

    [Fact]
    public void Windows_removes_a_runtime_with_its_own_installer_and_refuses_one_an_sdks_installer_brought()
    {
        var (facts, installation) = WindowsFacts(["10.0.112"], [(DotnetFrameworks.NetCore, "10.0.10"), (DotnetFrameworks.NetCore, "10.0.12"), (DotnetFrameworks.AspNetCore, "10.0.10"), (DotnetFrameworks.AspNetCore, "10.0.12")],
            Entry("Microsoft .NET Runtime - 10.0.10 (x64)", "dotnet-runtime-10.0.10-win-x64.exe"),
            Entry("Microsoft .NET SDK 10.0.112 (x64)", "dotnet-sdk-10.0.112-win-x64.exe"));

        var runtime = DotnetSdkPlanner.RemoveRuntime(facts, installation, new DotnetRuntime(DotnetFrameworks.NetCore, "10.0.10"));
        Assert.Null(runtime.Refused);
        Assert.EndsWith(@"dotnet-runtime-10.0.10-win-x64.exe"" /uninstall /quiet /norestart", Assert.Single(runtime.Commands).Command, StringComparison.Ordinal);
        Assert.Equal([ProgramFiles + @"\shared\Microsoft.NETCore.App\10.0.10"], runtime.Checked);

        // ASP.NET Core 10.0.10 has no entry of its own, and 10.0.12 came inside the SDK's installer.
        Assert.Contains("no uninstaller registered", DotnetSdkPlanner.RemoveRuntime(facts, installation, new DotnetRuntime(DotnetFrameworks.AspNetCore, "10.0.10")).Refused, StringComparison.Ordinal);
        Assert.Contains("came with the installer of the .NET SDK 10.0.112: remove that SDK", DotnetSdkPlanner.RemoveRuntime(facts, installation, new DotnetRuntime(DotnetFrameworks.AspNetCore, "10.0.12")).Refused, StringComparison.Ordinal);
    }

    [Fact]
    public void Windows_removes_old_patches_with_each_installer_in_turn()
    {
        var (facts, installation) = WindowsFacts(["10.0.110", "10.0.111", "10.0.112"], [(DotnetFrameworks.NetCore, "10.0.10"), (DotnetFrameworks.NetCore, "10.0.11"), (DotnetFrameworks.NetCore, "10.0.12")],
            Entry("Microsoft .NET SDK 10.0.110 (x64)", "dotnet-sdk-10.0.110-win-x64.exe"),
            Entry("Microsoft .NET SDK 10.0.111 (x64)", "dotnet-sdk-10.0.111-win-x64.exe"));

        var removal = DotnetSdkPlanner.RemoveSdks(facts, installation, ["10.0.110", "10.0.111"]);
        Assert.Null(removal.Refused);
        Assert.Equal(2, removal.Commands.Count);
        Assert.Contains("10.0.110", removal.Commands[0].Command, StringComparison.Ordinal);
        Assert.Contains("10.0.111", removal.Commands[1].Command, StringComparison.Ordinal);
        Assert.Equal([ProgramFiles + @"\sdk\10.0.110", ProgramFiles + @"\sdk\10.0.111"], removal.Checked);

        // One without an entry stays, named; with none, it's refused.
        var one = DotnetSdkPlanner.RemoveSdks(facts with { UninstallEntries = [facts.UninstallEntries[1]] }, installation, ["10.0.110", "10.0.111"]);
        Assert.Equal(".NET SDK 10.0.111", one.What);
        Assert.Contains(one.Kept, k => k.Contains("no uninstaller registered for .NET SDK 10.0.110", StringComparison.Ordinal));
        var none = DotnetSdkPlanner.RemoveSdks(facts with { UninstallEntries = [] }, installation, ["10.0.110", "10.0.111"]);
        Assert.NotNull(none.Refused);
        Assert.Equal([DotnetSdkPlanner.AppsSettingsPage], none.Offers.Select(o => o.Command));
    }

    [Fact]
    public void Windows_reads_the_names_of_old_sdks_and_of_the_desktop_runtime()
    {
        // Names a Windows machine has (issue 611's validation): the dash of SDKs before 2.1.300, and the Windows Desktop
        // Runtime's own installer, whose name has no ".NET".
        var (facts, installation) = WindowsFacts(["2.1.202", "10.0.112"], [(DotnetFrameworks.NetCore, "10.0.12"), (DotnetFrameworks.WindowsDesktop, "9.0.23")],
            Entry("Microsoft .NET Core SDK - 2.1.202 (x64)", "dotnet-sdk-2.1.202-win-x64.exe"),
            Entry("Microsoft Windows Desktop Runtime - 9.0.23 (x64)", "windowsdesktop-runtime-9.0.23-win-x64.exe"));

        Assert.EndsWith(@"dotnet-sdk-2.1.202-win-x64.exe"" /uninstall /quiet /norestart", Assert.Single(DotnetSdkPlanner.RemoveSdk(facts, installation, "2.1.202").Commands).Command, StringComparison.Ordinal);
        Assert.EndsWith(@"windowsdesktop-runtime-9.0.23-win-x64.exe"" /uninstall /quiet /norestart",
            Assert.Single(DotnetSdkPlanner.RemoveRuntime(facts, installation, new DotnetRuntime(DotnetFrameworks.WindowsDesktop, "9.0.23")).Commands).Command, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Microsoft .NET SDK 10.0.303 (x64)", true)]
    [InlineData("Microsoft Windows Desktop Runtime - 8.0.34 (x64)", true)]
    [InlineData("Microsoft ASP.NET Core 7.0.20 - Shared Framework (x86)", true)]
    [InlineData("Contoso Tools 3.1", false)]
    public void Windows_lists_the_entries_that_are_dotnets(string name, bool dotnet) =>
        Assert.Equal(dotnet, WindowsUninstallEntries.IsDotnet(name));

    [Fact]
    public void Windows_matches_the_entry_of_the_folders_architecture()
    {
        var machine = new FakeDotnetMachine(PlatformKind.Windows, @"C:\Users\u").WithRoot(@"C:\Program Files (x86)\dotnet", ["10.0.110", "10.0.112"], (DotnetFrameworks.NetCore, "10.0.10"));
        var facts = Facts(machine, @"C:\Program Files (x86)\dotnet");
        var installation = facts.Target! with { InUse = false };
        facts = facts with
        {
            Installations = [installation],
            UninstallEntries = [Entry("Microsoft .NET SDK 10.0.110 (x64)", "x64.exe"), Entry("Microsoft .NET SDK 10.0.110 (x86)", "x86.exe")],
        };

        Assert.EndsWith(@"x86.exe"" /uninstall /quiet /norestart", Assert.Single(DotnetSdkPlanner.RemoveSdk(facts, installation, "10.0.110").Commands).Command, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0, true, null)]
    [InlineData(3010, true, "Restart Windows")]
    [InlineData(1602, false, "cancelled")]
    [InlineData(1618, false, "Another installation")]
    [InlineData(1603, false, null)]
    public void A_net_installers_exit_code_says_how_it_went(int code, bool succeeded, string? why)
    {
        var plan = new InstallPlan("dotnet", InstallKind.Run, "Removing", "x", "x.exe") { Option = DotnetSdkPlanner.WindowsUninstallOption };
        var outcome = DotnetSdkPlanner.Outcome(plan, code);
        Assert.Equal(succeeded, outcome.Succeeded);
        if (why is null)
        {
            Assert.Null(outcome.Why);
        }
        else
        {
            Assert.Contains(why, outcome.Why, StringComparison.Ordinal);
        }

        // winget's own code for no matching package; another tool's 3010 is a failure.
        Assert.Contains("no installed package", DotnetSdkPlanner.Outcome(plan with { Option = "winget" }, unchecked((int)0x8A150014)).Why, StringComparison.Ordinal);
        Assert.False(DotnetSdkPlanner.Outcome(plan with { Option = "package" }, 3010).Succeeded);
    }

    [Theory]
    [InlineData(@"""C:\ProgramData\Package Cache\{1}\dotnet-sdk-10.0.110-win-x64.exe"" /uninstall /quiet", @"C:\ProgramData\Package Cache\{1}\dotnet-sdk-10.0.110-win-x64.exe")]
    [InlineData(@"C:\ProgramData\Package Cache\{1}\dotnet-sdk-10.0.110-win-x64.exe /uninstall", @"C:\ProgramData\Package Cache\{1}\dotnet-sdk-10.0.110-win-x64.exe")]
    [InlineData("MsiExec.exe /X{0F5D3C1A-0000-0000-0000-000000000000}", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void An_entrys_uninstall_command_names_its_installer(string? command, string? installer) =>
        Assert.Equal(installer, WindowsUninstallEntries.InstallerOf(command));

    [Fact]
    public void Removing_an_old_patch_takes_the_runtimes_only_it_brought_with_their_packs_and_templates()
    {
        var machine = new FakeDotnetMachine().WithRoot(Home, ["10.0.110", "10.0.112", "11.0.100"],
            (DotnetFrameworks.NetCore, "10.0.10"), (DotnetFrameworks.NetCore, "10.0.12"), (DotnetFrameworks.AspNetCore, "10.0.10"), (DotnetFrameworks.AspNetCore, "10.0.12"), (DotnetFrameworks.NetCore, "11.0.0"));
        var facts = Facts(machine);

        var removal = DotnetSdkPlanner.RemoveSdk(facts, facts.Target!, "10.0.110");

        Assert.Null(removal.Refused);
        Assert.Null(removal.Command);
        Assert.Equal(
        [
            Home + "/sdk/10.0.110",
            Home + "/shared/Microsoft.NETCore.App/10.0.10",
            Home + "/packs/Microsoft.NETCore.App.Ref/10.0.10",
            Home + "/packs/Microsoft.NETCore.App.Host.linux-x64/10.0.10",
            Home + "/templates/10.0.10",
            Home + "/shared/Microsoft.AspNetCore.App/10.0.10",
            Home + "/packs/Microsoft.AspNetCore.App.Ref/10.0.10",
        ], removal.Folders);
        Assert.Empty(removal.Kept);
    }

    [Fact]
    public void A_runtime_stays_when_its_the_newest_of_its_channel_another_sdk_brought_it_or_the_ides_hosts_run_on_it()
    {
        var machine = new FakeDotnetMachine().WithRoot(Home, ["10.0.111", "10.0.400", "10.0.112", "11.0.100"],
            (DotnetFrameworks.NetCore, "10.0.11"), (DotnetFrameworks.NetCore, "10.0.12"), (DotnetFrameworks.NetCore, "11.0.0"));
        var facts = Facts(machine);

        // 10.0.400 and 10.0.111 came with 10.0.11: removing one keeps it.
        var shared = DotnetSdkPlanner.RemoveSdk(facts, facts.Target!, "10.0.400");
        Assert.Equal([Home + "/sdk/10.0.400"], shared.Folders);
        Assert.Contains(shared.Kept, k => k.Contains("another SDK here brought it", StringComparison.Ordinal));

        // 10.0.12 is the newest .NET 10 runtime here.
        var newest = DotnetSdkPlanner.RemoveSdk(facts, facts.Target!, "10.0.112");
        Assert.Equal([Home + "/sdk/10.0.112"], newest.Folders);
        Assert.Contains(newest.Kept, k => k.Contains("newest .NET 10.0 runtime here", StringComparison.Ordinal));

        // Both 10.0.11 SDKs go at once, but the IDE's hosts run on 10.0.11 (as described).
        var hosts = facts with { HostsStillRun = (_, removed) => !removed.Contains(new DotnetRuntime(DotnetFrameworks.NetCore, "10.0.11")) };
        var both = DotnetSdkPlanner.RemoveSdks(hosts, hosts.Target!, ["10.0.111", "10.0.400"]);
        Assert.Equal([Home + "/sdk/10.0.111", Home + "/sdk/10.0.400"], both.Folders);
        Assert.Contains(both.Kept, k => k.Contains("helper processes run on it", StringComparison.Ordinal));
    }

    [Fact]
    public void Removing_the_open_solutions_sdk_or_the_last_sdk_of_the_ides_folder_is_refused()
    {
        var machine = new FakeDotnetMachine().WithRoot(Home, ["10.0.112", "11.0.100"], (DotnetFrameworks.NetCore, "10.0.12"), (DotnetFrameworks.NetCore, "11.0.0"));
        var facts = Facts(machine) with { SolutionSdk = Home + "/sdk/10.0.112" };

        Assert.Contains("open solution builds with", DotnetSdkPlanner.RemoveSdk(facts, facts.Target!, "10.0.112").Refused, StringComparison.Ordinal);
        Assert.Contains("last SDK", DotnetSdkPlanner.RemoveSdks(facts with { SolutionSdk = null }, facts.Target!, ["11.0.100", "10.0.112"]).Refused, StringComparison.Ordinal);
        var both = DotnetSdkPlanner.RemoveSdks(facts, facts.Target!, ["11.0.100", "10.0.112"]); // the solution's stays, so the other isn't the last
        Assert.Equal([Home + "/sdk/11.0.100"], both.Folders);
        Assert.Contains(both.Kept, k => k.Contains("open solution builds with", StringComparison.Ordinal));
        Assert.Null(DotnetSdkPlanner.RemoveSdk(facts, facts.Target!, "11.0.100").Refused);
    }

    [Fact]
    public void A_runtime_an_sdk_left_here_runs_on_cant_be_removed_and_one_it_doesnt_keeps_the_sdks_packs()
    {
        var machine = new FakeDotnetMachine().WithRoot(Home, ["10.0.110", "11.0.100"], (DotnetFrameworks.NetCore, "10.0.10"), (DotnetFrameworks.AspNetCore, "10.0.10"), (DotnetFrameworks.NetCore, "11.0.0"));
        var facts = Facts(machine);

        Assert.Contains("runs on the .NET Runtime 10.0.10", DotnetSdkPlanner.RemoveRuntime(facts, facts.Target!, new(DotnetFrameworks.NetCore, "10.0.10")).Refused, StringComparison.Ordinal);
        var aspnet = DotnetSdkPlanner.RemoveRuntime(facts, facts.Target!, new(DotnetFrameworks.AspNetCore, "10.0.10"));
        Assert.Equal([Home + "/shared/Microsoft.AspNetCore.App/10.0.10"], aspnet.Folders); // 10.0.110 brought it: its packs stay
        Assert.Contains("helper processes", DotnetSdkPlanner.RemoveRuntime(facts with { HostsStillRun = (_, _) => false }, facts.Target!, new(DotnetFrameworks.NetCore, "11.0.0")).Refused, StringComparison.Ordinal);
    }

    [Fact]
    public void Folders_others_own_are_changed_by_their_tool()
    {
        var package = new FakeDotnetMachine().WithRoot("/usr/lib/dotnet", ["10.0.110"], (DotnetFrameworks.NetCore, "10.0.10")).WithRoot(Home, ["11.0.100"], (DotnetFrameworks.NetCore, "11.0.0"));
        var facts = Facts(package, Home, "/usr/lib/dotnet");
        var packaged = facts.Installations.Single(i => i.Root == "/usr/lib/dotnet");

        Assert.Equal("sudo apt-get remove -y dotnet-sdk-10.0", DotnetSdkPlanner.RemoveSdk(facts, packaged, "10.0.110", "dotnet-sdk-10.0").Command!.Command);
        Assert.Contains("couldn't be told", DotnetSdkPlanner.RemoveSdk(facts, packaged, "10.0.110").Refused, StringComparison.Ordinal);
        Assert.Equal("sudo apt-get install --only-upgrade -y dotnet-sdk-10.0", Assert.Single(DotnetSdkPlanner.UpdateOptions(facts, packaged, AvailableDotnet.Sdk, "10.0.110", "10.0.112", "dotnet-sdk-10.0")).Command);

        var opt = new FakeDotnetMachine().WithRoot("/opt/dot'net", ["10.0.110", "10.0.112"], (DotnetFrameworks.NetCore, "10.0.12"));
        var optFacts = Facts(opt, "/opt/dot'net");
        Assert.Equal(DotnetRootOwner.Administrator, optFacts.Target!.Owner);
        var sudo = DotnetSdkPlanner.RemoveSdk(optFacts, optFacts.Target, "10.0.110").Command!;
        Assert.Equal((InstallKind.Terminal, "sudo rm -rf '/opt/dot'\\''net/sdk/10.0.110'"), (sudo.Kind, sudo.Command));
        Assert.StartsWith("curl -sSL https://dot.net/v1/dotnet-install.sh | sudo bash", Assert.Single(DotnetSdkPlanner.InstallOptions(optFacts, AvailableDotnet.Sdk, "10.0.401")).Command, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("dotnet-sdk-10.0: /usr/lib/dotnet/sdk/10.0.110\n", "dotnet-sdk-10.0")]
    [InlineData("dotnet-sdk-10.0, dotnet-sdk-dbg: /usr/lib/dotnet/sdk/10.0.110\n", "dotnet-sdk-10.0")]
    [InlineData("dotnet-sdk-10.0\n", "dotnet-sdk-10.0")]
    [InlineData("error: No package owns /usr/share/dotnet/sdk/10.0.110\n", null)]
    [InlineData("file /usr/lib64/dotnet/sdk/x is not owned by any package\n", null)]
    [InlineData("dpkg-query: no path found matching pattern /x\n", null)]
    public void The_package_that_holds_a_path_is_read_from_the_package_managers_answer(string output, string? package) =>
        Assert.Equal(package, DotnetSdkPlanner.PackageOwner(output));

    [Fact]
    public void Old_patches_are_the_sdks_with_a_newer_one_of_their_band()
    {
        var installation = new DotnetInstallation(Home, DotnetRootOwner.User, true) { Sdks = ["10.0.110", "10.0.111", "10.0.112", "10.0.400", "11.0.100"] };

        Assert.Equal(["10.0.110", "10.0.111"], DotnetSdkPlanner.OldPatches(installation, "10.0"));
        Assert.Empty(DotnetSdkPlanner.OldPatches(installation, "11.0"));
    }

    [Fact]
    public void A_new_bands_sdk_is_offered_the_workloads_an_older_band_of_its_channel_has()
    {
        var machine = new FakeDotnetMachine().WithRoot(Home, ["10.0.112", "10.0.401"])
            .WithFile(Home + "/metadata/workloads/10.0.100/InstalledWorkloads/wasm-tools")
            .WithFile(Home + "/metadata/workloads/10.0.100/InstalledWorkloads/maui")
            .WithFile(Home + "/metadata/workloads/11.0.100/InstalledWorkloads/android");
        var installation = DotnetInstallations.Read(machine, [Home], Home)[0];

        Assert.Equal(["maui", "wasm-tools"], DotnetSdkPlanner.WorkloadsToCarry(machine, installation, "10.0.401"));

        machine.WithFile(Home + "/metadata/workloads/10.0.400/InstalledWorkloads/maui");
        Assert.Empty(DotnetSdkPlanner.WorkloadsToCarry(machine, installation, "10.0.401"));
    }
}
