using System.Collections.ObjectModel;
using System.Windows.Input;
using Codalus.Shell.Infrastructure;

namespace Codalus.Shell.ViewModels;

/// <summary>
/// An entry of the toolbar's startup project list: a project (<see cref="Path"/> its path), or a pseudo-path the shell
/// reads (a folder's launch configuration, a set of startup projects, ADR 0110).
/// </summary>
public sealed record StartupProjectChoice(string Name, string Path)
{
    public override string ToString() => Name;
}

/// <summary>
/// The standard toolbar under the menu (M29): navigation, open and save, undo and redo, the solution configuration and
/// platform, the startup project and Start; while a Start builds, its progress and Stop; while debugging, the debug
/// commands. The shell keeps it up to date (<see cref="SetSolution"/>, <see cref="SetStartup"/>, <see cref="SetLaunching"/>,
/// <see cref="SetDebugState"/>); choices made here go back through
/// the callbacks.
/// </summary>
public sealed class ToolbarViewModel : ObservableObject
{
    private readonly Func<string, ICommand> _command;
    private readonly Action<string, string> _selectConfiguration;
    private readonly Action<string> _selectStartup;
    private bool _updating;
    private bool _isVisible = true;

    /// <summary>Hidden in distraction-free mode (M23a).</summary>
    public bool IsVisible
    {
        get => _isVisible;
        set => SetField(ref _isVisible, value);
    }
    private string? _configuration;
    private string? _platform;
    private StartupProjectChoice? _startup;
    private string _startLabel = "Start";
    private string? _deviceLabel;
    private string? _deviceToolTip;
    private bool _hasSolution;
    private string? _solutionName;
    private bool _isDebugging;
    private bool _isStopped;
    private bool _isRunning;
    private string? _launchStatus;
    private IReadOnlyList<(string Configuration, string Platform)> _pairs = [];

    private DebugLocationViewModel? _debugLocation;

    public ToolbarViewModel(Func<string, ICommand> command, Action<string, string> selectConfiguration, Action<string> selectStartup, Action undo, Action redo)
    {
        _command = command;
        _selectConfiguration = selectConfiguration;
        _selectStartup = selectStartup;
        UndoCommand = new RelayCommand(undo);
        RedoCommand = new RelayCommand(redo);
    }

    /// <summary>A command's shortcut on this OS, for the buttons' tooltips (M34a); null when it has none.</summary>
    public Func<string, string?>? KeyLabel { get; set; }

    /// <summary>Built-in buttons (by command) the user removed (M23b).</summary>
    public IReadOnlySet<string> Removed { get; private set; } = new HashSet<string>(StringComparer.Ordinal);

    /// <summary>Commands the user added to the standard toolbar (a null toolbar name), then their own toolbars.</summary>
    public IReadOnlyList<(string? Toolbar, IReadOnlyList<ToolbarCommandItem> Items)> Extra { get; private set; } = [];

    public event EventHandler? CustomizationChanged;

    /// <summary>
    /// Plugins' controls (plugin API 1.5.0): those on the standard toolbar (a null title), then each plugin toolbar's, drawn
    /// after the user's groups. The shell builds the controls and keeps them across updates.
    /// </summary>
    public IReadOnlyList<(string? Title, IReadOnlyList<Avalonia.Controls.Control> Controls)> PluginGroups { get; private set; } = [];

    public void SetPluginGroups(IReadOnlyList<(string? Title, IReadOnlyList<Avalonia.Controls.Control> Controls)> groups)
    {
        PluginGroups = groups;
        CustomizationChanged?.Invoke(this, EventArgs.Empty);
    }

    public void ApplyCustomization(IReadOnlySet<string> removed, IReadOnlyList<(string? Toolbar, IReadOnlyList<ToolbarCommandItem> Items)> extra)
    {
        Removed = removed;
        Extra = extra;
        CustomizationChanged?.Invoke(this, EventArgs.Empty);
    }

    public ICommand BackCommand => _command("workbench.navigateBack");

    public ICommand ForwardCommand => _command("workbench.navigateForward");

    public ICommand OpenCommand => _command("workbench.openSolution");

    public ICommand SaveCommand => _command("file.save");

    public ICommand SaveAllCommand => _command("file.saveAll");

    public ICommand UndoCommand { get; }

    public ICommand RedoCommand { get; }

    /// <summary>Start Debugging, or Continue when stopped at a breakpoint (F5).</summary>
    public ICommand StartCommand => _command(_isStopped ? "debug.continue" : "debug.start");

    public ICommand StartWithoutDebuggingCommand => _command("run.startWithoutDebugging");

    /// <summary>The Start drop-down's entry while a set of startup projects is chosen (ADR 0110).</summary>
    public ICommand ConfigureStartupProjectsCommand => field ??= _command("run.configureStartupProjects");

    public ICommand BreakAllCommand => _command("debug.pause");

    public ICommand StopCommand => _command(_isDebugging ? "debug.stop" : "run.stop");

    public ICommand RestartCommand => _command("debug.restart");

    public ICommand StepOverCommand => _command("debug.stepOver");

    public ICommand StepIntoCommand => _command("debug.stepInto");

    public ICommand StepOutCommand => _command("debug.stepOut");

    public ICommand SearchCommand => _command("workbench.action.featureSearch");

    public ObservableCollection<string> Configurations { get; } = [];

    public ObservableCollection<string> Platforms { get; } = [];

    public ObservableCollection<StartupProjectChoice> StartupProjects { get; } = [];

    public bool HasSolution
    {
        get => _hasSolution;
        private set => SetField(ref _hasSolution, value);
    }

    /// <summary>The open solution's name, shown in the title bar.</summary>
    public string? SolutionName
    {
        get => _solutionName;
        private set => SetField(ref _solutionName, value);
    }

    public string? Configuration
    {
        get => _configuration;
        set
        {
            if (SetField(ref _configuration, value) && !_updating && value is not null)
            {
                Select(value, _platform);
            }
        }
    }

    public string? Platform
    {
        get => _platform;
        set
        {
            if (SetField(ref _platform, value) && !_updating && value is not null && _configuration is not null)
            {
                Select(_configuration, value);
            }
        }
    }

    public StartupProjectChoice? StartupProject
    {
        get => _startup;
        set
        {
            if (SetField(ref _startup, value) && !_updating && value is not null)
            {
                _selectStartup(value.Path);
            }
        }
    }

    /// <summary>Whether Start starts a set of startup projects (ADR 0110): the drop-down then offers Configure Startup Projects.</summary>
    public bool IsStartupSet { get; private set; }

    /// <summary>The Start button's text: the startup project and its launch profile, or "Start".</summary>
    public string StartLabel
    {
        get => _startLabel;
        private set => SetField(ref _startLabel, value);
    }

    /// <summary>The Debug Location toolbar's process, thread and frame (M14b), shown while paused.</summary>
    public DebugLocationViewModel? DebugLocation
    {
        get => _debugLocation;
        set => SetField(ref _debugLocation, value);
    }

    public bool IsDebugging
    {
        get => _isDebugging;
        private set => SetField(ref _isDebugging, value);
    }

    /// <summary>Stopped at a breakpoint or a step: Continue and the step commands apply.</summary>
    public bool IsStopped
    {
        get => _isStopped;
        private set => SetField(ref _isStopped, value);
    }

    /// <summary>Running under the debugger: Break All applies.</summary>
    public bool CanBreak => _isDebugging && !_isStopped;

    /// <summary>A program runs without the debugger: Stop applies.</summary>
    public bool IsRunning
    {
        get => _isRunning;
        private set => SetField(ref _isRunning, value);
    }

    /// <summary>
    /// A Start (F5, Ctrl+F5) is building or starting its program: from the click, Stop shows (and cancels it), and the
    /// toolbar says what it's doing instead of the Start buttons.
    /// </summary>
    public bool IsLaunching => _launchStatus is not null;

    /// <summary>What a Start is doing ("Building App…", "Starting App…"), or null.</summary>
    public string? LaunchStatus
    {
        get => _launchStatus;
        private set => SetField(ref _launchStatus, value);
    }

    public bool CanStop => _isDebugging || _isRunning || IsLaunching;

    public bool CanStart => _hasSolution && !_isDebugging && !IsLaunching;

    /// <summary>The solution's configurations ("Debug", "Release") and platforms, and the active pair; null: none open.</summary>
    public void SetSolution(IReadOnlyList<(string Configuration, string Platform)>? pairs, (string Configuration, string Platform)? active, string? name = null)
    {
        SolutionName = name;
        _updating = true;
        try
        {
            _pairs = pairs ?? [];
            Replace(Configurations, _pairs.Select(p => p.Configuration).Distinct(StringComparer.Ordinal));
            Replace(Platforms, _pairs.Where(p => active is null || p.Configuration == active.Value.Configuration).Select(p => p.Platform).Distinct(StringComparer.Ordinal));
            Configuration = active?.Configuration;
            Platform = active?.Platform;
            HasSolution = pairs is not null;
            OnPropertyChanged(nameof(CanStart));
            OnPropertyChanged(nameof(CanHotReload));
        }
        finally
        {
            _updating = false;
        }
    }

    /// <summary>
    /// The executable projects (and the sets of startup projects), the chosen one and its launch profile. A set of
    /// startup projects has no profile of its own: its name is the Start button's text.
    /// </summary>
    public void SetStartup(IReadOnlyList<StartupProjectChoice> projects, string? startup, string? profile, bool startupSet = false)
    {
        _updating = true;
        try
        {
            IsStartupSet = startupSet;
            Replace(StartupProjects, projects);
            StartupProject = StartupProjects.FirstOrDefault(p => string.Equals(p.Path, startup, StringComparison.Ordinal))
                             ?? StartupProjects.FirstOrDefault(p => Codalus.Workbench.Projects.SolutionService.PathComparer.Equals(p.Path, startup));
            StartLabel = StartupProject is null ? "Start" : profile is null || profile == StartupProject.Name ? StartupProject.Name : $"{StartupProject.Name}: {profile}";
        }
        finally
        {
            _updating = false;
        }
    }

    /// <summary>
    /// The device a mobile startup project runs on (M20a): its platform and name ("Android: Pixel 9"), or null when the
    /// startup project isn't one.
    /// </summary>
    public string? DeviceLabel
    {
        get => _deviceLabel;
        private set
        {
            if (SetField(ref _deviceLabel, value))
            {
                OnPropertyChanged(nameof(HasDevice));
            }
        }
    }

    public bool HasDevice => _deviceLabel is not null;

    public ICommand SelectDeviceCommand => _command("mobile.selectDevice");

    /// <summary>The device button's tooltip: which project and framework Start runs on the device.</summary>
    public string? DeviceToolTip
    {
        get => _deviceToolTip;
        private set => SetField(ref _deviceToolTip, value);
    }

    public void SetDevice(string? label, string? toolTip)
    {
        DeviceLabel = label;
        DeviceToolTip = toolTip;
    }

    /// <summary>A Start's progress, from the click until its program runs or its debug session starts; null when it's over.</summary>
    public void SetLaunching(string? status)
    {
        var was = IsLaunching;
        LaunchStatus = status;
        if (was != IsLaunching)
        {
            OnPropertyChanged(nameof(IsLaunching));
            OnPropertyChanged(nameof(CanStop));
            OnPropertyChanged(nameof(CanStart));
            OnPropertyChanged(nameof(CanHotReload));
        }
    }

    public void SetDebugState(bool debugging, bool stopped, bool running)
    {
        IsDebugging = debugging;
        IsStopped = stopped;
        IsRunning = running;
        OnPropertyChanged(nameof(CanBreak));
        OnPropertyChanged(nameof(CanStop));
        OnPropertyChanged(nameof(CanStart));
        OnPropertyChanged(nameof(StartCommand));
        OnPropertyChanged(nameof(StopCommand));
        OnPropertyChanged(nameof(CanHotReload));
    }

    // ------------------------------------------------------------------ Hot Reload (deferred from M15b)

    private bool _hotReloadSupported;
    private bool _hotReloadRunning;
    private bool _hotReloadOnStart;

    /// <summary>The Hot Reload button: Apply Code Changes while a program runs with Hot Reload, else Start with Hot Reload.</summary>
    public ICommand HotReloadCommand => _command(_hotReloadRunning ? "run.applyCodeChanges" : "run.startWithHotReload");

    public ICommand StartWithHotReloadCommand => _command("run.startWithHotReload");

    public ICommand ApplyCodeChangesCommand => _command("run.applyCodeChanges");

    public ICommand StopRunningCommand => _command("run.stop");

    public ICommand ToggleHotReloadOnStartCommand => _command("run.toggleHotReloadOnStart");

    public ICommand HotReloadSettingsCommand => _command("run.hotReloadSettings");

    /// <summary>The startup project supports Hot Reload (.NET 6 or later), or a program runs with it.</summary>
    public bool CanHotReload => (_hasSolution && _hotReloadSupported && !_isDebugging && !IsLaunching) || _hotReloadRunning;

    /// <summary>A program runs under Hot Reload: the button applies code changes.</summary>
    public bool IsHotReloadRunning => _hotReloadRunning;

    /// <summary>The <c>run.hotReload</c> setting: Start Without Debugging runs with Hot Reload.</summary>
    public bool HotReloadOnStart => _hotReloadOnStart;

    /// <summary>The Hot Reload button's state.</summary>
    public void SetHotReload(bool supported, bool running, bool onStart)
    {
        (_hotReloadSupported, _hotReloadRunning, _hotReloadOnStart) = (supported, running, onStart);
        OnPropertyChanged(nameof(CanHotReload));
        OnPropertyChanged(nameof(IsHotReloadRunning));
        OnPropertyChanged(nameof(HotReloadOnStart));
        OnPropertyChanged(nameof(HotReloadCommand));
    }

    // ------------------------------------------------------------------ the Start drop-down: launch profiles

    private LaunchMenu? _launchMenu;

    /// <summary>
    /// The Start button's drop-down for the startup project: its launch profiles and, for a web app, the debugging
    /// browser and script debugging. Null when there's nothing to choose (no startup project, several, a folder's
    /// launch configurations).
    /// </summary>
    public LaunchMenu? LaunchMenu => _launchMenu;

    /// <summary>The drop-down's choices changed: the view rebuilds it (also while it's open).</summary>
    public event EventHandler? LaunchMenuChanged;

    /// <summary>The drop-down opens: the shell reads the launch settings again, as the file may have changed.</summary>
    public Action? LaunchMenuOpening { get; set; }

    /// <summary>Makes a launch profile (the parameter, its name) the startup project's.</summary>
    public Action<string>? SelectLaunchProfile { get; set; }

    /// <summary>Sets <c>debug.browser</c> to the parameter (<c>auto</c>, <c>chrome</c>, <c>edge</c>, <c>chromium</c>).</summary>
    public Action<string>? SelectBrowser { get; set; }

    /// <summary>Sets <c>debug.javaScript</c>.</summary>
    public Action<bool>? SelectScriptDebugging { get; set; }

    /// <summary>Opens the startup project's properties on its Debug page.</summary>
    public Action? OpenDebugProperties { get; set; }

    public ICommand SelectLaunchProfileCommand => field ??= new RelayCommand(p =>
    {
        if (p is string name)
        {
            SelectLaunchProfile?.Invoke(name);
        }
    });

    public ICommand SelectBrowserCommand => field ??= new RelayCommand(p =>
    {
        if (p is string browser)
        {
            SelectBrowser?.Invoke(browser);
        }
    });

    public ICommand SelectScriptDebuggingCommand => field ??= new RelayCommand(p =>
    {
        if (p is bool enabled)
        {
            SelectScriptDebugging?.Invoke(enabled);
        }
    });

    public ICommand DebugPropertiesCommand => field ??= new RelayCommand(() => OpenDebugProperties?.Invoke());

    /// <summary>The drop-down's choices; unchanged ones raise nothing, so an open menu isn't rebuilt for nothing.</summary>
    public void SetLaunchMenu(LaunchMenu? menu)
    {
        if (LaunchMenu.Same(_launchMenu, menu))
        {
            return;
        }

        _launchMenu = menu;
        OnPropertyChanged(nameof(LaunchMenu));
        LaunchMenuChanged?.Invoke(this, EventArgs.Empty);
    }

    private void Select(string configuration, string? platform)
    {
        var pair = _pairs.FirstOrDefault(p => p.Configuration == configuration && p.Platform == platform);
        if (pair == default)
        {
            pair = _pairs.FirstOrDefault(p => p.Configuration == configuration);
        }

        if (pair != default)
        {
            _selectConfiguration(pair.Configuration, pair.Platform);
        }
    }

    private static void Replace<T>(ObservableCollection<T> target, IEnumerable<T> items)
    {
        var list = items.ToList();
        if (target.SequenceEqual(list))
        {
            return;
        }

        target.Clear();
        foreach (var item in list)
        {
            target.Add(item);
        }
    }
}

/// <summary>The Start drop-down's choices for <see cref="ProjectName"/> (see <see cref="ToolbarViewModel.LaunchMenu"/>).</summary>
/// <param name="Current">The profile a Start uses: the chosen one, else the first that runs.</param>
/// <param name="Web">The browser choices, for a project whose profiles have a page; else null.</param>
public sealed record LaunchMenu(string ProjectName, IReadOnlyList<LaunchProfileChoice> Profiles, string? Current, WebLaunchChoices? Web)
{
    public static bool Same(LaunchMenu? a, LaunchMenu? b) =>
        ReferenceEquals(a, b)
        || (a is not null && b is not null
            && a.ProjectName == b.ProjectName && a.Current == b.Current
            && a.Profiles.SequenceEqual(b.Profiles)
            && (ReferenceEquals(a.Web, b.Web) || (a.Web is not null && b.Web is not null
                && a.Web with { Browsers = [] } == b.Web with { Browsers = [] }
                && a.Web.Browsers.SequenceEqual(b.Web.Browsers))));
}

/// <summary>A launch profile; <paramref name="Unsupported"/> says why it can't run in Codalus IDE (null: it runs).</summary>
public sealed record LaunchProfileChoice(string Name, string? Unsupported = null);

/// <summary>
/// The debugging browser (<c>debug.browser</c>: its value, the browser it finds, the choices) and script debugging
/// (<c>debug.javaScript</c>).
/// </summary>
public sealed record WebLaunchChoices(string Browser, string? BrowserName, IReadOnlyList<BrowserChoice> Browsers, bool ScriptDebugging);

/// <summary>A <c>debug.browser</c> value; <paramref name="Installed"/> is false for a browser this machine doesn't have.</summary>
public sealed record BrowserChoice(string Setting, string Label, bool Installed);

/// <summary>A command the user put on a toolbar (M23b).</summary>
public sealed record ToolbarCommandItem(string Command, string Title, System.Windows.Input.ICommand Run);
