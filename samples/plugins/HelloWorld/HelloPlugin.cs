using Codalus.Plugins;

namespace HelloWorld;

/// <summary>
/// The sample plugin. Everything visible before activation (menus, the key binding, the tool window, the
/// settings) comes from codalus-plugin.json; this code only provides behavior.
/// </summary>
public sealed class HelloPlugin : ICodalusPlugin
{
    private int _greetings;
    private FolderScm? _scm;

    public Task ActivateAsync(IPluginContext context, CancellationToken cancellationToken)
    {
        var output = context.Window.CreateOutputChannel("Greetings");
        var status = context.Window.CreateStatusBarItem("count", StatusBarAlignment.Right, priority: 10);
        status.Command = "hello.sayHello";
        status.Tooltip = "Greetings so far (click to greet again)";
        status.Text = "Hello: 0";
        status.Show();

        var tree = new GreetingTree(context.Settings);

        context.Subscriptions.Add(context.Commands.Register("hello.sayHello", async (_, ct) =>
        {
            var greeting = context.Settings.GetValue("hello.greeting", "Hello");
            _greetings++;
            status.Text = $"Hello: {_greetings}";
            output.AppendLine($"{greeting}, Codalus! (#{_greetings})");
            var choice = await context.Window.ShowNotificationAsync(NotificationSeverity.Info, $"{greeting}, Codalus!", ["Show Output"], ct);
            if (choice == "Show Output")
            {
                output.Show();
            }

            return _greetings;
        }));

        // Toolbar and status bar controls (API 1.5.0): each runs its command with the user's value; the plugin answers by
        // setting the label, and the other drop-down, with Window.SetToolbarItem.
        context.Subscriptions.Add(context.Commands.Register("hello.chooseGreeting", (invocation, _) =>
        {
            var greeting = invocation.Arg<string>(0) ?? "Hello";
            context.Window.SetToolbarItem("greeting", new ToolbarItemState { Value = greeting });
            context.Window.SetToolbarItem("mood", new ToolbarItemState { Value = greeting });
            context.Window.SetToolbarItem("said", new ToolbarItemState { Text = $"Greeting: {greeting}" });
            return Task.FromResult<object?>(greeting);
        }));
        context.Subscriptions.Add(context.Commands.Register("hello.search", (invocation, _) =>
        {
            var text = invocation.Arg<string>(0) ?? string.Empty;
            string[] found = [.. new[] { "Hello", "Hi", "Ahoy" }.Where(g => g.Contains(text, StringComparison.OrdinalIgnoreCase))];
            context.Window.SetToolbarItem("said", new ToolbarItemState { Text = text.Length == 0 ? "Nothing searched" : $"Found: {string.Join(", ", found)}" });
            return Task.FromResult<object?>(found);
        }));
        context.Subscriptions.Add(context.Commands.Register("hello.toggleLoud", (invocation, _) =>
        {
            var loud = invocation.Arg<bool>(0);
            context.Window.SetToolbarItem("said", new ToolbarItemState { Text = loud ? "LOUD" : "quiet" });
            return Task.FromResult<object?>(loud);
        }));

        // Round-trips JSON arguments; used by the integration tests.
        context.Subscriptions.Add(context.Commands.Register("hello.echo", (invocation, _) =>
            Task.FromResult<object?>(new { count = invocation.Args.Count, args = invocation.Args })));

        // Calls back into the shell: executes the command named in the first argument with the remaining ones.
        context.Subscriptions.Add(context.Commands.Register("hello.callShell", async (invocation, ct) =>
            await context.Commands.ExecuteAsync(invocation.Arg<string>(0)!, ct, [.. invocation.Args.Skip(1).Cast<object?>()])));

        context.Subscriptions.Add(context.Commands.Register("hello.refresh", tree.Refresh));

        // A task in the status bar (API 1.0): counts to ten, reporting each step, until done or cancelled.
        context.Subscriptions.Add(context.Commands.Register("hello.count", async (_, ct) =>
            await context.Window.WithProgressAsync<object?>("Counting", async (progress, token) =>
            {
                for (var i = 1; i <= 10; i++)
                {
                    progress.Report(new ProgressReport($"{i} of 10", i * 10));
                    try
                    {
                        await Task.Delay(TimeSpan.FromMilliseconds(400), token);
                    }
                    catch (OperationCanceledException)
                    {
                        return $"cancelled at {i}";
                    }
                }

                return "done";
            }, cancellable: true, ct)));

        // A file system (API 1.0): files in memory under the scheme "hello", which the editor opens and saves.
        var files = new MemoryFiles();
        context.Subscriptions.Add(context.Commands.Register("hello.mountFiles", (_, _) =>
        {
            context.Subscriptions.Add(context.FileSystems.RegisterProvider("hello", files));
            return Task.FromResult<object?>(context.FileSystems.RootOf("hello"));
        }));
        context.Subscriptions.Add(context.Commands.Register("hello.readFile", async (invocation, ct) =>
            System.Text.Encoding.UTF8.GetString(await files.ReadFileAsync(invocation.Arg<string>(0)!, ct))));

        // An authentication provider (API 1.0): sessions in memory; any plugin can ask for one, with the user's consent.
        context.Subscriptions.Add(context.Authentication.RegisterProvider("hello-accounts", "Hello Accounts", new MemoryAccounts()));
        context.Subscriptions.Add(context.Commands.Register("hello.signIn", async (_, ct) =>
            (await context.Authentication.GetSessionAsync("hello-accounts", ["read"], createIfNone: true, ct))?.Account));

        // A source control provider (API 1.0): every file of the folder is "modified" until committed.
        context.Subscriptions.Add(context.Commands.Register("hello.startScm", (invocation, _) =>
        {
            var scm = new FolderScm(invocation.Arg<string>(0)!, context.SourceControl);
            context.Subscriptions.Add(context.SourceControl.RegisterProvider("hello-scm", "Hello Source Control", scm.Root, scm));
            _scm = scm;
            scm.Publish();
            return Task.FromResult<object?>(null);
        }));

        // A file's menu in the Source Control Providers window (API 1.3.0, sourceControl/resource): the file's path, its
        // group's id and the provider's id. Forget leaves the file out of the list until the next commit.
        context.Subscriptions.Add(context.Commands.Register("hello.forgetScmFile", (invocation, _) =>
        {
            var path = invocation.Arg<string>(0)!;
            _scm?.Forget(path);
            return Task.FromResult<object?>($"{invocation.Arg<string>(2)}/{invocation.Arg<string>(1)}: {Path.GetFileName(path)}");
        }));

        // Prompts (API 1.1): a quick pick, then input boxes for a folder and a file, each with a Browse button that opens
        // the OS's picker. Returns the answers; the integration tests answer through the host.
        context.Subscriptions.Add(context.Commands.Register("hello.ask", async (_, ct) =>
        {
            var picked = await context.Window.ShowQuickPickAsync(
                [new QuickPickItem("Hello") { Description = "hello", Detail = "A greeting" }, new QuickPickItem("Goodbye") { Description = "goodbye" }],
                "Pick a word",
                ct);
            var folder = await context.Window.ShowInputBoxAsync(new InputBoxOptions("Folder") { Prompt = "A folder to greet.", Browse = InputBoxBrowse.Folder }, ct);
            var file = await context.Window.ShowInputBoxAsync(new InputBoxOptions("File") { Prompt = "A file to greet.", Browse = InputBoxBrowse.File }, ct);
            return new { picked = picked?.Description, folder, file };
        }));

        // A dialog (API 1.6.0): a name, which OnButton won't take empty (it shows why and keeps the dialog open), a check box
        // and a tree of planets with check boxes; then a question in a dialog of its own. The dialog's id is a view's while
        // it's open: SetView changes it.
        context.Subscriptions.Add(context.Commands.Register("hello.greetDialog", async (_, ct) =>
        {
            static ViewNode Content(string? error) => ViewNode.Stack(
            [
                ViewNode.Label("Who should be greeted?"),
                ViewNode.TextBox("name", null, "Name"),
                .. error is null ? Array.Empty<ViewNode>() : [ViewNode.Label(error, "error")],
                ViewNode.CheckBox("polite", "Politely", true),
                ViewNode.Tree("planets",
                    ViewNode.TreeItem("earth", "Earth") with { Checked = true },
                    ViewNode.TreeItem("mars", "Mars") with { Checked = false }),
            ]);
            var dialog = await context.Window.ShowDialogAsync(new DialogOptions("hello.greetDialog", "Greet Someone", Content(null))
            {
                OnButton = (result, _) =>
                {
                    if (string.IsNullOrWhiteSpace(result.Value("name")))
                    {
                        context.Window.SetView("hello.greetDialog", Content("A name is needed."));
                        return Task.FromResult(false);
                    }

                    return Task.FromResult(true);
                },
            }, ct);
            if (dialog.Button != "ok")
            {
                return new { name = (string?)null, polite = false, planets = Array.Empty<string>(), loudness = (string?)null };
            }

            var name = dialog.Value("name")!;
            var loudness = await context.Window.ShowMessageAsync(new MessageOptions($"Greet {name} loudly?", ["Loudly", "Quietly"])
            {
                Detail = "Loudly wakes the neighbors.",
                Severity = NotificationSeverity.Warning,
                DefaultButton = "Quietly",
            }, ct);
            return new { name, polite = dialog.IsChecked("polite"), planets = new[] { "earth", "mars" }.Where(dialog.IsChecked).ToArray(), loudness };
        }));

        // Simulates a fatal plugin bug, so the shell's host supervision can be exercised.
        context.Subscriptions.Add(context.Commands.Register("hello.crashHost", () => Environment.Exit(42)));

        context.Subscriptions.Add(context.Window.RegisterTreeDataProvider("hello.view", tree));

        context.Settings.Changed += async (_, e) =>
        {
            if (e.Affects("hello.greeting") || e.Affects("hello.times"))
            {
                tree.Refresh();
            }

            if (e.Affects("hello.announce") && context.Settings.GetValue("hello.announce", false))
            {
                await context.Window.ShowNotificationAsync(NotificationSeverity.Info, "Announcements are on.");
            }
        };

        context.Log.Info("Hello World activated.");
        return Task.CompletedTask;
    }

    /// <summary>Two levels: one node per greeting, each with the letters of the greeting.</summary>
    private sealed class GreetingTree(ISettings settings) : ITreeDataProvider<string>
    {
        public event EventHandler<TreeDataChangedEventArgs<string>>? Changed;

        public void Refresh() => Changed?.Invoke(this, new TreeDataChangedEventArgs<string>(null));

        public Task<IReadOnlyList<string>> GetChildrenAsync(string? element, CancellationToken cancellationToken)
        {
            var greeting = settings.GetValue("hello.greeting", "Hello");
            if (element is null)
            {
                var times = settings.GetValue("hello.times", 1);
                return Task.FromResult<IReadOnlyList<string>>([.. Enumerable.Range(1, times).Select(i => $"{greeting} #{i}")]);
            }

            return Task.FromResult<IReadOnlyList<string>>(element.Contains('#') ? [.. greeting.Select((c, i) => $"{i}:{c}")] : []);
        }

        public TreeItem GetTreeItem(string element) => element.Contains('#')
            ? new TreeItem(element) { Icon = "info", Collapsible = TreeItemCollapsibleState.Collapsed, Command = new TreeItemCommand("hello.sayHello") }
            : new TreeItem(element[(element.IndexOf(':') + 1)..]) { Description = "letter " + element[..element.IndexOf(':')] };
    }
}

/// <summary>A small writable file system in memory: <c>/readme.md</c> and <c>/notes/todo.txt</c> to start with.</summary>
internal sealed class MemoryFiles : IFileSystemProvider
{
    private readonly Dictionary<string, byte[]> _files = new(StringComparer.Ordinal)
    {
        ["/readme.md"] = "# Hello\n\nServed by the Hello World plugin.\n"u8.ToArray(),
        ["/notes/todo.txt"] = "water the plants\n"u8.ToArray(),
    };

    private static string Parent(string path) => path.LastIndexOf('/') is var slash and > 0 ? path[..slash] : "/";

    private bool IsDirectory(string path) => path == "/" || _files.Keys.Any(f => f.StartsWith(path + "/", StringComparison.Ordinal));

    public Task<FileStat> StatAsync(string path, CancellationToken cancellationToken)
    {
        lock (_files)
        {
            return Task.FromResult(_files.TryGetValue(path, out var content) ? new FileStat(true, false, content.Length, DateTimeOffset.UnixEpoch)
                : IsDirectory(path) ? new FileStat(true, true, 0, DateTimeOffset.UnixEpoch) : FileStat.Missing);
        }
    }

    public Task<IReadOnlyList<DirectoryEntry>> ReadDirectoryAsync(string path, CancellationToken cancellationToken)
    {
        var prefix = path == "/" ? "/" : path + "/";
        lock (_files)
        {
            IReadOnlyList<DirectoryEntry> entries = [.. _files.Keys.Where(f => f.StartsWith(prefix, StringComparison.Ordinal))
                .Select(f => f[prefix.Length..].Split('/')[0]).Distinct()
                .Select(name => _files.TryGetValue(prefix + name, out var content)
                    ? new DirectoryEntry(name, false, content.Length, DateTimeOffset.UnixEpoch)
                    : new DirectoryEntry(name, true, 0, DateTimeOffset.UnixEpoch))];
            return Task.FromResult(entries);
        }
    }

    public Task<byte[]> ReadFileAsync(string path, CancellationToken cancellationToken)
    {
        lock (_files)
        {
            return _files.TryGetValue(path, out var content) ? Task.FromResult(content) : throw new FileNotFoundException("No such file.", path);
        }
    }

    public Task WriteFileAsync(string path, byte[] content, CancellationToken cancellationToken)
    {
        lock (_files)
        {
            _files[path] = content;
        }

        return Task.CompletedTask;
    }

    public Task DeleteAsync(string path, bool recursive, CancellationToken cancellationToken)
    {
        lock (_files)
        {
            _files.Remove(path);
            foreach (var key in _files.Keys.Where(f => recursive && f.StartsWith(path + "/", StringComparison.Ordinal)).ToList())
            {
                _files.Remove(key);
            }
        }

        return Task.CompletedTask;
    }

    public Task RenameAsync(string source, string target, bool overwrite, CancellationToken cancellationToken)
    {
        lock (_files)
        {
            if (!_files.Remove(source, out var content))
            {
                throw new FileNotFoundException("No such file.", source);
            }

            _files[target] = content;
        }

        return Task.CompletedTask;
    }

    public Task CreateDirectoryAsync(string path, CancellationToken cancellationToken) => Task.CompletedTask;
}

/// <summary>Sign-ins in memory: each new session is the next "user N", with a made-up token.</summary>
internal sealed class MemoryAccounts : IAuthenticationProvider
{
    private readonly List<AuthenticationSession> _sessions = [];

    public Task<IReadOnlyList<AuthenticationSession>> GetSessionsAsync(IReadOnlyList<string>? scopes, CancellationToken cancellationToken)
    {
        lock (_sessions)
        {
            IReadOnlyList<AuthenticationSession> sessions = [.. _sessions.Where(s => scopes is null || scopes.All(s.Scopes.Contains))];
            return Task.FromResult(sessions);
        }
    }

    public Task<AuthenticationSession> CreateSessionAsync(IReadOnlyList<string> scopes, CancellationToken cancellationToken)
    {
        lock (_sessions)
        {
            var session = new AuthenticationSession(Guid.NewGuid().ToString("N"), "token-" + (_sessions.Count + 1), $"user {_sessions.Count + 1}", scopes);
            _sessions.Add(session);
            return Task.FromResult(session);
        }
    }

    public Task RemoveSessionAsync(string sessionId, CancellationToken cancellationToken)
    {
        lock (_sessions)
        {
            _sessions.RemoveAll(s => s.Id == sessionId);
        }

        return Task.CompletedTask;
    }
}

/// <summary>A pretend source control: the folder's files are changes until a commit, which records its message.</summary>
internal sealed class FolderScm(string root, ISourceControl sourceControl) : ISourceControlProvider
{
    private readonly List<string> _commits = [];
    private readonly HashSet<string> _forgotten = new(StringComparer.Ordinal);

    public string Root { get; } = root;

    public void Publish() => sourceControl.Update("hello-scm", new SourceControlState(
    [
        new SourceControlGroup("changes", "Changes", [.. Directory.EnumerateFiles(Root).Where(f => !_forgotten.Contains(f)).Order(StringComparer.Ordinal).Select(f => new SourceControlResource(f, "M"))]),
    ])
    {
        InputPlaceholder = "Message",
        AcceptLabel = "Commit",
        Status = _commits.Count == 0 ? "no commits" : $"{_commits.Count} commit(s), last: {_commits[^1]}",
    });

    /// <summary>Leaves a file out of the list until the next commit (the sample's sourceControl/resource command).</summary>
    public void Forget(string path)
    {
        _forgotten.Add(path);
        Publish();
    }

    public Task AcceptAsync(string message, CancellationToken cancellationToken)
    {
        _commits.Add(message);
        _forgotten.Clear();
        Publish();
        return Task.CompletedTask;
    }

    public Task<string?> GetOriginalAsync(string path, CancellationToken cancellationToken) =>
        Task.FromResult<string?>("the original of " + Path.GetFileName(path) + "\n");

    /// <summary>The paths the IDE asked to make writable, one call per line (tests).</summary>
    public List<string> Prepared { get; } = [];

    /// <summary>
    /// A read-only file the user started editing (API 1.6.0): a source control with server workspaces checks it out here.
    /// This one makes the files writable, except ones named <c>*.locked.*</c>, which stay read-only (the IDE says so).
    /// </summary>
    public Task<ReadOnlyEditAnswer> PrepareEditAsync(IReadOnlyList<string> paths, CancellationToken cancellationToken)
    {
        Prepared.Add("edit " + string.Join(',', paths.Select(Path.GetFileName)));
        return Task.FromResult(MakeWritable(paths) ? ReadOnlyEditAnswer.Writable : ReadOnlyEditAnswer.InMemory);
    }

    /// <summary>A read-only file the user is saving (API 1.6.0): a <c>*.locked.*</c> one is saved as another file.</summary>
    public Task<ReadOnlySaveAnswer> PrepareSaveAsync(IReadOnlyList<string> paths, CancellationToken cancellationToken)
    {
        Prepared.Add("save " + string.Join(',', paths.Select(Path.GetFileName)));
        return Task.FromResult(MakeWritable(paths) ? ReadOnlySaveAnswer.Writable : ReadOnlySaveAnswer.SaveAs);
    }

    private static bool MakeWritable(IReadOnlyList<string> paths)
    {
        var all = true;
        foreach (var path in paths)
        {
            if (Path.GetFileName(path).Contains(".locked.", StringComparison.Ordinal))
            {
                all = false;
            }
            else
            {
                new FileInfo(path).IsReadOnly = false;
            }
        }

        return all;
    }
}
