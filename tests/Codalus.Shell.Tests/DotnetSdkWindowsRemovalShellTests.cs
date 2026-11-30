using System.Reflection;
using Avalonia.Headless.XUnit;
using Codalus.Platform;
using Codalus.Shell.ViewModels;
using Codalus.Workbench.Sdks;
using Codalus.Workbench.Setup;

namespace Codalus.Shell.Tests;

/// <summary>
/// Tools → .NET SDKs removing from <c>%ProgramFiles%\dotnet</c> (issue 611), on a described Windows machine whatever
/// this one is: the installer of the SDK's entry in Windows' list of programs, run after the confirmation; the folder
/// read again after it (a command that ends well can remove nothing); its exit codes; Remove Old Patches' installers in
/// turn; and a refusal's Settings → Apps. The installers run into a stand-in: nothing installs or reads the registry.
/// </summary>
public sealed class DotnetSdkWindowsRemovalShellTests
{
    private const string Root = @"C:\Program Files\dotnet";
    private const string Cache = @"C:\ProgramData\Package Cache\{0f5d3c1a}";

    private static string Samples => Path.Combine(
        typeof(DotnetSdkWindowsRemovalShellTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == "CodalusRepoRoot").Value!, "samples", "DotnetReleases");

    private static WindowsUninstallEntry Entry(string sdk) =>
        new($"Microsoft .NET SDK {sdk} (x64)") { Installer = $@"{Cache}\dotnet-sdk-{sdk}-win-x64.exe", InstallerExists = true };

    private static async Task<(ShellFixture Shell, WindowsMachine Machine, string Cache)> OpenAsync(string[] sdks, params WindowsUninstallEntry[] entries)
    {
        var machine = new WindowsMachine();
        foreach (var sdk in sdks)
        {
            machine.Add($@"{Root}\sdk\{sdk}");
        }

        machine.Add($@"{Root}\shared\Microsoft.NETCore.App\10.0.12", $@"{Root}\shared\Microsoft.NETCore.App\11.0.0");
        var cache = Directory.CreateTempSubdirectory("codalus-sdks-cache-").FullName;
        var f = ShellFixture.Create();
        f.Shell.SdkMachineStandIn = machine;
        // An x64 machine, whatever this one is: Program Files\dotnet is the machine's own architecture's, and on an Arm64
        // test machine (macOS CI, run 46488686472) the "(x64)" entries didn't match it, so Remove was refused.
        f.Shell.DescribeDotnetMachine = () => new DotnetInstallFacts(PlatformKind.Windows, @"C:\Users\u") { Arm64 = false };
        f.Shell.SdkRootsStandIn = () => ([Root], null);
        f.Shell.SdkUninstallEntriesStandIn = () => entries;
        f.Shell.DotnetReleases = new DotnetReleaseSource(cache, Samples, (_, _) => throw new InvalidOperationException("no network in tests"));
        f.Shell.OpenDotnetSdks();
        await ShellFixture.PumpUntil(() => f.Shell.DotnetSdksLoaded && !f.Shell.DotnetSdksBusy);
        return (f, machine, cache);
    }

    private static async Task SelectAsync(DotnetSdksViewModel model, string sdk)
    {
        Assert.True(model.Select($"sdk|{Root}|{sdk}"), sdk);
        await model.PreviewTask;
    }

    /// <summary>Accepts the removal's confirmation, and waits for the removal to end.</summary>
    private static async Task AcceptAsync(ShellFixture f, Task removing)
    {
        await ShellFixture.PumpUntil(() => f.Shell.Dialogs.IsOpen);
        f.Shell.Dialogs.Accept();
        await removing;
    }

    [AvaloniaFact]
    public async Task Remove_runs_the_installer_of_the_sdks_entry_not_winget()
    {
        var (f, machine, cache) = await OpenAsync(["10.0.110", "10.0.112"], Entry("10.0.110"), Entry("10.0.112"));
        await using var _ = f;
        try
        {
            var ran = new List<string>();
            f.Shell.SdkCommandStandIn = (program, arguments, _, _) =>
            {
                ran.Add(program + " " + string.Join(' ', arguments));
                machine.Remove($@"{Root}\sdk\10.0.110");
                return Task.FromResult((0, string.Empty));
            };
            var model = f.Shell.DotnetSdksModel;
            await SelectAsync(model, "10.0.110");
            Assert.Contains($@"""{Cache}\dotnet-sdk-10.0.110-win-x64.exe"" /uninstall /quiet /norestart", model.Details!.RemovalText, StringComparison.Ordinal);

            var removing = model.RemoveAsync();
            await ShellFixture.PumpUntil(() => f.Shell.Dialogs.IsOpen);
            Assert.Contains("/uninstall /quiet /norestart", f.Shell.Dialogs.Message, StringComparison.Ordinal);
            f.Shell.Dialogs.Accept();
            await removing;

            Assert.Equal([$@"{Cache}\dotnet-sdk-10.0.110-win-x64.exe /uninstall /quiet /norestart"], ran);
            Assert.Equal(".NET SDK 10.0.110 is removed.", model.Message);
            Assert.Contains("Running: ", f.Shell.Workbench.Output.Channels.Single(c => c.Id == "codalus.setup").GetText(), StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(cache, recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task A_removal_that_ends_well_but_leaves_the_sdk_says_it_is_still_installed()
    {
        // Issue 611: winget said "No installed package found", and the SDK stayed.
        var (f, _, cache) = await OpenAsync(["10.0.110", "10.0.112"], Entry("10.0.110"));
        await using var _ = f;
        try
        {
            f.Shell.SdkCommandStandIn = (_, _, _, _) => Task.FromResult((0, string.Empty));
            var model = f.Shell.DotnetSdksModel;
            await SelectAsync(model, "10.0.110");

            await AcceptAsync(f, model.RemoveAsync());

            Assert.StartsWith(".NET SDK 10.0.110 is still installed: ", model.Message, StringComparison.Ordinal);
            Assert.Contains(f.Shell.Workbench.Notifications.Items, n => n.Message.StartsWith(".NET SDK 10.0.110 is still installed", StringComparison.Ordinal));
            Assert.Contains(model.Rows, r => r.Title == "SDK 10.0.110");
        }
        finally
        {
            Directory.Delete(cache, recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task An_installers_restart_code_is_done_and_says_to_restart_windows()
    {
        var (f, machine, cache) = await OpenAsync(["10.0.110", "10.0.112"], Entry("10.0.110"));
        await using var _ = f;
        try
        {
            f.Shell.SdkCommandStandIn = (_, _, _, _) => Task.FromResult((3010, string.Empty)); // the folder goes at the restart
            var model = f.Shell.DotnetSdksModel;
            await SelectAsync(model, "10.0.110");

            await AcceptAsync(f, model.RemoveAsync());

            Assert.Equal(".NET SDK 10.0.110 is removed. Restart Windows to finish.", model.Message);
            Assert.True(machine.DirectoryExists($@"{Root}\sdk\10.0.110"));
        }
        finally
        {
            Directory.Delete(cache, recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task Remove_old_patches_runs_each_installer_in_turn_and_stops_at_the_first_failure()
    {
        var (f, machine, cache) = await OpenAsync(["10.0.110", "10.0.111", "10.0.112"], Entry("10.0.110"), Entry("10.0.111"), Entry("10.0.112"));
        await using var _ = f;
        try
        {
            var ran = new List<string>();
            f.Shell.SdkCommandStandIn = (program, _, _, _) =>
            {
                ran.Add(Path.GetFileName(program.Replace('\\', '/')));
                return Task.FromResult((1602, string.Empty)); // the administrator prompt declined
            };
            var model = f.Shell.DotnetSdksModel;
            await SelectAsync(model, "10.0.112");
            Assert.True(model.Details!.HasOldPatches);

            await AcceptAsync(f, model.RemoveOldPatchesAsync());

            Assert.Equal(["dotnet-sdk-10.0.110-win-x64.exe"], ran);
            Assert.Contains("failed (exit code 1602): It was cancelled", model.Message, StringComparison.Ordinal);

            ran.Clear();
            f.Shell.SdkCommandStandIn = (program, _, _, _) =>
            {
                var file = Path.GetFileName(program.Replace('\\', '/'));
                ran.Add(file);
                machine.Remove($@"{Root}\sdk\{file["dotnet-sdk-".Length..^"-win-x64.exe".Length]}");
                return Task.FromResult((0, string.Empty));
            };
            await SelectAsync(model, "10.0.112");
            await AcceptAsync(f, model.RemoveOldPatchesAsync());

            Assert.Equal(["dotnet-sdk-10.0.110-win-x64.exe", "dotnet-sdk-10.0.111-win-x64.exe"], ran);
            Assert.Equal(".NET SDKs 10.0.110, 10.0.111 is removed.", model.Message);
        }
        finally
        {
            Directory.Delete(cache, recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task Without_an_entry_remove_is_refused_with_settings_apps_to_open()
    {
        var (f, _, cache) = await OpenAsync(["10.0.110", "10.0.112"], Entry("10.0.112"));
        await using var _ = f;
        try
        {
            var opened = new List<string>();
            f.Shell.OpenWindowsSettings = opened.Add;
            var model = f.Shell.DotnetSdksModel;
            await SelectAsync(model, "10.0.110");

            var details = model.Details!;
            Assert.False(details.CanRemove);
            Assert.Contains("no uninstaller registered for .NET SDK 10.0.110", details.RemoveRefused, StringComparison.Ordinal);
            var offer = Assert.Single(details.RemoveOffers);
            Assert.Equal("Open Settings → Apps", offer.Title);

            details.OpenOfferCommand.Execute(offer);

            Assert.Equal(["appsfeatures"], opened);
        }
        finally
        {
            Directory.Delete(cache, recursive: true);
        }
    }

    /// <summary>A described Windows machine: its folders as paths, nothing on disk.</summary>
    private sealed class WindowsMachine : IDotnetMachine
    {
        private readonly HashSet<string> _folders = new(StringComparer.OrdinalIgnoreCase);

        public PlatformKind Platform => PlatformKind.Windows;

        public string Home => @"C:\Users\u";

        public void Add(params string[] folders)
        {
            foreach (var folder in folders)
            {
                for (var path = folder; path.Contains('\\', StringComparison.Ordinal); path = path[..path.LastIndexOf('\\')])
                {
                    _folders.Add(path);
                }
            }
        }

        public void Remove(string folder) => _folders.RemoveWhere(f => f.Equals(folder, StringComparison.OrdinalIgnoreCase) || f.StartsWith(folder + "\\", StringComparison.OrdinalIgnoreCase));

        public bool DirectoryExists(string path) => _folders.Contains(path);

        public IReadOnlyList<string> Subfolders(string path) =>
            [.. _folders.Where(f => f.StartsWith(path + "\\", StringComparison.OrdinalIgnoreCase) && !f[(path.Length + 1)..].Contains('\\', StringComparison.Ordinal)).Select(f => f[(path.Length + 1)..]).Order(StringComparer.Ordinal)];

        public IReadOnlyList<string> Files(string path) => [];

        public bool CanWrite(string path) => false;

        public void DeleteDirectory(string path) => throw new InvalidOperationException("Program Files is changed by its installers, never deleted directly.");
    }
}
