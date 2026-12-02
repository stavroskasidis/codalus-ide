using System.Diagnostics;
using System.Globalization;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using Codalus.Platform;
using Codalus.Platform.Credentials;
using Codalus.Plugins.Protocol;
using Codalus.Shell.Controls;
using Codalus.Shell.Infrastructure;
using Codalus.Shell.ViewModels;
using Codalus.Workbench.Commands;
using Codalus.Workbench.Git;
using Codalus.Workbench.Hosting;
using Codalus.Workbench.Secrets;
using Codalus.Workbench.Settings;
using Codalus.Workbench.StatusBar;
using Codalus.Workbench.Localization;

namespace Codalus.Shell;

/// <summary>
/// Git hosting and the rest of Git depth (M13b, ADR 0031): accounts and sign-in, the open repository's host, pull
/// requests, review comments in editors, CI status, work items and <c>#</c> completion, publishing, the askpass prompt,
/// worktrees, Git LFS, and solutions spanning several repositories.
/// </summary>
public sealed partial class ShellHost : IHostingActions
{
    public const string HostingEnabledSetting = "hosting.enabled";
    public const string HostingStatusSecondsSetting = "hosting.statusRefreshSeconds";
    public const string HostingCiSetting = "hosting.ciStatus";
    public const string HostingReviewCommentsSetting = "hosting.reviewComments";
    public const string HostingResolvedCommentsSetting = "hosting.showResolvedComments";
    private const string CiStatusItem = "codalus.hosting.ci";

    private HostingMatch? _match;
    private HostingProviderInfo? _suggested;

    /// <summary>The self-hosted server the repository's remote is on, for <see cref="_suggested"/>: signing in there sets it (ADR 0087).</summary>
    private string? _suggestedServer;

    /// <summary>The remote the suggestion is for (its organization names Azure DevOps' token page).</summary>
    private string? _suggestedRemote;

    /// <summary>Create a pull request asked to sign in first: once signed in, the form opens (ADR 0088).</summary>
    private bool _pullRequestAfterSignIn;
    private CancellationTokenSource? _hostingCts;
    private string? _hostingKey;
    private string? _hostingFingerprint;
    private DispatcherTimer? _statusTimer;
    private DispatcherTimer? _repositoryTimer;
    private BranchStatusDto? _branchStatus;
    private string? _lfsRoot;
    private bool _lfsUsed;

    /// <summary>When the repository's root <c>.gitattributes</c> was written, as of the last LFS check (null: none).</summary>
    private DateTime? _lfsAttributes;
    private DateTime _locksRead;

    /// <summary>LFS reads started, and the newest one whose result Git Changes shows: an older read never replaces it.</summary>
    private long _lfsReadsStarted;
    private long _lfsReadShown;

    public SecretStorage Secrets { get; private set; } = null!;

    public HostingService Hosting { get; private set; } = null!;

    /// <summary>The askpass server, or null when the <c>codalus</c> executable wasn't found.</summary>
    public AskpassServer? Askpass { get; private set; }

    /// <summary>The current branch's pull request's review threads, by file.</summary>
    public ReviewThreadIndex ReviewThreads { get; } = new();

    public PullRequestsViewModel PullRequests { get; private set; } = null!;

    public WorkItemsViewModel WorkItems { get; private set; } = null!;

    public WorktreesViewModel Worktrees { get; private set; } = null!;

    public AccountsViewModel Accounts { get; } = new();

    /// <summary>The open repository on a host the user is signed in to.</summary>
    public HostingMatch? Match => _match;

    public HostingProviderInfo? Suggested => _suggested;

    public bool HasRepository => Git.Root is not null;

    public string? CurrentBranch => Git.Status?.Branch;

    /// <summary>The CI status of the current branch, as last read.</summary>
    public BranchStatusDto? BranchStatus => _branchStatus;

    public event EventHandler? ReviewThreadsChanged;

    private void InitializeHosting()
    {
        Workbench.Settings.Register(BuiltIns.HostingSettings());
        // A --user-data-dir profile keeps its sign-ins apart from the default profile's.
        var userData = Options.UserDataDir ?? Environment.GetEnvironmentVariable(AppPaths.UserDataDirVariable);
        Secrets = new SecretStorage(CredentialStore.Create(), SecretStorage.ServiceFor(userData));
        Secrets.FellBack += (_, reason) => Ui.Post(() =>
        {
            Workbench.Notifications.Warning(Localizer.Format("msg.hosting.theCredentialStoreCantBeUsed", "The credential store can't be used ({0}) Sign-ins last until Codalus IDE closes.", reason));
            UpdateAccounts();
        });
        Plugins.Secrets = Secrets;
        Hosting = new HostingService(Plugins, Path.Combine(Paths.State, "hosting-accounts.json"), () => Workbench.Settings.GetBoolean(HostingEnabledSetting, true))
        {
            ReadSetting = key => Workbench.Settings.GetString(key, string.Empty),
        };
        Hosting.Changed += (_, _) => Ui.Post(() =>
        {
            UpdateAccounts();

            // Any plugin's state change raises it: look at the host again only when a provider or an account changed.
            var fingerprint = string.Join('|', Hosting.Providers.Select(p => $"{p.Id}:{p.IsRegistered}").Concat(Hosting.Accounts.Select(a => $"{a.ProviderId}@{a.Host}/{a.Name}")));
            if (fingerprint != _hostingFingerprint)
            {
                _hostingFingerprint = fingerprint;
                ScheduleHostingRefresh(force: true);
            }
        });
        Hosting.DeviceCodeReceived += (_, code) => Ui.Post(() => Accounts.Row(code.ProviderId)?.ShowCode(code.UserCode, code.VerificationUriComplete ?? code.VerificationUri));
        Hosting.SignInRequired += (_, ended) => Ui.Post(() =>
        {
            var providerId = ended.ProviderId;
            var label = Hosting.Provider(providerId)?.Label ?? providerId;
            var reason = ended.Reason.Trim();
            reason = reason.EndsWith(" Sign in again.", StringComparison.Ordinal) ? reason[..^" Sign in again.".Length] : reason;
            reason = reason.EndsWith('.') ? reason : reason + ".";
            GitLog.AppendLine($"[hosting] {label} signed you out: {reason}");
            var signIn = Localizer.Get("msg.hosting.signIn", "Sign In");
            var notification = Workbench.Notifications.Warning(Localizer.Format("msg.hosting.yourSessionEnded", "Your {0} session expired or was revoked: {1} Sign in again to see pull requests and checks.", label, reason), signIn);
            _ = notification.Result.ContinueWith(t =>
            {
                if (t.Result == signIn)
                {
                    Ui.Post(() => ((IHostingActions)this).SignIn(providerId)); // the repository's host: Git Changes' panel (ADR 0088)
                }
            }, CancellationToken.None, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default);
        });
        foreach (var window in BuiltIns.HostingToolWindows())
        {
            Workbench.ToolWindows.Register(window);
        }

        PullRequests = new PullRequestsViewModel(this);
        WorkItems = new WorkItemsViewModel(this);
        Worktrees = new WorktreesViewModel(Git, WorktreeActionAsync);
        GitChanges.CompletionSource = CommitCompletionsAsync;
        GitChanges.HostingSignIn = new HostingSignInViewModel(DismissSignInSuggestion, OpenUrl);
        ReviewThreads.Changed += (_, _) => ReviewThreadsChanged?.Invoke(this, EventArgs.Empty);
        Git.StatusChanged += (_, _) => Ui.Post(() =>
        {
            ScheduleHostingRefresh(force: false);
            _ = RefreshLfsAsync();
        });
        Solutions.SolutionChanged += (_, _) => Ui.Post(ScheduleRepositoryDiscovery);
        Solutions.ProjectChanged += (_, _) => Ui.Post(ScheduleRepositoryDiscovery);
        Workbench.Settings.Changed += (_, e) => Ui.Post(() =>
        {
            if (e.Affects("hosting") || e.Affects("github") || e.Affects("gitlab") || e.Affects("azureDevOps"))
            {
                ConfigureStatusTimer();
                UpdateAccounts();
                ScheduleHostingRefresh(force: true);
            }
        });
        InitializeAskpass();
        ConfigureStatusTimer();
        UpdateAccounts();
    }

    private void ConfigureStatusTimer()
    {
        _statusTimer ??= new DispatcherTimer();
        _statusTimer.Stop();
        _statusTimer.Interval = TimeSpan.FromSeconds(Math.Max(15, Workbench.Settings.GetInt32(HostingStatusSecondsSetting, 120)));
        _statusTimer.Tick -= OnStatusTimer;
        _statusTimer.Tick += OnStatusTimer;
        StartTimer(_statusTimer);
    }

    private void OnStatusTimer(object? sender, EventArgs e)
    {
        if (_match is not null)
        {
            _ = RefreshBranchStatusAsync(_hostingCts?.Token ?? CancellationToken.None);
        }
    }

    // ------------------------------------------------------------------ the repository's host

    /// <summary>Works out the host again when the repository, branch or commit changed (or always, with <paramref name="force"/>).</summary>
    private void ScheduleHostingRefresh(bool force)
    {
        var status = Git.Status;
        var key = status is null ? null : $"{status.Root}|{status.Branch}|{status.Head}|{status.Upstream}";
        if (!force && key == _hostingKey)
        {
            return;
        }

        _hostingKey = key;
        _ = RefreshHostingAsync();
    }

    /// <summary>
    /// Finds the provider of the repository's remotes (activating its plugin only when the user is signed in to its
    /// host), then refreshes the Pull Requests and Work Items windows, the CI status and the review comments.
    /// </summary>
    public async Task RefreshHostingAsync()
    {
        _hostingCts?.Cancel();
        var cts = _hostingCts = new CancellationTokenSource();
        var token = cts.Token;
        try
        {
            IReadOnlyList<GitRemote> remotes = Git.Root is null ? [] : await Git.RemotesAsync(token).ConfigureAwait(true);
            var match = await Hosting.MatchAsync(remotes, token).ConfigureAwait(true);
            if (token.IsCancellationRequested)
            {
                return;
            }

            _match = match;
            _suggested = match is null && Hosting.SuggestFor(remotes) is { } suggested && Hosting.AccountFor(suggested.Id) is null ? suggested : null;
            var server = match is null && _suggested is null ? Hosting.SuggestServerFor(remotes) : null;
            _suggested ??= server?.Provider;
            _suggestedServer = server?.ServerUrl;
            _suggestedRemote = HostingService.Ordered(remotes) is [var first, ..] ? first.FetchUrl : null;
            UpdateAccounts();
            UpdateSignInPanel();
            if (match is not null && _pullRequestAfterSignIn)
            {
                _pullRequestAfterSignIn = false;
                _ = CreatePullRequestAsync();
            }

            Workbench.Context.Set("hostingRepository", match is not null);
            Workbench.Context.Set("hostingProvider", match?.Provider.Id);
            await PullRequests.ReloadAsync().ConfigureAwait(true);
            if (Layout.IsVisible(WorkItemsViewModel.ToolWindowId))
            {
                await WorkItems.ReloadAsync().ConfigureAwait(true);
            }

            await RefreshBranchStatusAsync(token).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex) when (ex is HostingRequestException or HostingSignInRequiredException or GitException or InvalidOperationException)
        {
            GitLog.AppendLine("[hosting] " + ex.Message);
        }
    }

    /// <summary>The current branch's CI status, and its open pull request's review threads.</summary>
    public async Task RefreshBranchStatusAsync(CancellationToken cancellationToken)
    {
        if (_match is not { } match || Git.Status is not { Branch: { } branch } status)
        {
            ClearBranchStatus();
            return;
        }

        try
        {
            if (Workbench.Settings.GetBoolean(HostingCiSetting, true) && status.Upstream is not null)
            {
                var ci = await Hosting.BranchStatusAsync(match, branch, status.Head, cancellationToken).ConfigureAwait(true);
                ShowBranchStatus(ci);
            }
            else
            {
                ShowBranchStatus(null);
            }

            var pullRequests = await Hosting.PullRequestsAsync(match, "all", cancellationToken).ConfigureAwait(true);
            var pullRequest = pullRequests.FirstOrDefault(p => p.SourceBranch == branch && p.SourceRepository is null) ?? pullRequests.FirstOrDefault(p => p.SourceBranch == branch);
            GitChanges.PullRequestText = pullRequest is null ? null : $"{pullRequest.Reference} {pullRequest.Title}";
            if (pullRequest is not null && Workbench.Settings.GetBoolean(HostingReviewCommentsSetting, true))
            {
                var details = await Hosting.PullRequestAsync(match, pullRequest.Number, cancellationToken).ConfigureAwait(true);
                ReviewThreads.Set(Git.Root, details, Workbench.Settings.GetBoolean(HostingResolvedCommentsSetting, false));
            }
            else
            {
                ReviewThreads.Set(null, null);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex) when (ex is HostingRequestException or HostingSignInRequiredException)
        {
            GitLog.AppendLine("[hosting] " + ex.Message);
        }
    }

    private void ClearBranchStatus()
    {
        ShowBranchStatus(null);
        GitChanges.PullRequestText = null;
        ReviewThreads.Set(null, null);
    }

    private void ShowBranchStatus(BranchStatusDto? status)
    {
        _branchStatus = status;
        if (status is null or { State: "none" })
        {
            Workbench.StatusBar.Remove(CiStatusItem);
            GitChanges.SetCi(null, string.Empty, null);
            return;
        }

        var failed = status.Checks.Count(c => c.State == "failure");
        var pending = status.Checks.Count(c => c.State == "pending");
        var (icon, text) = status.State switch
        {
            "success" => ("test-passed", Localizer.Get("msg.hosting.checksPassed", "Checks passed")),
            "failure" => ("test-failed", failed == 1
                ? Localizer.Format("msg.hosting.oneCheckFailed", "{0} check failed", failed.ToString(CultureInfo.InvariantCulture))
                : Localizer.Format("msg.hosting.checksFailed", "{0} checks failed", failed.ToString(CultureInfo.InvariantCulture))),
            _ => ("test-running", pending == 1
                ? Localizer.Format("msg.hosting.oneCheckRunning", "{0} check running", pending.ToString(CultureInfo.InvariantCulture))
                : Localizer.Format("msg.hosting.checksRunning", "{0} checks running", pending.ToString(CultureInfo.InvariantCulture))),
        };
        var tooltip = string.Join('\n', status.Checks.Select(c => $"{c.State,-9} {c.Name}{(c.Description is { Length: > 0 } d ? " — " + d : string.Empty)}"));
        Workbench.StatusBar.Set(new StatusBarItem(CiStatusItem, $"$({icon}) {text}", StatusBarAlignment.Right, 949, ContributionSource.Shell.Id)
        {
            Command = "hosting.showChecks",
            Tooltip = tooltip.Length > 0 ? tooltip : text,
            AccessibleName = Localizer.Format("msg.hosting.ciAccessible", "CI: {0}", text),
        });
        GitChanges.SetCi(status.State, text, tooltip);
    }

    /// <summary>The checks of the current branch; picking one opens it.</summary>
    public async Task ShowChecksAsync()
    {
        if (_branchStatus is not { Checks.Length: > 0 } status)
        {
            StatusBar.ShowMessage(Localizer.Get("msg.hosting.noChecksForThisBranch", "No checks for this branch."), TimeSpan.FromSeconds(4));
            return;
        }

        var items = status.Checks.Select(c => new QuickPickItem(c.Name) { Detail = c.Description is { Length: > 0 } d ? $"{c.State} · {d}" : c.State, Tag = c.Url }).ToList();
        if (status.Url is { } all)
        {
            items.Add(new QuickPickItem(Localizer.Get("msg.hosting.openAllChecksInTheBrowser", "Open All Checks in the Browser")) { Tag = all });
        }

        var placeholder = Git.Status?.Branch is { } checksBranch
            ? Localizer.Format("msg.hosting.checksOf", "Checks of {0}", checksBranch)
            : Localizer.Get("msg.hosting.checksOfTheBranch", "Checks of the branch");
        if (await Palette.ShowAsync(items, placeholder).ConfigureAwait(true) is { Tag: string url })
        {
            OpenUrl(url);
        }
    }

    // ------------------------------------------------------------------ accounts

    /// <summary>
    /// Opens the Accounts page; with <paramref name="provider"/>, starts its device sign-in, or, when the repository's
    /// remote is on a self-hosted server the provider isn't set up for, shows that server on its row instead: signing in
    /// there sets it (ADR 0087).
    /// </summary>
    public AccountsDocument ShowAccounts(string? provider = null)
    {
        UpdateAccounts();
        _ = RefreshAuthenticationSessionsAsync();
        var document = Layout.FindDocument<AccountsDocument>(AccountsDocument.DocumentId) ?? new AccountsDocument(Accounts);
        Layout.OpenDocument(document, focus: true);
        if (provider is not null && Accounts.Row(provider) is { CanSignInWithCode: true, PendingServer: null } row)
        {
            _ = SignInAsync(row, null);
        }

        return document;
    }

    private void UpdateAccounts()
    {
        Accounts.StoreText = Secrets.IsPersistent
            ? Localizer.Format("msg.hosting.tokensKeptInStore", "Tokens are kept in {0}, never in a file.", Secrets.StoreName)
            : Localizer.Get("msg.hosting.tokensKeptInMemory", "Tokens are kept in memory only, so a sign-in lasts until Codalus IDE closes.");
        Accounts.IsEnabled = Hosting.IsEnabled;
        var providers = Hosting.Providers;
        foreach (var stale in Accounts.Providers.Where(r => providers.All(p => p.Id != r.Id)).ToList())
        {
            Accounts.Providers.Remove(stale);
        }

        foreach (var provider in providers)
        {
            if (Accounts.Row(provider.Id) is not { } row)
            {
                row = new AccountProviderRow(provider.Id, provider.Label, SignInAsync, SignOutAsync, CancelSignIn, CopyCodeAndOpen, target => SignInAsync(target, null, integrated: true));
                Accounts.Providers.Add(row);
            }

            var pending = _suggested?.Id == provider.Id ? _suggestedServer : null;
            row.PendingServer = pending;
            row.ServerSetting = provider.ServerSetting;
            row.TokenHint = TokenHint(provider.Id);
            row.ServerHint = pending is null
                ? ServerHint(provider.Id)
                : Localizer.Format("accounts.serverFromRemote", "Server: {0}, where this repository's remote is. Signing in sets {1} to it.", pending, provider.ServerSetting);
            row.IntegratedSignIn = provider.IntegratedSignIn && (provider.IsSelfHosted || pending is not null);
            row.DeviceSignIn = HasDeviceSignIn(provider);
            var account = Hosting.AccountFor(provider.Id);
            row.SetAccount(account?.Name, account?.Host);
        }
    }

    private string? ServerHint(string providerId) => providerId switch
    {
        "github" => Localizer.Format("msg.hosting.githubServerHint", "Server: {0} (the setting github.serverUrl). A token needs the repo, read:org and workflow scopes.", Workbench.Settings.GetString("github.serverUrl", "https://github.com")),
        "gitlab" => Localizer.Format("msg.hosting.gitlabServerHint", "Server: {0} (the setting gitlab.serverUrl). A token needs the api scope.", Workbench.Settings.GetString("gitlab.serverUrl", "https://gitlab.com")),
        "azure-devops" => Localizer.Format("msg.hosting.azureDevOpsServerHint", "Server: {0} (the setting azureDevOps.serverUrl). A token needs Code, Build and Work Items access.", Workbench.Settings.GetString("azureDevOps.serverUrl", "https://dev.azure.com")),
        _ => null,
    };

    private Task SignInAsync(AccountProviderRow row, string? token) => SignInAsync(row, token, integrated: false);

    /// <summary>Signs in with a device code, a token, or the operating system's account, on the row's pending server if it has one.</summary>
    /// <summary>
    /// Whether the provider's device sign-in is set up: its section's <c>oauthClientId</c> (<c>github.oauthClientId</c>) is
    /// set. On a self-hosted server, the setting's default (the public host's app, github.com's) doesn't count: that server
    /// needs an app of its own. A provider without <c>serverSetting</c> keeps its sign-in.
    /// </summary>
    private bool HasDeviceSignIn(HostingProviderInfo provider)
    {
        if (provider.ServerSetting is not { } serverSetting)
        {
            return true;
        }

        var key = serverSetting[..(serverSetting.LastIndexOf('.') + 1)] + "oauthClientId";
        var clientId = Workbench.Settings.GetString(key, string.Empty).Trim();
        var builtIn = Workbench.Settings.Find(key)?.Default is { ValueKind: System.Text.Json.JsonValueKind.String } value ? value.GetString() : null;
        return clientId.Length > 0 && !(provider.IsSelfHosted && clientId == builtIn);
    }

    /// <summary>The scopes a personal access token needs, as the panel in Git Changes says them.</summary>
    private static string? TokenHint(string providerId) => providerId switch
    {
        "github" => Localizer.Get("gitChanges.githubTokenScopes", "The token needs the repo, read:org and workflow scopes."),
        "gitlab" => Localizer.Get("gitChanges.gitlabTokenScopes", "The token needs the api scope."),
        "azure-devops" => Localizer.Get("gitChanges.azureDevOpsTokenScopes", "The token needs Code (read and write), Build (read) and Work Items (read)."),
        _ => null,
    };

    private async Task SignInAsync(AccountProviderRow row, string? token, bool integrated)
    {
        if (row.IsSigningIn)
        {
            return;
        }

        if (token is not null && token.Trim().Length == 0)
        {
            row.Error = Localizer.Get("msg.hosting.pasteATokenFirst", "Paste a personal access token first.");
            return;
        }

        row.Error = null;
        row.IsSigningIn = true;
        using var cts = new CancellationTokenSource();
        row.SignInCancellation = cts;
        try
        {
            if (row is { PendingServer: { } server, ServerSetting: { } setting })
            {
                // The provider reads its server from the setting; the plugin host hears of it before the sign-in request.
                await Workbench.Settings.SetAsync(setting, server, SettingScope.User, cts.Token).ConfigureAwait(true);
            }

            var account = await Hosting.SignInAsync(row.Id, token, cts.Token, integrated).ConfigureAwait(true);
            row.Token = string.Empty;
            StatusBar.ShowMessage(Localizer.Format("msg.hosting.signedInToAs", "Signed in to {0} as {1}.", row.Label, account.Name), TimeSpan.FromSeconds(5));
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex) when (ex is HostingRequestException or HostingSignInRequiredException)
        {
            row.Error = ex.Message;
        }
        finally
        {
            row.SignInCancellation = null;
            row.IsSigningIn = false;
            UpdateAccounts();
        }

        await RefreshHostingAsync().ConfigureAwait(true);
    }

    private async Task SignOutAsync(AccountProviderRow row)
    {
        try
        {
            await Hosting.SignOutAsync(row.Id, CancellationToken.None).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is HostingRequestException or HostingSignInRequiredException)
        {
            row.Error = ex.Message;
        }

        UpdateAccounts();
        await RefreshHostingAsync().ConfigureAwait(true);
    }

    private static void CancelSignIn(AccountProviderRow row) => row.SignInCancellation?.Cancel();

    private void CopyCodeAndOpen(AccountProviderRow row)
    {
        if (row.UserCode is { } code && Window?.Clipboard is { } clipboard)
        {
            _ = Codalus.Shell.Infrastructure.SafeClipboard.TrySetTextAsync(clipboard, code);
        }

        if (row.VerificationUri is { } uri)
        {
            OpenUrl(uri);
        }
    }

    // ------------------------------------------------------------------ IHostingActions

    public Task<IReadOnlyList<PullRequestDto>> PullRequestsAsync(string filter, CancellationToken cancellationToken) =>
        Hosting.PullRequestsAsync(_match ?? throw new HostingRequestException("Not on a signed-in host."), filter, cancellationToken);

    public Task<PullRequestDetailsDto> PullRequestAsync(string number, CancellationToken cancellationToken) =>
        Hosting.PullRequestAsync(_match ?? throw new HostingRequestException("Not on a signed-in host."), number, cancellationToken);

    public Task<IReadOnlyList<WorkItemDto>> WorkItemsAsync(bool assignedToMe, string? text, CancellationToken cancellationToken) =>
        Hosting.WorkItemsAsync(_match ?? throw new HostingRequestException("Not on a signed-in host."), assignedToMe, text, 50, cancellationToken);

    /// <summary>Fetches a pull request's branch and switches to it.</summary>
    public Task CheckOutAsync(PullRequestDto pullRequest) => GitActionAsync(async () =>
    {
        if (_match is not { } match)
        {
            return;
        }

        try
        {
            var checkout = await Hosting.CheckoutAsync(match, pullRequest, CancellationToken.None).ConfigureAwait(true);
            await Git.FetchAndSwitchAsync(checkout.Remote, checkout.SourceRef, checkout.LocalBranch, checkout.Track).ConfigureAwait(true);
            StatusBar.ShowMessage(Localizer.Format("msg.hosting.checkedOutOn", "Checked out {0} on {1}.", pullRequest.Reference, checkout.LocalBranch), TimeSpan.FromSeconds(5));
        }
        catch (Exception ex) when (ex is HostingRequestException or HostingSignInRequiredException)
        {
            ReportGitError(ex);
        }

        await RefreshHostingAsync().ConfigureAwait(true);
    }, Localizer.Format("msg.hosting.checkingOut", "Checking out {0}…", pullRequest.Reference));

    void IHostingActions.CreatePullRequest() => _ = CreatePullRequestAsync();

    void IHostingActions.SignIn(string? providerId)
    {
        if (providerId is null || providerId != _suggested?.Id || !GuideSignIn(pullRequest: false))
        {
            ShowAccounts(providerId);
        }
    }

    // ------------------------------------------------------------------ the sign-in panel in Git Changes (ADR 0088)

    /// <summary>
    /// Git Changes' sign-in panel follows the repository's host: shown while the user isn't signed in to the provider its
    /// remote is on (suggested until dismissed for the repository), hidden once signed in or with hosting turned off.
    /// </summary>
    private void UpdateSignInPanel()
    {
        if (GitChanges.HostingSignIn is not { } panel)
        {
            return;
        }

        if (_match is not null || _suggested is not { } provider || !Hosting.IsEnabled || Git.Root is not { } root || Accounts.Row(provider.Id) is not { } row)
        {
            panel.Row = null;
            panel.IsExpanded = false;
            if (_match is null)
            {
                _pullRequestAfterSignIn = false; // nothing to sign in to any more (signed in, the form opens instead)
            }

            return;
        }

        var configured = provider.ServerSetting is { } setting ? Workbench.Settings.GetString(setting, string.Empty).Trim().TrimEnd('/') : string.Empty;
        var server = _suggestedServer ?? (configured.Length > 0 ? configured : null);
        panel.Server = server is not null ? ServerText(server) : provider.Hosts is [var host, ..] ? host : provider.Label;
        panel.TokenUrl = server is null ? null : HostingService.TokenPageUrl(provider.Id, server, _suggestedRemote);
        panel.IsSuggested = !Hosting.IsSignInSuggestionDismissed(root);
        panel.Row = row;
    }

    /// <summary>A server URL as the panel shows it: its host and path (<c>tfs.contoso.com/tfs</c>).</summary>
    private static string ServerText(string serverUrl) =>
        Uri.TryCreate(serverUrl, UriKind.Absolute, out var uri) ? (uri.Authority + uri.AbsolutePath).TrimEnd('/') : serverUrl;

    /// <summary>
    /// Opens Git Changes' sign-in panel for the repository's host (false when there is none: an unknown host, no remote);
    /// with <paramref name="pullRequest"/>, the pull request form opens once the user is signed in.
    /// </summary>
    private bool GuideSignIn(bool pullRequest)
    {
        UpdateSignInPanel();
        if (GitChanges.HostingSignIn is not { Row: not null } panel)
        {
            return false;
        }

        _pullRequestAfterSignIn = pullRequest;
        panel.IsExpanded = true;
        Layout.ShowToolWindow(GitChangesViewModel.ToolWindowId, focus: true);
        return true;
    }

    private void DismissSignInSuggestion()
    {
        _pullRequestAfterSignIn = false;
        if (Git.Root is { } root)
        {
            Hosting.DismissSignInSuggestion(root);
        }
    }

    public void OpenUrl(string url)
    {
        if (Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https")
        {
            OpenExternalUrl(uri);
        }
    }

    Task IHostingActions.OpenFileAsync(string relativePath, int line) =>
        Git.Root is { } root
            ? OpenFileAsync(Path.Combine(root, relativePath.Replace('/', Path.DirectorySeparatorChar)), preview: false, new LanguageServices.Protocol.Position(Math.Max(0, line - 1), 0))
            : Task.CompletedTask;

    void IHostingActions.Mention(string reference)
    {
        var message = GitChanges.Message;
        GitChanges.Message = message.Length == 0 ? reference + " " : message.TrimEnd() + " " + reference;
        Layout.ShowToolWindow(GitChangesViewModel.ToolWindowId, focus: true);
    }

    private PullRequestsViewModel OpenPullRequests()
    {
        _ = PullRequests.ReloadAsync();
        return PullRequests;
    }

    private WorkItemsViewModel OpenWorkItems()
    {
        _ = WorkItems.ReloadAsync();
        return WorkItems;
    }

    private WorktreesViewModel OpenWorktrees()
    {
        _ = Worktrees.ReloadAsync();
        return Worktrees;
    }

    // ------------------------------------------------------------------ creating a pull request

    /// <summary>Create Pull Request for the current branch (a document).</summary>
    public async Task<CreatePullRequestDocument?> CreatePullRequestAsync()
    {
        if (_match is not { } match)
        {
            if (GuideSignIn(pullRequest: true))
            {
                // The repository's host is known: sign in to it in Git Changes, then the form opens.
            }
            else if (!GitChanges.HasRemote)
            {
                StatusBar.ShowMessage(Localizer.Get("msg.hosting.publishTheRepositoryFirst", "This repository has no remote: publish it to a Git host first."), TimeSpan.FromSeconds(5));
            }
            else
            {
                // A remote on a host no provider knows: the Accounts page says which servers each one uses.
                StatusBar.ShowMessage(Localizer.Get("msg.hosting.thisRepositoryIsntOnAHost", "This repository isn't on a host you're signed in to."), TimeSpan.FromSeconds(5));
                ShowAccounts();
            }

            return null;
        }

        if (Git.Status is not { Branch: { } branch })
        {
            StatusBar.ShowMessage(Localizer.Get("msg.hosting.switchToABranchFirst", "Switch to a branch first."), TimeSpan.FromSeconds(4));
            return null;
        }

        string? defaultBranch = null;
        try
        {
            defaultBranch = (await Hosting.RepositoryInfoAsync(match, CancellationToken.None).ConfigureAwait(true)).DefaultBranch;
        }
        catch (Exception ex) when (ex is HostingRequestException or HostingSignInRequiredException)
        {
            GitLog.AppendLine("[hosting] " + ex.Message);
        }

        var remote = match.Repository.Remote ?? "origin";
        var targets = (await Git.BranchesAsync().ConfigureAwait(true))
            .Where(b => b.IsRemote && b.Name.StartsWith(remote + "/", StringComparison.Ordinal))
            .Select(b => b.Name[(remote.Length + 1)..])
            .Where(name => name != branch)
            .Prepend(defaultBranch)
            .OfType<string>()
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (targets.Count == 0)
        {
            targets.Add("main");
        }

        if (Layout.FindDocument<CreatePullRequestDocument>(CreatePullRequestDocument.DocumentId) is { } old)
        {
            Layout.CloseDocument(old);
        }

        var viewModel = new CreatePullRequestViewModel(match.Provider.Label, $"{match.Repository.Owner}/{match.Repository.Name}", branch, targets, defaultBranch, CreatePullRequestAsync)
        {
            WriteWithAi = form => WritePullRequestWithAiAsync(form, remote),
        };
        var document = new CreatePullRequestDocument(viewModel);
        Layout.OpenDocument(document, focus: true);
        return document;
    }

    private async Task CreatePullRequestAsync(CreatePullRequestViewModel form)
    {
        if (_match is not { } match)
        {
            form.Error = Localizer.Get("msg.hosting.signInToTheHostFirst", "Sign in to the repository's host first.");
            return;
        }

        var remote = match.Repository.Remote ?? "origin";
        try
        {
            // The branch must be on the host first.
            if (!await Git.IsBranchPublishedAsync(remote, form.SourceBranch).ConfigureAwait(true) || Git.Status is { Ahead: > 0 })
            {
                if (Git.Status?.Upstream is null)
                {
                    await Git.PublishBranchAsync(remote, form.SourceBranch).ConfigureAwait(true);
                }
                else
                {
                    await Git.PushAsync().ConfigureAwait(true);
                }
            }

            var created = await Hosting.CreatePullRequestAsync(match, form.Title.Trim(), form.Description, form.SourceBranch, form.Target!, form.IsDraft, CancellationToken.None).ConfigureAwait(true);
            form.Created = Localizer.Format("msg.hosting.created", "Created {0}: {1}", created.Reference, created.Title);
            var openInBrowser = Localizer.Get("msg.hosting.openInBrowser", "Open in Browser");
            var notification = Workbench.Notifications.Info(Localizer.Format("msg.hosting.createdPullRequest", "Created pull request {0}: {1}", created.Reference, created.Title), openInBrowser);
            _ = notification.Result.ContinueWith(t =>
            {
                if (t.Result == openInBrowser)
                {
                    Ui.Post(() => OpenUrl(created.WebUrl));
                }
            }, CancellationToken.None, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default);
            await RefreshHostingAsync().ConfigureAwait(true);
            Layout.ShowToolWindow(PullRequestsViewModel.ToolWindowId, focus: false);
        }
        catch (Exception ex) when (ex is GitException or HostingRequestException or HostingSignInRequiredException or InvalidOperationException)
        {
            form.Error = ex.Message;
        }
    }

    // ------------------------------------------------------------------ # completion

    private async Task<IReadOnlyList<CommitCompletion>> CommitCompletionsAsync(string query, CancellationToken cancellationToken)
    {
        if (_match is not { } match)
        {
            return [];
        }

        var items = await Hosting.WorkItemsAsync(match, assignedToMe: false, query.Length == 0 ? null : query, 20, cancellationToken).ConfigureAwait(true);
        return [.. items.Select(i => new CommitCompletion(i.Reference, i.Title, i.Type))];
    }

    // ------------------------------------------------------------------ review comments

    public IReadOnlyList<EditorReviewThread> ReviewThreadsFor(string path) => ReviewThreads.For(path);

    /// <summary>The threads at a line, in a flyout: who said what, with links to the host.</summary>
    public void ShowReviewThreads(IReadOnlyList<EditorReviewThread> threads, Control anchor)
    {
        if (threads.Count == 0)
        {
            return;
        }

        var panel = new StackPanel { Spacing = 8, Margin = new Avalonia.Thickness(4), MaxWidth = 520 };
        panel.Children.Add(new TextBlock { Text = $"{threads[0].PullRequestReference} {threads[0].PullRequestTitle}", FontWeight = Avalonia.Media.FontWeight.SemiBold, TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        foreach (var thread in threads)
        {
            foreach (var comment in thread.Comments)
            {
                var item = new StackPanel { Spacing = 2 };
                item.Children.Add(new TextBlock { Text = $"{comment.Author} · {comment.CreatedAt.ToLocalTime().ToString("g", CultureInfo.CurrentCulture)}", FontWeight = Avalonia.Media.FontWeight.SemiBold });
                item.Children.Add(MarkdownRenderer.Render(comment.Body, OpenUrl));
                panel.Children.Add(item);
            }

            var links = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            if (thread.Thread.Url is { } url)
            {
                var open = new Button { Content = Localizer.Get("msg.hosting.openInBrowser", "Open in Browser"), Classes = { "link" } };
                open.Click += (_, _) => OpenUrl(url);
                links.Children.Add(open);
            }

            var show = new Button { Content = Localizer.Get("msg.hosting.showInPullRequests", "Show in Pull Requests"), Classes = { "link" } };
            show.Click += (_, _) => Layout.ShowToolWindow(PullRequestsViewModel.ToolWindowId, focus: true);
            links.Children.Add(show);
            panel.Children.Add(links);
        }

        var flyout = new Flyout { Content = new ScrollViewer { Content = panel, MaxHeight = 420 }, Placement = PlacementMode.Pointer };
        flyout.ShowAt(anchor, showAtPointer: true);
    }

    // ------------------------------------------------------------------ publishing

    /// <summary>
    /// Publishes the repository (creating it first when the solution has none): the provider creates a repository, the
    /// shell adds it as a remote and pushes the branch.
    /// </summary>
    public async Task PublishAsync()
    {
        var providers = Hosting.Providers;
        if (providers.Count == 0)
        {
            StatusBar.ShowMessage(Localizer.Get("msg.hosting.noHostingPluginIsInstalled", "No hosting plugin is installed."), TimeSpan.FromSeconds(5));
            return;
        }

        var picked = await Palette.ShowAsync(
            [.. providers.Select(p => new QuickPickItem(p.Label)
            {
                Tag = p,
                Detail = Hosting.AccountFor(p.Id) is { } account ? Localizer.Format("msg.hosting.signedInAs", "signed in as {0}", account.Name) : Localizer.Get("msg.hosting.signInFirst", "sign in first"),
            })],
            Localizer.Get("msg.hosting.publishTheRepositoryTo", "Publish the repository to")).ConfigureAwait(true);
        if (picked?.Tag is not HostingProviderInfo provider)
        {
            return;
        }

        if (Hosting.AccountFor(provider.Id) is null)
        {
            ShowAccounts(provider.Id);
            StatusBar.ShowMessage(Localizer.Format("msg.hosting.signInToThenPublishAgain", "Sign in to {0}, then publish again.", provider.Label), TimeSpan.FromSeconds(6));
            return;
        }

        if (!await EnsureRepositoryWithCommitAsync().ConfigureAwait(true))
        {
            return;
        }

        try
        {
            var owners = await Hosting.OwnersAsync(provider.Id, CancellationToken.None).ConfigureAwait(true);
            if (await Palette.ShowAsync([.. owners.Select(o => new QuickPickItem(o.Name) { Tag = o, Detail = o.Kind })], Localizer.Format("msg.hosting.ownerOfTheNewRepository", "Owner of the new {0} repository", provider.Label)).ConfigureAwait(true) is not { Tag: HostingOwnerDto owner })
            {
                return;
            }

            var suggestedName = Path.GetFileName(Git.Root!.TrimEnd(Path.DirectorySeparatorChar));
            var next = Localizer.Get("msg.hosting.next", "Next");
            var cancel = Localizer.Get("msg.hosting.cancel", "Cancel");
            var name = await Dialogs.ShowAsync(new DialogRequest(
                Localizer.Get("msg.hosting.publishRepository", "Publish Repository"),
                Localizer.Format("msg.hosting.theNewRepositorysNameOn", "The new repository's name on {0}:", provider.Label),
                [next, cancel])
            {
                Input = suggestedName,
                Validate = n => string.IsNullOrWhiteSpace(n) ? Localizer.Get("msg.hosting.enterAName", "Enter a name.") : n.Any(c => char.IsWhiteSpace(c) || c is '/' or '\\' or ':') ? Localizer.Get("msg.hosting.noSpacesOrSlashes", "No spaces or slashes.") : null,
            }).ConfigureAwait(true);
            if (name.Button != next || name.Input is not { } repositoryName)
            {
                return;
            }

            var visibility = await Palette.ShowAsync(
                [
                    new(Localizer.Get("msg.hosting.private", "Private")) { Tag = true, Detail = Localizer.Get("msg.hosting.onlyPeopleYouAdd", "only people you add") },
                    new(Localizer.Get("msg.hosting.public", "Public")) { Tag = false, Detail = Localizer.Get("msg.hosting.anyone", "anyone") },
                ],
                Localizer.Get("msg.hosting.visibility", "Visibility")).ConfigureAwait(true);
            if (visibility?.Tag is not bool isPrivate)
            {
                return;
            }

            var publish = Localizer.Get("msg.hosting.publish", "Publish");
            var description = await Dialogs.ShowAsync(new DialogRequest(
                Localizer.Get("msg.hosting.publishRepository", "Publish Repository"),
                Localizer.Get("msg.hosting.aDescriptionOptional", "A description (optional):"),
                [publish, cancel]) { Input = string.Empty }).ConfigureAwait(true);
            if (description.Button != publish)
            {
                return;
            }

            StatusBar.ShowMessage(Localizer.Format("msg.hosting.publishingTo", "Publishing to {0}…", provider.Label));
            var published = await Hosting.PublishAsync(provider.Id, owner.Id, repositoryName.Trim(), description.Input is { Length: > 0 } d ? d.Trim() : null, isPrivate, CancellationToken.None).ConfigureAwait(true);
            var remote = await Git.FreeRemoteNameAsync("origin", provider.Id).ConfigureAwait(true);
            await Git.AddRemoteAsync(remote, published.CloneUrl).ConfigureAwait(true);
            await Git.PublishBranchAsync(remote, Git.Status?.Branch ?? "main").ConfigureAwait(true);
            var openInBrowser = Localizer.Get("msg.hosting.openInBrowser", "Open in Browser");
            var notification = Workbench.Notifications.Info(Localizer.Format("msg.hosting.publishedToTheRemote", "Published to {0} (the remote '{1}').", published.WebUrl, remote), openInBrowser);
            _ = notification.Result.ContinueWith(t =>
            {
                if (t.Result == openInBrowser)
                {
                    Ui.Post(() => OpenUrl(published.WebUrl));
                }
            }, CancellationToken.None, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default);
            await RefreshHostingAsync().ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is GitException or HostingRequestException or HostingSignInRequiredException or InvalidOperationException)
        {
            ReportGitError(ex);
        }
        finally
        {
            StatusBar.ClearMessage();
        }
    }

    /// <summary>A repository with a commit to push: creates one for the solution (with a first commit) when needed.</summary>
    private async Task<bool> EnsureRepositoryWithCommitAsync()
    {
        try
        {
            if (Git.Root is null)
            {
                if (Solutions.Solution is not { } solution)
                {
                    StatusBar.ShowMessage(Localizer.Get("msg.hosting.openASolutionFirst", "Open a solution first."), TimeSpan.FromSeconds(4));
                    return false;
                }

                if (!await Dialogs.ConfirmAsync(Localizer.Get("msg.hosting.publishRepository", "Publish Repository"), Localizer.Get("msg.hosting.theSolutionIsntInAGit", "The solution isn't in a git repository. Create one with a first commit of its files, then publish it?"), Localizer.Get("msg.hosting.createAndPublish", "Create and Publish")).ConfigureAwait(true))
                {
                    return false;
                }

                var folder = solution.Directory; // the folder itself in folder mode
                await Git.InitAsync(folder, CancellationToken.None).ConfigureAwait(true);
                await OpenRepositoryAsync(folder).ConfigureAwait(true);
            }

            if (Git.Status is { Head: null })
            {
                await Git.StageAsync([Git.Root!]).ConfigureAwait(true);
                await Git.CommitAsync("Initial commit", amend: false, all: false).ConfigureAwait(true);
            }

            return Git.Root is not null;
        }
        catch (GitException ex)
        {
            ReportGitError(ex);
            return false;
        }
    }

    // ------------------------------------------------------------------ askpass

    private void InitializeAskpass()
    {
        if (AskpassProgram() is not { } program)
        {
            Workbench.Log.AppendLine("[askpass] The codalus executable wasn't found: git asks only the credential helpers.");
            return;
        }

        Askpass = new AskpassServer(program, AnswerAskpassAsync);
        Git.AskpassEnvironment = Askpass.Environment;
    }

    /// <summary>The <c>codalus</c> executable git and ssh run as askpass: this process, or the one next to the shell's files.</summary>
    internal static string? AskpassProgram()
    {
        var name = OperatingSystem.IsWindows() ? "codalus.exe" : "codalus";
        if (Environment.ProcessPath is { } process && string.Equals(Path.GetFileName(process), name, StringComparison.OrdinalIgnoreCase))
        {
            return process;
        }

        var next = Path.Combine(AppContext.BaseDirectory, name);
        return File.Exists(next) ? next : null;
    }

    /// <summary>Asks the user what git or ssh asked (masked for passwords and passphrases); null cancels. Nothing is kept.</summary>
    private Task<string?> AnswerAskpassAsync(AskpassPrompt prompt, CancellationToken cancellationToken) =>
        Dispatcher.UIThread.InvokeAsync(async () =>
        {
            Window?.BringToFront();
            GitLog.AppendLine("[askpass] " + prompt.Text.Trim().ReplaceLineEndings(" "));
            var yes = Localizer.Get("msg.hosting.yes", "Yes");
            var no = Localizer.Get("msg.hosting.no", "No");
            var ok = Localizer.Get("msg.hosting.ok", "OK");
            var request = prompt.IsConfirmation
                ? new DialogRequest(prompt.Title, prompt.Text.Trim(), [yes, no]) { DefaultButton = no }
                : new DialogRequest(prompt.Title, Localizer.Format("msg.hosting.passedToGitOnceNotStored", "{0}\n\nThis is passed to git once and not stored; a credential helper (such as Git Credential Manager) may store it.", prompt.Text.Trim()), [ok, Localizer.Get("msg.hosting.cancel", "Cancel")])
                {
                    Input = string.Empty,
                    IsPassword = prompt.IsSecret,
                };
            var answer = await Dialogs.ShowAsync(request).ConfigureAwait(true);
            return prompt.IsConfirmation
                ? answer.Button == yes ? "yes" : null
                : answer.Button == ok ? answer.Input ?? string.Empty : null;
        });

    // ------------------------------------------------------------------ worktrees

    private async Task WorktreeActionAsync(string action, WorktreeRow? row)
    {
        if (Git.Root is null)
        {
            return;
        }

        try
        {
            switch (action)
            {
                case "add":
                    await AddWorktreeAsync().ConfigureAwait(true);
                    break;
                case "open" when row is not null:
                    await OpenFolderAsync(row.Worktree.Path).ConfigureAwait(true);
                    break;
                case "openNewWindow" when row is not null:
                    StartNewWindow(row.Worktree.Path);
                    break;
                case "remove" when row is not null:
                    await RemoveWorktreeAsync(row).ConfigureAwait(true);
                    break;
                case "lock" when row is not null:
                    var lockButton = Localizer.Get("msg.hosting.lock", "Lock");
                    var reason = await Dialogs.ShowAsync(new DialogRequest(
                        Localizer.Get("msg.hosting.lockWorktree", "Lock Worktree"),
                        Localizer.Format("msg.hosting.whyIsLocked", "Why {0} is locked (optional): git won't prune or remove it.", row.Name),
                        [lockButton, Localizer.Get("msg.hosting.cancel", "Cancel")]) { Input = string.Empty }).ConfigureAwait(true);
                    if (reason.Button == lockButton)
                    {
                        await Git.LockWorktreeAsync(row.Worktree.Path, reason.Input?.Trim()).ConfigureAwait(true);
                    }

                    break;
                case "unlock" when row is not null:
                    await Git.UnlockWorktreeAsync(row.Worktree.Path).ConfigureAwait(true);
                    break;
                case "prune":
                    await Git.PruneWorktreesAsync().ConfigureAwait(true);
                    break;
            }
        }
        catch (Exception ex) when (ex is GitException or IOException or InvalidOperationException)
        {
            ReportGitError(ex);
        }
    }

    /// <summary>Adds a worktree for a new branch or an existing one, next to the repository's folder.</summary>
    public async Task AddWorktreeAsync()
    {
        var root = Git.Root!;
        var worktrees = await Git.WorktreesAsync().ConfigureAwait(true);
        var checkedOut = worktrees.Select(w => w.Branch).OfType<string>().ToHashSet(StringComparer.Ordinal);
        var items = new List<QuickPickItem> { new(Localizer.Get("msg.hosting.newBranchItem", "+ New Branch…")) { Tag = "new" } };
        items.AddRange((await Git.BranchesAsync().ConfigureAwait(true))
            .Where(b => !b.IsRemote && !checkedOut.Contains(b.Name))
            .Select(b => new QuickPickItem(b.Name) { Tag = b.Name, Detail = Localizer.Get("msg.hosting.branch", "branch") }));
        var picked = await Palette.ShowAsync(items, Localizer.Get("msg.hosting.aWorktreeFor", "A worktree for")).ConfigureAwait(true);
        string? newBranch = null, existing = null;
        switch (picked?.Tag)
        {
            case "new":
                newBranch = await AskNameAsync(Localizer.Get("msg.hosting.addWorktree", "Add Worktree"), Localizer.Format("msg.hosting.aNewBranchFromForTheWorktree", "A new branch from {0} for the worktree:", Git.Status?.Branch ?? "HEAD"), Localizer.Get("msg.hosting.next", "Next")).ConfigureAwait(true);
                if (newBranch is null)
                {
                    return;
                }

                break;
            case string name:
                existing = name;
                break;
            default:
                return;
        }

        var branch = newBranch ?? existing!;
        var parent = Path.GetDirectoryName(root.TrimEnd(Path.DirectorySeparatorChar))!;
        var suggested = Path.Combine(parent, $"{Path.GetFileName(root.TrimEnd(Path.DirectorySeparatorChar))}-{branch.Replace('/', '-')}");
        var add = Localizer.Get("msg.hosting.add", "Add");
        var location = await Dialogs.ShowAsync(new DialogRequest(
            Localizer.Get("msg.hosting.addWorktree", "Add Worktree"),
            Localizer.Format("msg.hosting.theFolderFor", "The folder for {0}:", branch),
            [add, Localizer.Get("msg.hosting.cancel", "Cancel")])
        {
            Input = suggested,
            Validate = path => string.IsNullOrWhiteSpace(path) ? Localizer.Get("msg.hosting.enterAFolder", "Enter a folder.") : Directory.Exists(path) && Directory.EnumerateFileSystemEntries(path).Any() ? Localizer.Get("msg.hosting.thatFolderIsntEmpty", "That folder isn't empty.") : null,
        }).ConfigureAwait(true);
        if (location.Button != add || location.Input is not { } folder)
        {
            return;
        }

        await GitActionAsync(() => Git.AddWorktreeAsync(folder.Trim(), newBranch, existing), Localizer.Get("msg.hosting.addingTheWorktree", "Adding the worktree…")).ConfigureAwait(true);
        Layout.ShowToolWindow(WorktreesViewModel.ToolWindowId, focus: false);
        await Worktrees.ReloadAsync().ConfigureAwait(true);
    }

    private async Task RemoveWorktreeAsync(WorktreeRow row)
    {
        if (row.Worktree.IsMain || row.IsCurrent)
        {
            StatusBar.ShowMessage(Localizer.Get("msg.hosting.theMainWorktreeOrTheOne", "The main worktree, or the one open here, can't be removed."), TimeSpan.FromSeconds(5));
            return;
        }

        if (!await Dialogs.ConfirmAsync(Localizer.Get("msg.hosting.removeWorktree", "Remove Worktree"), Localizer.Format("msg.hosting.removeTheWorktreeItsBranchStays", "Remove the worktree {0} ({1})? Its branch stays.", row.Name, row.Location), Localizer.Get("msg.hosting.remove", "Remove"), danger: true).ConfigureAwait(true))
        {
            return;
        }

        try
        {
            await Git.RemoveWorktreeAsync(row.Worktree.Path, force: false).ConfigureAwait(true);
        }
        catch (GitException ex)
        {
            if (await Dialogs.ConfirmAsync(Localizer.Get("msg.hosting.removeWorktree", "Remove Worktree"), Localizer.Format("msg.hosting.nNremoveItAnywayItsUncommitted", "{0}\n\nRemove it anyway? Its uncommitted changes are lost.", ex.Message), Localizer.Get("msg.hosting.removeAnyway", "Remove Anyway"), danger: true).ConfigureAwait(true))
            {
                await Git.RemoveWorktreeAsync(row.Worktree.Path, force: true).ConfigureAwait(true);
            }
        }
    }

    /// <summary>Starts another <c>codalus</c> on a folder (Open in New Window), with the same user-data folder.</summary>
    private void StartNewWindow(string folder)
    {
        if (Environment.ProcessPath is not { } program)
        {
            return;
        }

        var start = new ProcessStartInfo(program) { UseShellExecute = false };
        start.ArgumentList.Add(folder);
        start.ArgumentList.Add("--new-window"); // not this window, even when it has nothing open (M51)
        if (Options.UserDataDir is { } userData)
        {
            start.ArgumentList.Add("--user-data-dir");
            start.ArgumentList.Add(userData);
        }

        try
        {
            using var process = Process.Start(start);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Workbench.Notifications.Error(Localizer.Format("msg.hosting.couldNotStartANewWindow", "Could not start a new window: {0}", ex.Message));
        }
    }

    // ------------------------------------------------------------------ Git LFS

    /// <summary>The repository's LFS files and (at most once a minute) its locks, for Git Changes.</summary>
    private async Task RefreshLfsAsync()
    {
        if (Git.Root is not { } root)
        {
            _lfsRoot = null;
            GitChanges.Lfs = GitLfsStatus.None;
            Workbench.Context.Set("gitLfs", false);
            return;
        }

        // No LFS in this repository: checked again only once its root .gitattributes changes (git lfs track writes it).
        // Checked once per repository, a repository that started using LFS after it was opened never showed it (a test
        // that sets LFS up right after opening the repository saw the first check land before its .gitattributes).
        var attributes = GitAttributesWritten(root);
        if (_lfsRoot == root && !_lfsUsed && attributes == _lfsAttributes)
        {
            return;
        }

        var includeLocks = _lfsRoot != root || DateTime.UtcNow - _locksRead > TimeSpan.FromMinutes(1);

        // Every status change starts a read, and reads overlap: one that listed the files before a change can end after
        // one that started after the change. Shown last, it put the older list back until the next status change (a
        // pointer file written right after .gitattributes kept no badge: the repository's first read, slow on Windows,
        // was still running while the files were written).
        var read = ++_lfsReadsStarted;
        try
        {
            var lfs = await Git.LfsStatusAsync(includeLocks).ConfigureAwait(true);
            if (Git.Root != root || read < _lfsReadShown)
            {
                return;
            }

            _lfsReadShown = read;
            if (includeLocks)
            {
                _locksRead = DateTime.UtcNow;
            }
            else
            {
                lfs = lfs with { Locks = GitChanges.Lfs.Locks, LocksError = GitChanges.Lfs.LocksError };
            }

            _lfsRoot = root;
            _lfsUsed = lfs.IsUsed;
            _lfsAttributes = attributes;
            GitChanges.Lfs = lfs;
            Workbench.Context.Set("gitLfs", lfs.IsUsed);
        }
        catch (Exception ex) when (ex is GitException or IOException or InvalidOperationException)
        {
            GitLog.AppendLine("[lfs] " + ex.Message);
        }
    }

    private static DateTime? GitAttributesWritten(string root)
    {
        var file = Path.Combine(root, ".gitattributes");
        return File.Exists(file) ? File.GetLastWriteTimeUtc(file) : null;
    }

    /// <summary>Git LFS locks: unlock one (force for someone else's).</summary>
    public Task ShowLfsLocksAsync() => GitActionAsync(async () =>
    {
        _locksRead = DateTime.MinValue;
        await RefreshLfsAsync().ConfigureAwait(true);
        var lfs = GitChanges.Lfs;
        if (lfs.LocksError is { } error)
        {
            StatusBar.ShowMessage(Localizer.Format("msg.hosting.gitLfsLocksError", "Git LFS locks: {0}", error), TimeSpan.FromSeconds(6));
            return;
        }

        if (lfs.Locks.Count == 0)
        {
            StatusBar.ShowMessage(Localizer.Get("msg.hosting.noGitLfsLocks", "No Git LFS locks."), TimeSpan.FromSeconds(4));
            return;
        }

        if (await Palette.ShowAsync([.. lfs.Locks.Select(l => new QuickPickItem(l.RelativePath) { Tag = l, Detail = Localizer.Format("msg.hosting.lockedBy", "locked by {0}", l.Owner) })], Localizer.Get("msg.hosting.gitLfsLocksPickOneToUnlock", "Git LFS locks (pick one to unlock)")).ConfigureAwait(true) is { Tag: GitLfsLock picked })
        {
            var unlock = Localizer.Get("msg.hosting.unlock", "Unlock");
            var forceUnlock = Localizer.Get("msg.hosting.forceUnlock", "Force Unlock");
            var cancel = Localizer.Get("msg.hosting.cancel", "Cancel");
            var force = await Dialogs.ShowAsync(new DialogRequest(
                Localizer.Get("msg.hosting.unlock", "Unlock"),
                Localizer.Format("msg.hosting.unlockLockedBy", "Unlock {0}, locked by {1}?", picked.RelativePath, picked.Owner),
                [unlock, forceUnlock, cancel]) { DefaultButton = cancel }).ConfigureAwait(true);
            if (force.Button == unlock || force.Button == forceUnlock)
            {
                await Git.UnlockFileAsync(picked.Path, force.Button == forceUnlock).ConfigureAwait(true);
                _locksRead = DateTime.MinValue;
                await RefreshLfsAsync().ConfigureAwait(true);
            }
        }
    });

    /// <summary>Locks or unlocks the active file (or the Solution Explorer's selection) in Git LFS.</summary>
    public Task LockActiveFileAsync(bool unlock) =>
        ExplorerSelectionOrActiveFile() is { } path
            ? GitActionAsync(async () =>
            {
                if (unlock)
                {
                    await Git.UnlockFileAsync(path, force: false).ConfigureAwait(true);
                }
                else
                {
                    await Git.LockFileAsync(path).ConfigureAwait(true);
                }

                _locksRead = DateTime.MinValue;
                await RefreshLfsAsync().ConfigureAwait(true);
                StatusBar.ShowMessage(unlock ? Localizer.Format("msg.hosting.unlockedFile", "Unlocked {0}.", Path.GetFileName(path)) : Localizer.Format("msg.hosting.lockedFile", "Locked {0}.", Path.GetFileName(path)), TimeSpan.FromSeconds(4));
            })
            : Task.CompletedTask;

    public Task LfsPullAsync() => GitActionAsync(() => Git.LfsPullAsync(), Localizer.Get("msg.hosting.downloadingGitLfsFiles", "Downloading Git LFS files…"));

    // ------------------------------------------------------------------ plugins' authentication providers (API 1.0)

    private bool _authenticationHooked;

    /// <summary>The consent prompt for plugins' sessions, and the Accounts page's list of them.</summary>
    private void HookAuthentication()
    {
        if (_authenticationHooked)
        {
            return;
        }

        _authenticationHooked = true;
        Plugins.AskConsent = async message =>
        {
            var allow = Localizer.Get("msg.hosting.allow", "Allow");
            return await Workbench.Notifications.Info(message, allow, Localizer.Get("msg.hosting.deny", "Deny")).Result.ConfigureAwait(false) == allow;
        };
        Plugins.AuthenticationChanged += (_, _) => Ui.Post(() => _ = RefreshAuthenticationSessionsAsync());
    }

    /// <summary>Lists the sessions of every provider plugins offer (without starting any plugin).</summary>
    public async Task RefreshAuthenticationSessionsAsync()
    {
        var rows = new List<AuthenticationSessionRow>();
        foreach (var (id, label, _) in Plugins.AuthenticationProviders)
        {
            try
            {
                foreach (var session in await Plugins.GetAuthenticationSessionsAsync(id, CancellationToken.None).ConfigureAwait(true))
                {
                    var providerId = id;
                    var sessionId = session.Id;
                    rows.Add(new AuthenticationSessionRow(label, session.Account, session.Scopes, () => _ = Plugins.SignOutAsync(providerId, sessionId, CancellationToken.None)));
                }
            }
            catch (Exception ex) when (ex is Codalus.Rpc.JsonRpcRemoteException or Codalus.Rpc.JsonRpcConnectionLostException or IOException)
            {
                Workbench.Log.AppendLine($"The sessions of {label} couldn't be listed: {ex.Message}");
            }
        }

        Accounts.SetSessions(rows);
    }
}
