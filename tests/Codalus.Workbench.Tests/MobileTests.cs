using System.Text;
using Codalus.Platform;
using Codalus.Projects.Protocol;
using Codalus.Workbench.Mobile;
using Codalus.Workbench.Setup;

namespace Codalus.Workbench.Tests;

/// <summary>
/// .NET MAUI's devices, workloads and runs (M20a, ADR 0064) with recorded tool output and stand-in processes: nothing
/// starts an emulator or installs anything.
/// </summary>
public sealed class MobileTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("codalus-mobile-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static ProjectInfo Project(string path, bool maui, params string[] frameworks) =>
        new(path, Path.GetFileNameWithoutExtension(path), ProjectStates.Loaded, null, frameworks, "Exe", [], [], [], true) { UsesMaui = maui };

    [Fact]
    public void Frameworks_map_to_platforms_and_runs_go_where_the_host_can_run_them()
    {
        Assert.Equal(MobilePlatform.Android, MobileTargets.PlatformOf("net10.0-android"));
        Assert.Equal(MobilePlatform.Android, MobileTargets.PlatformOf("net10.0-android36.0"));
        Assert.Equal(MobilePlatform.iOS, MobileTargets.PlatformOf("net10.0-ios18.0"));
        Assert.Equal(MobilePlatform.MacCatalyst, MobileTargets.PlatformOf("net10.0-maccatalyst"));
        Assert.Equal(MobilePlatform.Windows, MobileTargets.PlatformOf("net10.0-windows10.0.19041.0"));
        Assert.Equal(MobilePlatform.None, MobileTargets.PlatformOf("net10.0"));

        var app = Project("/src/TodoApp/TodoApp.csproj", maui: true, "net10.0-android", "net10.0-ios", "net10.0-maccatalyst");
        Assert.True(MobileTargets.IsMobile(app));
        Assert.False(MobileTargets.IsMobile(Project("/src/Lib/Lib.csproj", maui: false, "net10.0")));

        // Linux runs only Android; the Mac runs the active framework when it can.
        Assert.Equal("net10.0-android", MobileTargets.RunFramework(app, "net10.0-ios", PlatformKind.Linux));
        Assert.Equal("net10.0-ios", MobileTargets.RunFramework(app, "net10.0-ios", PlatformKind.MacOS));
        Assert.Equal("net10.0-windows10.0.19041.0", MobileTargets.RunFramework(Project("/w/W.csproj", maui: true, "net10.0-windows10.0.19041.0"), null, PlatformKind.Windows)); // M44
        Assert.Null(MobileTargets.RunFramework(Project("/w/W.csproj", maui: true, "net10.0-windows10.0.19041.0"), null, PlatformKind.Linux));

        // Workloads: MAUI's for a MAUI project, only those of frameworks this machine builds; "maui" covers them all.
        Assert.Equal(["maui-android"], MobileTargets.MissingWorkloads(app, [], PlatformKind.Windows)); // no Windows framework here
        Assert.Equal(["maui-android", "maui-ios", "maui-maccatalyst"], MobileTargets.MissingWorkloads(app, [], PlatformKind.MacOS));
        Assert.Equal(["maui-ios"], MobileTargets.MissingWorkloads(app, ["maui-android", "maui-maccatalyst"], PlatformKind.MacOS));
        Assert.Empty(MobileTargets.MissingWorkloads(app, ["maui"], PlatformKind.MacOS));
        Assert.Equal(["android"], MobileTargets.MissingWorkloads(Project("/a/A.csproj", maui: false, "net10.0-android"), [], PlatformKind.Linux));
    }

    [Fact]
    public void The_run_command_is_the_platform_sdks_run_target_with_the_device()
    {
        var emulator = new MobileDevice("emulator-5554", "Pixel 8", MobilePlatform.Android, MobileDeviceKind.Emulator, true);
        var android = MobileTargets.RunArguments("/src/App.csproj", "net10.0-android", emulator, "Debug", new AndroidToolchain.Locations("/sdk", "/jdk", "/sdk/platform-tools/adb", null));
        Assert.Equal(["build", "/src/App.csproj", "-t:Run", "-f", "net10.0-android", "-c", "Debug", "-p:AdbTarget=-s emulator-5554", "-p:AndroidSdkDirectory=/sdk", "-p:JavaSdkDirectory=/jdk"], android);

        var simulator = new MobileDevice("8A1F", "iPhone 16", MobilePlatform.iOS, MobileDeviceKind.Simulator, false);
        Assert.Contains("-p:_DeviceName=:v2:udid=8A1F", MobileTargets.RunArguments("/src/App.csproj", "net10.0-ios", simulator, null));
        var phone = new MobileDevice("00008110-001", "Jane's iPhone", MobilePlatform.iOS, MobileDeviceKind.Device, true);
        var device = MobileTargets.RunArguments("/src/App.csproj", "net10.0-ios", phone, "Debug");
        Assert.Contains("-p:RuntimeIdentifier=ios-arm64", device);
        Assert.Contains("-p:_DeviceName=00008110-001", device);
        Assert.Equal(["build", "/src/App.csproj", "-t:Build;Run", "-f", "net10.0-maccatalyst"], MobileTargets.RunArguments("/src/App.csproj", "net10.0-maccatalyst", null, null));

        Assert.Equal(
            ["build", "/src/App.csproj", "-t:InstallAndroidDependencies", "-f", "net10.0-android", "-p:AndroidSdkDirectory=/home/u/Android/Sdk", "-p:JavaSdkDirectory=/home/u/Android/jdk", "-p:AcceptAndroidSDKLicenses=True"],
            MobileTargets.InstallAndroidDependenciesArguments("/src/App.csproj", "net10.0-android", "/home/u/Android/Sdk", "/home/u/Android/jdk"));
    }

    [Fact]
    public void Debugging_adds_the_platforms_debugger_properties_and_the_adapters_mode()
    {
        var emulator = new MobileDevice("emulator-5554", "Pixel 8", MobilePlatform.Android, MobileDeviceKind.Emulator, true);
        var android = MobileTargets.DebugArguments("net10.0-android", emulator, 50123)!.Value;
        Assert.Equal(["-p:AndroidAttachDebugger=true", "-p:AndroidSdbTargetPort=50123", "-p:AndroidSdbHostPort=50123"], android.RunArguments);
        Assert.Equal((Codalus.Debugging.MonoDebugArguments.Connect, "127.0.0.1", 50123), (android.Adapter.Mode, android.Adapter.Address, android.Adapter.Port));

        var simulator = MobileTargets.DebugArguments("net10.0-ios", new MobileDevice("8A1F", "iPhone 16", MobilePlatform.iOS, MobileDeviceKind.Simulator, true), 50124)!.Value;
        Assert.Equal(Codalus.Debugging.MonoDebugArguments.Listen, simulator.Adapter.Mode);
        Assert.Contains(simulator.RunArguments, a => a.Contains("__XAMARIN_DEBUG_PORT__=50124", StringComparison.Ordinal));
        Assert.Equal(Codalus.Debugging.MonoDebugArguments.Listen, MobileTargets.DebugArguments("net10.0-maccatalyst", null, 50125)!.Value.Adapter.Mode);

        // An iPhone needs mlaunch's tunnel: not yet.
        Assert.Null(MobileTargets.DebugArguments("net10.0-ios", new MobileDevice("0000", "Phone", MobilePlatform.iOS, MobileDeviceKind.Device, true), 50126));
    }

    [Fact]
    public void A_CoreClr_app_is_debugged_in_a_simulator_on_an_iphone_and_on_a_running_android_device_and_nowhere_else_yet()
    {
        // ADR 0115: .NET 11's mobile workloads set UseMonoRuntime to false; the Mono debugger would wait for a runtime
        // that never connects.
        var project = Project("/work/App/App.csproj", maui: true, "net11.0-android", "net11.0-ios", "net10.0-ios") with { CoreClrFrameworks = ["net11.0-android", "net11.0-ios"] };
        Assert.True(MobileTargets.RunsOnCoreClr(project, "net11.0-ios"));
        Assert.True(MobileTargets.RunsOnCoreClr(project, "NET11.0-Android"));
        Assert.False(MobileTargets.RunsOnCoreClr(project, "net10.0-ios"));

        var simulator = new MobileDevice("8A1F", "iPhone 16", MobilePlatform.iOS, MobileDeviceKind.Simulator, true);
        Assert.True(MobileTargets.DebugsCoreClr("net11.0-ios", simulator));
        Assert.True(MobileTargets.DebugsCoreClr("net11.0-ios", new MobileDevice("0000", "Phone", MobilePlatform.iOS, MobileDeviceKind.Device, true))); // the in-app debugger, ADR 0117
        Assert.False(MobileTargets.DebugsCoreClr("net11.0-maccatalyst", null));

        // ADR 0116: on Android the debugger runs on the device, so it has to be up (F5 starts an emulator first).
        Assert.True(MobileTargets.DebugsCoreClr("net11.0-android", new MobileDevice("emulator-5554", "Pixel 8", MobilePlatform.Android, MobileDeviceKind.Emulator, true)));
        Assert.True(MobileTargets.DebugsCoreClr("net11.0-android", new MobileDevice("0a1b2c3d", "Pixel 8 Pro", MobilePlatform.Android, MobileDeviceKind.Device, true)));
        Assert.False(MobileTargets.DebugsCoreClr("net11.0-android", new MobileDevice("avd:Pixel_8", "Pixel 8", MobilePlatform.Android, MobileDeviceKind.Emulator, false)));

        // One property, in quotes: MSBuild's command line would otherwise read the second argument as a property.
        Assert.Equal(
            ["-p:MlaunchAdditionalArgumentsProperty=\"--setenv=DOTNET_STARTUP_HOOKS=/tmp/d/Hook.dll;--setenv=CODALUS_DEBUG_WAIT=/tmp/d/wait\""],
            MobileTargets.CoreClrDebugArguments("/tmp/d/Hook.dll", "/tmp/d/wait"));
    }

    [Fact]
    public void F5_on_an_iphone_builds_the_in_app_debugger_into_folders_of_its_own_and_launches_it_as_a_profiler()
    {
        // ADR 0117: a paired iPhone or iPad debugs a CoreCLR app; an unpaired one doesn't.
        var phone = new MobileDevice("00008110-001", "Phone", MobilePlatform.iOS, MobileDeviceKind.Device, true);
        Assert.True(MobileTargets.DebugsCoreClr("net11.0-ios", phone));
        Assert.False(MobileTargets.DebugsCoreClr("net11.0-ios", phone with { Problem = "Pair the device" }));

        var framework = Path.Combine(_dir, "CodalusDebugger.framework");
        var targets = IosDeviceDebugging.WriteTargets(Path.Combine(_dir, "targets"));
        Assert.Contains("<NativeReference Include=\"$(CodalusInAppDebuggerFramework)\" Kind=\"Framework\" />", File.ReadAllText(targets), StringComparison.Ordinal);
        var written = File.GetLastWriteTimeUtc(targets);
        Assert.Equal(targets, IosDeviceDebugging.WriteTargets(Path.Combine(_dir, "targets")));
        Assert.Equal(written, File.GetLastWriteTimeUtc(targets)); // the same file, not written again

        // F5's build has folders of its own: the app of the user's own builds and of Ctrl+F5 stays as it was.
        Assert.Equal(
            [
                "-p:IntermediateOutputPath=obj/Debug/codalus-device/",
                "-p:OutputPath=bin/Debug/codalus-device/",
                "-p:CustomAfterMicrosoftCommonTargets=" + targets,
                "-p:CodalusInAppDebuggerFramework=" + framework,
                "-p:MlaunchAdditionalArgumentsProperty=\"--setenv=DOTNET_ENABLE_PROFILING=1;--setenv=DOTNET_PROFILER=" + Codalus.Debugging.InAppDebugger.ProfilerClassId
                    + ";--setenv=DOTNET_PROFILER_PATH=@executable_path/Frameworks/CodalusDebugger.framework/CodalusDebugger;--setenv=CODALUS_DEBUG_PORT=50123\"",
            ],
            IosDeviceDebugging.RunArguments(framework, targets, 50123, configuration: null));
        Assert.StartsWith("-p:IntermediateOutputPath=obj/Release/", IosDeviceDebugging.RunArguments(framework, targets, 1, "Release")[0], StringComparison.Ordinal);

        var service = new MobileService(PlatformKind.MacOS, new AndroidToolchain(PlatformKind.MacOS, _ => null, _dir), (_, _, _, _) => Task.FromResult((1, "unexpected")), (_, _, _) => false);
        var project = Project(Path.Combine(_dir, "App", "App.csproj"), maui: true, "net11.0-ios") with { CoreClrFrameworks = ["net11.0-ios"] };
        var plan = service.IosDevicePlan("dotnet", project, "net11.0-ios", phone, "Debug", framework, Path.Combine(_dir, "targets"), 50123);
        Assert.Contains("-p:_DeviceName=00008110-001", plan.ArgumentList!);
        Assert.Contains("-p:RuntimeIdentifier=ios-arm64", plan.ArgumentList!);
        Assert.Contains("-p:CodalusInAppDebuggerFramework=" + framework, plan.ArgumentList!);

        Assert.InRange(IosDeviceDebugging.PickPort(), 49152, 65535);
    }

    [Fact]
    public async Task The_in_app_debugger_is_the_variables_the_shipped_archive_unpacked_once_or_a_checkouts_build()
    {
        string Framework(string folder)
        {
            var framework = Directory.CreateDirectory(Path.Combine(folder, "CodalusDebugger.framework")).FullName;
            File.WriteAllText(Path.Combine(framework, "CodalusDebugger"), "library");
            return framework;
        }

        var cache = Path.Combine(_dir, "cache");
        var none = Directory.CreateDirectory(Path.Combine(_dir, "none")).FullName;
        Assert.Null(IosDeviceDebugging.Framework(cache, none, _ => null));

        // The variable's folder.
        var given = Framework(Path.Combine(_dir, "given"));
        Assert.Equal(given, IosDeviceDebugging.Framework(cache, none, v => v == IosDeviceDebugging.FrameworkVariable ? Path.Combine(_dir, "given") : null));

        // A published install: the archive next to the shell, unpacked into the cache, once per build of it.
        var install = Directory.CreateDirectory(Path.Combine(_dir, "install")).FullName;
        var shipped = Directory.CreateDirectory(Path.Combine(install, "remote", "ios-arm64")).FullName;
        Framework(Path.Combine(_dir, "stage"));
        await using (var archive = File.Create(Path.Combine(shipped, IosDeviceDebugging.Archive)))
        await using (var gzip = new System.IO.Compression.GZipStream(archive, System.IO.Compression.CompressionLevel.Fastest))
        {
            await System.Formats.Tar.TarFile.CreateFromDirectoryAsync(Path.Combine(_dir, "stage"), gzip, includeBaseDirectory: false, Ct);
        }

        await File.WriteAllTextAsync(Path.Combine(shipped, IosDeviceDebugging.ArchiveId), "1.1.0-abc\n", Ct);
        var unpacked = IosDeviceDebugging.Framework(cache, install, _ => null);
        Assert.Equal(Path.Combine(cache, "1.1.0-abc", "CodalusDebugger.framework"), unpacked);
        Assert.Equal("library", await File.ReadAllTextAsync(Path.Combine(unpacked!, "CodalusDebugger"), Ct));
        File.Delete(Path.Combine(shipped, IosDeviceDebugging.Archive));
        await File.WriteAllTextAsync(Path.Combine(shipped, IosDeviceDebugging.Archive), "not read again", Ct);
        Assert.Equal(unpacked, IosDeviceDebugging.Framework(cache, install, _ => null));

        // A source checkout: .work/codalus-debugger-ios-arm64 at the repository's root.
        var checkout = Directory.CreateDirectory(Path.Combine(_dir, "checkout")).FullName;
        await File.WriteAllTextAsync(Path.Combine(checkout, "Codalus.slnx"), "<Solution />", Ct);
        var built = Framework(Path.Combine(checkout, ".work", "codalus-debugger-ios-arm64"));
        var bin = Directory.CreateDirectory(Path.Combine(checkout, "src", "bin")).FullName;
        Assert.Equal(built, IosDeviceDebugging.Framework(cache, bin, _ => null));
    }

    [Fact]
    public void A_CoreClr_debug_plan_copies_the_hook_next_to_the_folder_the_app_reports_in()
    {
        var hook = Path.Combine(_dir, "ide folder", "Codalus.Debugging.StartupHook.dll");
        Directory.CreateDirectory(Path.GetDirectoryName(hook)!);
        File.WriteAllText(hook, "hook");
        var service = new MobileService(PlatformKind.MacOS, new AndroidToolchain(PlatformKind.MacOS, _ => null, _dir), (_, _, _, _) => Task.FromResult((1, "unexpected")), (_, _, _) => false);
        var project = Project(Path.Combine(_dir, "App", "App.csproj"), maui: true, "net11.0-ios") with { CoreClrFrameworks = ["net11.0-ios"] };
        var simulator = new MobileDevice("8A1F", "iPhone 16", MobilePlatform.iOS, MobileDeviceKind.Simulator, true);

        Assert.Null(service.CoreClrDebugPlan("dotnet", project, "net11.0-ios", new MobileDevice("0000", "Phone", MobilePlatform.iOS, MobileDeviceKind.Device, true), "Debug", hook));
        var plan = service.CoreClrDebugPlan("dotnet", project, "net11.0-ios", simulator, "Debug", hook)!.Value;
        try
        {
            Assert.True(Directory.Exists(plan.WaitFolder));
            Assert.Equal(plan.Folder, Path.GetDirectoryName(plan.WaitFolder));
            var copy = Path.Combine(plan.Folder, "Codalus.Debugging.StartupHook.dll");
            Assert.Equal("hook", File.ReadAllText(copy));
            Assert.Contains("-t:Build;Run", plan.Run.ArgumentList!); // .NET 11's Run target doesn't build
            Assert.Contains("-p:_DeviceName=:v2:udid=8A1F", plan.Run.ArgumentList!);
            Assert.Equal(MobileTargets.CoreClrDebugArguments(copy, plan.WaitFolder)[0], plan.Run.ArgumentList![^1]);
        }
        finally
        {
            Directory.Delete(plan.Folder, recursive: true);
        }
    }

    [Fact]
    public void A_CoreClr_android_app_is_started_held_by_dotnet_run_and_debugged_on_the_device_through_adb()
    {
        // ADR 0116: dotnet run's -e reaches the app's environment, and its startup hook is put into the app.
        var service = new MobileService(PlatformKind.MacOS, new AndroidToolchain(PlatformKind.MacOS, n => n == "ANDROID_HOME" ? "/sdk" : null, _dir, p => p == Path.Combine("/sdk", "platform-tools", "adb")), (_, _, _, _) => Task.FromResult((1, "unexpected")), (_, _, _) => false);
        var project = Project(Path.Combine(_dir, "App", "App.csproj"), maui: true, "net11.0-android") with { CoreClrFrameworks = ["net11.0-android"] };
        var emulator = new MobileDevice("emulator-5554", "Pixel 8", MobilePlatform.Android, MobileDeviceKind.Emulator, true);
        var wait = AndroidDebugging.WaitFolder("com.contoso.app", "run1");
        Assert.Equal("/data/data/com.contoso.app/cache/codalus-debug-run1", wait);
        var plan = service.AndroidCoreClrDebugPlan("dotnet", project, "net11.0-android", emulator, "Debug", "/ide/Codalus.Debugging.StartupHook.dll", wait);
        Assert.Equal(
            ["run", "--project", project.Path, "-f", "net11.0-android", "-c", "Debug", "--device", "emulator-5554", "-p:AndroidSdkDirectory=/sdk",
             "-e", "DOTNET_STARTUP_HOOKS=/ide/Codalus.Debugging.StartupHook.dll", "-e", "CODALUS_DEBUG_WAIT=" + wait, "-e", "CODALUS_DEBUG_WAIT_CREATE=1", "-e", "CODALUS_DEBUG_WAIT_SECONDS=900"],
            plan.ArgumentList);

        // The debugger starts as the app's user, with the app's temporary folder (its runtime's pipes are there).
        var adapter = AndroidDebugging.Adapter("/sdk/platform-tools/adb", "emulator-5554", "com.contoso.app", "1.1.0-abc");
        Assert.True(adapter.IsCodalus);
        Assert.Equal(
            ["-s", "emulator-5554", "shell", "-T", "run-as", "com.contoso.app", "env", "TMPDIR=/data/data/com.contoso.app/cache", "/data/data/com.contoso.app/code_cache/codalus-debugger-1.1.0-abc/codalus-debughost", "--clr-dap"],
            adapter.Arguments);

        Assert.Equal("android-arm64", AndroidDebugging.Platform("arm64-v8a\n"));
        Assert.Equal("android-x64", AndroidDebugging.Platform("x86_64"));
        Assert.Null(AndroidDebugging.Platform("armeabi-v7a"));
        Assert.Null(AndroidDebugging.Platform("x86"));
    }

    [Fact]
    public async Task The_debugger_is_pushed_to_the_device_once_per_build_and_copied_into_the_app_once_per_install()
    {
        var bundle = new Codalus.Workbench.Debugging.Remote.CodalusDebuggerBundle(Path.Combine(_dir, "bundle"), IsArchive: false, "1.1.0-abc");
        var commands = new List<string>();
        var inApp = false;
        var staged = false;
        var android = new AndroidDebugging((arguments, _, _) =>
        {
            var command = string.Join(' ', arguments);
            commands.Add(command);
            return Task.FromResult<(int, string)>(command switch
            {
                _ when command.EndsWith("code_cache/codalus-debugger-1.1.0-abc/bundle.id", StringComparison.Ordinal) => inApp ? (0, "bundle.id") : (1, "No such file"),
                "-s emulator-5554 shell ls /data/local/tmp/codalus-debugger-1.1.0-abc/bundle.id" => staged ? (0, "bundle.id") : (1, "No such file"),
                "-s emulator-5554 shell ls /data/local/tmp" => (0, "codalus-debugger-1.0.0-old\nother\n"),
                _ => (0, string.Empty),
            });
        }, _dir);

        // Neither on the device nor in the app: pushed (an older build's copy removed first), then copied in.
        await android.EnsureDebuggerAsync("emulator-5554", "com.contoso.app", bundle, null, TestContext.Current.CancellationToken);
        Assert.Contains("-s emulator-5554 shell rm -rf /data/local/tmp/codalus-debugger-1.0.0-old", commands);
        Assert.DoesNotContain(commands, c => c.Contains("rm -rf /data/local/tmp/other", StringComparison.Ordinal));
        Assert.Contains($"-s emulator-5554 push {bundle.Path} /data/local/tmp/codalus-debugger-1.1.0-abc", commands);
        Assert.Contains("-s emulator-5554 shell run-as com.contoso.app cp -r /data/local/tmp/codalus-debugger-1.1.0-abc/. /data/data/com.contoso.app/code_cache/codalus-debugger-1.1.0-abc/", commands);
        Assert.Contains("-s emulator-5554 shell run-as com.contoso.app chmod 700 /data/data/com.contoso.app/code_cache/codalus-debugger-1.1.0-abc/codalus-debughost", commands);

        // Installed again (code_cache emptied) with the build on the device: only copied in.
        commands.Clear();
        staged = true;
        await android.EnsureDebuggerAsync("emulator-5554", "com.contoso.app", bundle, null, TestContext.Current.CancellationToken);
        Assert.DoesNotContain(commands, c => c.Contains(" push ", StringComparison.Ordinal));
        Assert.Contains(commands, c => c.Contains(" cp -r ", StringComparison.Ordinal));

        // In the app already: nothing to do.
        commands.Clear();
        inApp = true;
        await android.EnsureDebuggerAsync("emulator-5554", "com.contoso.app", bundle, null, TestContext.Current.CancellationToken);
        Assert.Single(commands);

        // A step that fails says adb's words.
        inApp = staged = false;
        var failing = new AndroidDebugging((arguments, _, _) => Task.FromResult<(int, string)>(arguments.Contains("push") ? (1, "adb: error: failed to copy: No space left on device") : arguments[^1].EndsWith("bundle.id", StringComparison.Ordinal) ? (1, "") : (0, "")), _dir);
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => failing.EnsureDebuggerAsync("emulator-5554", "com.contoso.app", bundle, null, TestContext.Current.CancellationToken));
        Assert.Contains("No space left on device", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_apps_next_start_is_marked_as_debugged_so_android_doesnt_kill_it_as_not_responding()
    {
        // Held by the hook, or stopped at a breakpoint in its startup code, the app was killed as an ANR ("bg anr") about
        // 15 seconds into its start. set-debug-app without -w marks that start as debugged; no Java debugger is awaited.
        var commands = new List<string>();
        var android = new AndroidDebugging((arguments, _, _) =>
        {
            commands.Add(string.Join(' ', arguments));
            return Task.FromResult<(int, string)>(arguments.Contains("set-debug-app") ? (0, "") : (1, "unexpected"));
        }, _dir);
        Assert.True(await android.MarkDebuggedAsync("emulator-5554", "com.contoso.app", TestContext.Current.CancellationToken));
        await android.ClearDebuggedAsync("emulator-5554", TestContext.Current.CancellationToken);
        Assert.Equal(["-s emulator-5554 shell am set-debug-app com.contoso.app", "-s emulator-5554 shell am clear-debug-app"], commands);
    }

    [Fact]
    public async Task An_earlier_runs_app_still_running_while_the_build_goes_on_isnt_taken_for_an_unheld_start()
    {
        // The app of an earlier run runs on the device until the install ends it (a build of minutes): F5 waited 30
        // seconds, took it for this run's app started without the hook, and stopped the build (Windows, 1.1.0).
        const string Wait = "/data/data/com.contoso.app/cache/codalus-debug-a";
        var running = "4242";
        var reported = false;
        var android = new AndroidDebugging((arguments, _, _) => Task.FromResult<(int, string)>(string.Join(' ', arguments) switch
        {
            "-s emulator-5554 shell pidof com.contoso.app" => running.Length > 0 ? (0, running + "\n") : (1, ""),
            "-s emulator-5554 shell run-as com.contoso.app cat " + Wait + "/pid" => reported ? (0, running + "\n") : (1, "No such file or directory"),
            _ => (1, "unexpected"),
        }), _dir);
        var poll = TimeSpan.FromMilliseconds(5);
        var unheld = TimeSpan.FromMilliseconds(150);
        var ct = TestContext.Current.CancellationToken;

        // The earlier run's process (4242) runs all along, well past the unheld wait: the wait goes on until the limit.
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        Assert.Equal(AndroidWait.TimedOut, await android.WaitForReportAsync("emulator-5554", "com.contoso.app", Wait, poll, unheld, TimeSpan.FromMilliseconds(600), ct));
        Assert.True(stopwatch.Elapsed >= TimeSpan.FromMilliseconds(600), stopwatch.Elapsed.ToString());

        // The install ends it and this run's app (4343) reports: the wait ends with it.
        var wait = android.WaitForReportAsync("emulator-5554", "com.contoso.app", Wait, poll, unheld, TimeSpan.FromMinutes(1), ct);
        running = "";
        await Task.Delay(50, ct);
        running = "4343";
        reported = true;
        Assert.Equal(AndroidWait.Reported, await wait);

        // A new process that runs without reporting (a Release build) is said to be unheld.
        reported = false;
        running = "";
        wait = android.WaitForReportAsync("emulator-5554", "com.contoso.app", Wait, poll, unheld, TimeSpan.FromMinutes(1), ct);
        await Task.Delay(50, ct);
        running = "5151";
        Assert.Equal(AndroidWait.Unheld, await wait);
    }

    [Fact]
    public async Task The_app_reports_its_process_in_its_wait_folder_and_a_shipped_archive_is_unpacked_once()
    {
        var android = new AndroidDebugging((arguments, _, _) => Task.FromResult<(int, string)>(string.Join(' ', arguments) switch
        {
            "-s emulator-5554 shell run-as com.contoso.app cat /data/data/com.contoso.app/cache/codalus-debug-a/pid" => (0, "11458\n"),
            "-s emulator-5554 shell pidof com.contoso.app" => (0, "11458\n"),
            _ => (1, "run-as: unknown package: com.contoso.app"),
        }), _dir);
        Assert.Equal(11458, await android.ReportedProcessAsync("emulator-5554", "com.contoso.app", "/data/data/com.contoso.app/cache/codalus-debug-a", TestContext.Current.CancellationToken));
        Assert.Null(await android.ReportedProcessAsync("emulator-5554", "com.contoso.app", "/data/data/com.contoso.app/cache/codalus-debug-b", TestContext.Current.CancellationToken));
        Assert.Equal(11458, await android.RunningProcessAsync("emulator-5554", "com.contoso.app", TestContext.Current.CancellationToken));

        // The archive a published install ships (remote/android-arm64/debugger.tar.gz): its top folder is codalus-debugger/.
        var source = Directory.CreateDirectory(Path.Combine(_dir, "pack", "codalus-debugger")).FullName;
        File.WriteAllText(Path.Combine(source, "codalus-debughost"), "host");
        var archive = Path.Combine(_dir, "debugger.tar.gz");
        using (var file = File.Create(archive))
        using (var gzip = new System.IO.Compression.GZipStream(file, System.IO.Compression.CompressionLevel.Fastest))
        {
            System.Formats.Tar.TarFile.CreateFromDirectory(Path.Combine(_dir, "pack"), gzip, includeBaseDirectory: false);
        }

        var bundle = new Codalus.Workbench.Debugging.Remote.CodalusDebuggerBundle(archive, IsArchive: true, "1.1.0-abc");
        var unpacked = android.Unpack(bundle);
        Assert.Equal("host", File.ReadAllText(Path.Combine(unpacked, "codalus-debughost")));
        File.WriteAllText(Path.Combine(unpacked, "codalus-debughost"), "kept");
        Assert.Equal(unpacked, android.Unpack(bundle));
        Assert.Equal("kept", File.ReadAllText(Path.Combine(unpacked, "codalus-debughost")));
    }

    [Fact]
    public void Adb_emulator_simctl_and_devicectl_output_becomes_devices()
    {
        var adb = MobileDevices.ParseAdbDevices("""
            * daemon started successfully
            List of devices attached
            emulator-5554          device product:sdk_gphone64_x86_64 model:sdk_gphone64_x86_64 device:emu64xa transport_id:1
            R58M123ABC             unauthorized usb:1-1 transport_id:2
            0a1b2c3d               device usb:1-2 product:husky model:Pixel_8_Pro device:husky transport_id:3

            """);
        Assert.Equal(3, adb.Count);
        Assert.Equal((MobileDeviceKind.Emulator, true), (adb[0].Kind, adb[0].IsUsable));
        Assert.Contains("Allow USB debugging", adb[1].Problem, StringComparison.Ordinal);
        Assert.Equal(("Pixel 8 Pro", MobileDeviceKind.Device), (adb[2].Name, adb[2].Kind));

        var avds = MobileDevices.ParseAvds("INFO    | Storing crashdata in: /tmp/android-u/emu-crash.db\nPixel_8_API_35\nTablet_API_34\n");
        Assert.Equal(["Pixel_8_API_35", "Tablet_API_34"], avds);
        Assert.Equal("Pixel_8_API_35", MobileDevices.ParseAvdName("Pixel_8_API_35\r\nOK\r\n"));
        var stopped = MobileDevices.StoppedEmulators(avds, new Dictionary<string, string> { ["emulator-5554"] = "Pixel_8_API_35" });
        Assert.Equal(("avd:Tablet_API_34", "Tablet API 34", false), (stopped.Single().Id, stopped.Single().Name, stopped.Single().IsRunning));

        var simulators = MobileDevices.ParseSimulators("""
            {"devices":{
              "com.apple.CoreSimulator.SimRuntime.iOS-17-5":[{"udid":"A1","isAvailable":true,"state":"Shutdown","name":"iPhone 15"}],
              "com.apple.CoreSimulator.SimRuntime.iOS-18-2":[{"udid":"B2","isAvailable":true,"state":"Booted","name":"iPhone 16 Pro"},{"udid":"C3","isAvailable":false,"state":"Shutdown","name":"Broken"}],
              "com.apple.CoreSimulator.SimRuntime.watchOS-11-0":[{"udid":"W1","isAvailable":true,"state":"Shutdown","name":"Apple Watch"}]}}
            """);
        Assert.Equal(["iPhone 16 Pro", "iPhone 15"], simulators.Select(s => s.Name));
        Assert.Equal(("18.2", true), (simulators[0].OsVersion, simulators[0].IsRunning));
        Assert.Equal("iPhone 16 Pro (iOS 18.2, simulator)", simulators[0].Label);

        // The output comes with standard error after it: a warning there doesn't lose the simulators.
        var warned = MobileDevices.ParseSimulators("""
            {"devices":{"com.apple.CoreSimulator.SimRuntime.iOS-18-2":[{"udid":"B2","isAvailable":true,"state":"Booted","name":"iPhone 16 Pro"}]}}
            Malformed runtime bundle ignored: /Library/Developer/CoreSimulator/Volumes/iOS_22A3351
            """);
        Assert.Equal("iPhone 16 Pro", warned.Single().Name);

        var phones = MobileDevices.ParseAppleDevices("""
            {"result":{"devices":[
              {"identifier":"X","deviceProperties":{"name":"Jane's iPhone","osVersionNumber":"18.1"},"hardwareProperties":{"udid":"00008110-001","platform":"iOS","deviceType":"iPhone"},"connectionProperties":{"pairingState":"paired","tunnelIPAddress":"fdb0:1:2::1","tunnelState":"connected"}},
              {"identifier":"Y","deviceProperties":{"name":"Living Room"},"hardwareProperties":{"udid":"TV1","platform":"tvOS"}},
              {"identifier":"Z","deviceProperties":{"name":"New iPad"},"hardwareProperties":{"udid":"00008027-002","platform":"iOS"},"connectionProperties":{"pairingState":"unpaired","tunnelIPAddress":"fdb0:3:4::1","tunnelState":"disconnected"}}]}}
            """);
        Assert.Equal(["Jane's iPhone", "New iPad"], phones.Select(p => p.Name));
        Assert.True(phones[0].IsUsable);
        Assert.Contains("Pair the device", phones[1].Problem, StringComparison.Ordinal);

        // Where the in-app debugger is reached (ADR 0117): the tunnel's address, while the tunnel is up.
        Assert.Equal("fdb0:1:2::1", phones[0].TunnelAddress);
        Assert.Null(phones[1].TunnelAddress);
    }

    [Fact]
    public void A_simulator_the_device_tool_lists_too_is_one_target_and_a_simulator()
    {
        // A booted simulator showed twice, as a simulator and as a device of the same name and identifier: both rows were
        // where runs go, the run resolved to the "device", and debugging it was refused as an iPhone's.
        var simulators = MobileDevices.ParseSimulators("""
            {"devices":{"com.apple.CoreSimulator.SimRuntime.iOS-18-2":[
              {"udid":"B2B2-0001","isAvailable":true,"state":"Booted","name":"iPhone 16"},
              {"udid":"C3C3-0002","isAvailable":true,"state":"Shutdown","name":"iPad Air"}]}}
            """);
        var listed = MobileDevices.ParseAppleDevices("""
            {"result":{"devices":[
              {"identifier":"S","deviceProperties":{"name":"iPhone 16","osVersionNumber":"18.2"},"hardwareProperties":{"udid":"b2b2-0001","platform":"iOS","deviceType":"iPhone"},"connectionProperties":{"pairingState":"paired"}},
              {"identifier":"V","deviceProperties":{"name":"iPhone 16","osVersionNumber":"18.2"},"hardwareProperties":{"udid":"D4D4-0003","platform":"iOS","reality":"virtual"}},
              {"identifier":"P","deviceProperties":{"name":"iPhone 16","osVersionNumber":"18.2"},"hardwareProperties":{"udid":"00008140-009","platform":"iOS","reality":"physical"},"connectionProperties":{"pairingState":"paired"}}]}}
            """);

        // The tool's own word for a simulator, where it gives one.
        Assert.DoesNotContain(listed, d => d.Id == "D4D4-0003");

        var targets = MobileDevices.MergeApple(simulators, listed);
        Assert.Equal(["00008140-009", "C3C3-0002", "B2B2-0001"], targets.Select(t => t.Id)); // the phone, then the simulators by name
        Assert.Equal([MobileDeviceKind.Device, MobileDeviceKind.Simulator, MobileDeviceKind.Simulator], targets.Select(t => t.Kind));

        // A phone and a simulator of one name stay two targets, and only the phone's debugging is refused.
        var simulator = targets.Single(t => t.Id == "B2B2-0001");
        Assert.NotNull(MobileTargets.DebugArguments("net10.0-ios", simulator, 5000));
        Assert.Null(MobileTargets.DebugArguments("net10.0-ios", targets[0], 5000));
    }

    [Fact]
    public void Signing_identities_and_provisioning_profiles_are_read()
    {
        var identities = AppleSigning.ParseIdentities("""
              1) 0123456789ABCDEF0123456789ABCDEF01234567 "Apple Development: Jane Doe (ABCDE12345)"
              2) FEDCBA9876543210FEDCBA9876543210FEDCBA98 "Apple Distribution: Example Ltd (ABCDE12345)"
                 2 valid identities found
            """);
        Assert.Equal(2, identities.Count);
        Assert.Equal(("0123456789ABCDEF0123456789ABCDEF01234567", "ABCDE12345"), (identities[0].Hash, identities[0].Team));

        // A .mobileprovision is a CMS envelope around a plist: bytes before and after it are skipped.
        var plist = """
            <?xml version="1.0" encoding="UTF-8"?>
            <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
            <plist version="1.0"><dict>
              <key>Name</key><string>Todo Development</string>
              <key>TeamIdentifier</key><array><string>ABCDE12345</string></array>
              <key>ExpirationDate</key><date>2027-01-31T10:00:00Z</date>
              <key>Entitlements</key><dict><key>application-identifier</key><string>ABCDE12345.dev.codalus.*</string></dict>
              <key>UUID</key><string>5D2C-UUID</string>
            </dict></plist>
            """;
        var bytes = new byte[] { 0x30, 0x82, 0x10, 0x00 }.Concat(Encoding.UTF8.GetBytes(plist)).Concat(new byte[] { 0xA0, 0x82, 0x00 }).ToArray();
        var profile = AppleSigning.ParseProfile(bytes, "/p/x.mobileprovision")!;
        Assert.Equal(("5D2C-UUID", "Todo Development", "ABCDE12345"), (profile.Uuid, profile.Name, profile.Team));
        Assert.True(profile.Covers("dev.codalus.samples.todoapp"));
        Assert.False(profile.Covers("com.example.other"));
        Assert.False(profile.IsExpired(new DateTimeOffset(2026, 10, 15, 0, 0, 0, TimeSpan.Zero)));
        Assert.True(profile.IsExpired(new DateTimeOffset(2027, 2, 1, 0, 0, 0, TimeSpan.Zero)));
        Assert.Null(AppleSigning.ParseProfile(Encoding.UTF8.GetBytes("not a profile"), "/p/y"));
    }

    [Fact]
    public void The_android_sdk_and_jdk_are_found_from_settings_the_environment_and_the_usual_folders()
    {
        var home = Path.Combine(_dir, "home");
        var sdk = Path.Combine(home, "Android", "Sdk");
        Directory.CreateDirectory(Path.Combine(sdk, "platform-tools"));
        Directory.CreateDirectory(Path.Combine(sdk, "platforms", "android-35"));
        Directory.CreateDirectory(Path.Combine(sdk, "platforms", "android-36"));
        File.WriteAllText(Path.Combine(sdk, "platform-tools", "adb"), "");
        var jvm = Path.Combine(_dir, "jvm");
        foreach (var jdk in new[] { "java-17-openjdk-amd64", "java-21-openjdk-amd64" })
        {
            Directory.CreateDirectory(Path.Combine(jvm, jdk, "bin"));
            File.WriteAllText(Path.Combine(jvm, jdk, "bin", "java"), "");
            File.WriteAllText(Path.Combine(jvm, jdk, "bin", "javac"), "");
        }

        // No settings, no ANDROID_HOME: Android Studio's folder. JAVA_HOME wins over the newest JDK.
        var toolchain = new AndroidToolchain(PlatformKind.Linux, _ => null, home, subdirectories: folder => folder == "/usr/lib/jvm" ? Directory.EnumerateDirectories(jvm) : Directory.Exists(folder) ? Directory.EnumerateDirectories(folder) : []);
        var found = toolchain.Find();
        Assert.Equal(sdk, found.Sdk);
        Assert.Equal(Path.Combine(jvm, "java-21-openjdk-amd64"), found.Jdk);
        Assert.Equal(Path.Combine(sdk, "platform-tools", "adb"), found.Adb);
        Assert.Null(found.Emulator);
        Assert.True(found.IsComplete);

        var status = toolchain.Status(found);
        Assert.Equal(("android-36", ToolState.Found), (status[0].Version, status[0].State));
        Assert.Equal("21", status[1].Version);

        var withJavaHome = new AndroidToolchain(PlatformKind.Linux, n => n == "JAVA_HOME" ? Path.Combine(jvm, "java-17-openjdk-amd64") : null, home);
        Assert.Equal(Path.Combine(jvm, "java-17-openjdk-amd64"), withJavaHome.Find().Jdk);

        // A setting that isn't an SDK is skipped; nothing at all is missing, with where it would be installed.
        var none = new AndroidToolchain(PlatformKind.Linux, _ => null, Path.Combine(_dir, "nobody"), subdirectories: _ => []);
        var missing = none.Find(sdkSetting: Path.Combine(_dir, "not-an-sdk"));
        Assert.Equal((null, null), (missing.Sdk, missing.Jdk));
        Assert.Equal(ToolState.Missing, none.Status(missing)[0].State);
        Assert.Equal(Path.Combine(_dir, "nobody", "Android", "Sdk"), none.DefaultSdkDirectory);
        Assert.Equal(Path.Combine(_dir, "nobody", "Android", "jdk"), none.DefaultJdkDirectory);

        Assert.Equal(Path.Combine(@"C:\Users\u\AppData\Local", "Android", "Sdk"), new AndroidToolchain(PlatformKind.Windows, n => n == "LOCALAPPDATA" ? @"C:\Users\u\AppData\Local" : null, @"C:\Users\u").DefaultSdkDirectory);
        Assert.Equal(Path.Combine("/Users/u", "Library", "Android", "sdk"), new AndroidToolchain(PlatformKind.MacOS, _ => null, "/Users/u").DefaultSdkDirectory);
        Assert.Equal(21, AndroidToolchain.JdkMajor("jdk-21.0.4+7"));
        Assert.Equal(17, AndroidToolchain.JdkMajor("microsoft-17.jdk"));
    }

    [Fact]
    public async Task The_service_lists_devices_keeps_choices_and_starts_an_emulator_until_it_has_booted()
    {
        var home = Path.Combine(_dir, "home");
        var sdk = Path.Combine(home, "Android", "Sdk");
        var adb = Path.Combine(sdk, "platform-tools", "adb");
        var emulatorExe = Path.Combine(sdk, "emulator", "emulator");
        Directory.CreateDirectory(Path.GetDirectoryName(adb)!);
        Directory.CreateDirectory(Path.GetDirectoryName(emulatorExe)!);
        File.WriteAllText(adb, "");
        File.WriteAllText(emulatorExe, "");

        var started = false;
        var polls = 0;
        var calls = new List<string>();
        Task<(int, string)> Run(string program, IReadOnlyList<string> arguments, string? directory, CancellationToken _)
        {
            var line = Path.GetFileName(program) + " " + string.Join(' ', arguments);
            calls.Add(line);
            return Task.FromResult<(int, string)>(line switch
            {
                "adb devices -l" when started && ++polls >= 2 => (0, "List of devices attached\nemulator-5554 device model:sdk_gphone64 transport_id:1\n"),
                "adb devices -l" when started => (0, "List of devices attached\nemulator-5554 offline transport_id:1\n"),
                "adb devices -l" => (0, "List of devices attached\n\n"),
                "adb -s emulator-5554 emu avd name" => (0, "Pixel_8_API_35\nOK\n"),
                "adb -s emulator-5554 shell getprop sys.boot_completed" => (0, "1\n"),
                "emulator -list-avds" => (0, "Pixel_8_API_35\n"),
                "dotnet workload list" => (0, "\nInstalled Workload Id      Manifest Version       Installation Source\n---------------------------------------------------------------------\nmaui-android               10.0.110/10.0.100      SDK 10.0.400\n\nUse `dotnet workload search` to find additional workloads to install.\n"),
                _ => (1, "unexpected"),
            });
        }

        var launched = new List<string>();
        var service = new MobileService(PlatformKind.Linux, new AndroidToolchain(PlatformKind.Linux, _ => null, home), Run, (program, arguments, environment) =>
        {
            launched.Add(Path.GetFileName(program) + " " + string.Join(' ', arguments));
            Assert.Equal(sdk, environment!["ANDROID_HOME"]);
            started = true;
            return true;
        });

        var changed = 0;
        service.Changed += (_, _) => changed++;
        var devices = await service.RefreshAsync(Ct);
        var avd = Assert.Single(devices);
        Assert.Equal(("avd:Pixel_8_API_35", false), (avd.Id, avd.IsRunning));
        Assert.Same(avd, service.DeviceFor(MobilePlatform.Android));
        service.Select(avd);
        Assert.Equal(2, changed);

        var running = await service.StartEmulatorAsync(avd, Ct, poll: TimeSpan.FromMilliseconds(10));
        Assert.Equal(["emulator -avd Pixel_8_API_35"], launched);
        Assert.Equal(("emulator-5554", "Pixel 8 API 35", true), (running!.Id, running.Name, running.IsRunning));

        // The choice was the AVD, so it holds now that the emulator has a serial.
        Assert.Equal("emulator-5554", service.DeviceFor(MobilePlatform.Android)!.Id);
        Assert.Equal("avd:Pixel_8_API_35", service.Selections["Android"]);

        Assert.Equal(["maui-android"], await service.InstalledWorkloadsAsync("dotnet", null, Ct));

        var project = Project(Path.Combine(_dir, "TodoApp", "TodoApp.csproj"), maui: true, "net10.0-android");
        var plan = service.RunPlan("dotnet", project, "net10.0-android", running, "Debug");
        Assert.Equal("dotnet", plan.FileName);
        Assert.Contains("-p:AdbTarget=-s emulator-5554", plan.ArgumentList!);
        Assert.Equal(Path.Combine(_dir, "TodoApp"), plan.WorkingDirectory);
        Assert.Equal(sdk, plan.Environment["ANDROID_HOME"]);

        var debugPlan = service.DebugPlan("dotnet", project, "net10.0-android", running, "Debug", 50200)!.Value;
        Assert.Contains("-p:AdbTarget=-s emulator-5554", debugPlan.Run.ArgumentList!);
        Assert.Contains("-p:AndroidAttachDebugger=true", debugPlan.Run.ArgumentList!);
        Assert.Equal(50200, debugPlan.Adapter.Port);

        var install = service.InstallAndroidDependenciesPlan("dotnet", project);
        Assert.Contains("-t:InstallAndroidDependencies", install.ArgumentList!);
        Assert.Contains("-p:AndroidSdkDirectory=" + sdk, install.ArgumentList!);
    }
}
