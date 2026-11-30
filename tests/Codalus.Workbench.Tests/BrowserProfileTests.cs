using Codalus.Workbench.Debugging;

namespace Codalus.Workbench.Tests;

/// <summary>
/// #622: a page debugged while another debugging browser holds the profile gets a profile of its own. A Chromium browser
/// started on a held profile hands its page to the running one and exits, and js-debug times out waiting for it.
/// </summary>
public sealed class BrowserProfileTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "codalus-profiles-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private string Base => Path.Combine(_root, "debug-browser");

    [Fact]
    public void The_first_page_gets_the_profile_and_the_next_ones_the_next_free_profile()
    {
        var taken = new HashSet<string>();
        static bool Free(string _) => false;

        var first = Browsers.FreeProfile(Base, taken.Contains, Free);
        Assert.Equal(Base, first);
        taken.Add(first);

        var second = Browsers.FreeProfile(Base, taken.Contains, Free);
        Assert.Equal(Base + "-2", second);
        taken.Add(second);

        Assert.Equal(Base + "-3", Browsers.FreeProfile(Base, taken.Contains, Free));
    }

    [Fact]
    public void A_profile_another_browser_holds_is_passed_over()
    {
        var held = new HashSet<string> { Base, Base + "-2" };
        Assert.Equal(Base + "-3", Browsers.FreeProfile(Base, _ => false, held.Contains));
    }

    [Fact]
    public void When_every_profile_is_held_the_page_opens_on_the_first_as_before()
    {
        Assert.Equal(Base, Browsers.FreeProfile(Base, _ => true, _ => true));
    }

    [Fact]
    public void A_profile_without_a_lock_is_free()
    {
        Assert.False(Browsers.ProfileInUse(Base)); // not even created
        Directory.CreateDirectory(Base);
        Assert.False(Browsers.ProfileInUse(Base));
    }

    [Theory]
    [InlineData("devbox-4242", "devbox", true, true)]
    [InlineData("devbox-4242", "devbox", false, false)] // a browser that crashed left it
    [InlineData("devbox.example.test-4242", "DEVBOX", false, false)] // Chromium writes the full name, .NET the short one
    [InlineData("my-laptop-17", "my-laptop", false, false)] // a host name with dashes
    [InlineData("otherbox-4242", "devbox", false, true)] // another machine's browser, on a shared home folder
    [InlineData("devbox", "devbox", false, true)] // a form it doesn't know
    [InlineData("devbox-x", "devbox", false, true)]
    public void A_singleton_lock_is_held_by_a_browser_that_runs_here_or_on_another_machine(string target, string machine, bool running, bool held)
    {
        Assert.Equal(held, Browsers.SingletonLockHeld(target, machine, _ => running));
    }

    [Fact]
    public void A_singleton_lock_link_to_a_running_process_holds_the_profile_and_a_stale_one_does_not()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Chromium locks a profile with a SingletonLock link on Linux and macOS.");
        Directory.CreateDirectory(Base);
        var link = Path.Combine(Base, "SingletonLock");

        File.CreateSymbolicLink(link, Environment.MachineName + "-" + Environment.ProcessId);
        Assert.True(Browsers.ProfileInUse(Base));
        Assert.Equal(Base + "-2", Browsers.FreeProfile(Base, _ => false));

        File.Delete(link);
        using (var ended = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("true") { UseShellExecute = false })!)
        {
            ended.WaitForExit();
            File.CreateSymbolicLink(link, Environment.MachineName + "-" + ended.Id);
        }

        Assert.False(Browsers.ProfileInUse(Base));
        Assert.Equal(Base, Browsers.FreeProfile(Base, _ => false));
    }

    [Fact]
    public void A_lockfile_a_browser_keeps_open_holds_the_profile_and_a_closed_one_does_not()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Chromium locks a profile by keeping its lockfile open on Windows.");
        Directory.CreateDirectory(Base);
        var lockFile = Path.Combine(Base, "lockfile");
        using (new FileStream(lockFile, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.True(Browsers.ProfileInUse(Base));
        }

        Assert.False(Browsers.ProfileInUse(Base));
    }
}
