using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Chrome;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Codalus.Shell.Infrastructure;
using Codalus.Shell.Views;
using Codalus.Workbench.Settings;

namespace Codalus.Shell.Tests;

/// <summary>
/// Linux's merged title bar (#619, <c>workbench.titleBar.merged</c>): read from the settings file before the windowing
/// system starts, on unless turned off; the window's drawn frame; a change offers a restart.
/// </summary>
public sealed class MergedTitleBarTests
{
    [Theory]
    [InlineData("{}", true)]
    [InlineData("{ \"workbench.titleBar.merged\": true }", true)]
    [InlineData("{ \"workbench.titleBar.merged\": false }", false)]
    [InlineData("// comments\n{ \"workbench.titleBar.merged\": false, }", false)]
    [InlineData("{ \"workbench.titleBar.merged\": \"false\" }", true)]
    [InlineData("not json", true)]
    [InlineData("[]", true)]
    public void A_settings_file_leaves_the_title_bar_merged_unless_it_turns_it_off(string json, bool expected) =>
        Assert.Equal(expected, MergedTitleBar.Read(json));

    [Fact]
    public void Only_Linux_merges_it_and_a_missing_settings_file_leaves_it_on()
    {
        var file = Path.Combine(Path.GetTempPath(), $"codalus-titlebar-{Guid.NewGuid():N}.json");
        File.WriteAllText(file, "{ \"workbench.titleBar.merged\": false }");
        try
        {
            Assert.False(MergedTitleBar.Applies(file, linux: true));
            Assert.False(MergedTitleBar.Applies(file, linux: false));
            Assert.True(MergedTitleBar.Applies(file + ".missing", linux: true));
            Assert.False(MergedTitleBar.Applies(file + ".missing", linux: false));
        }
        finally
        {
            File.Delete(file);
        }
    }

    [AvaloniaFact]
    public async Task The_drawn_frame_resizes_from_a_4_px_edge_with_no_shadow_and_draws_its_line_while_not_maximized()
    {
        await using var f = ShellFixture.Create();
        var window = f.Window;
        window.SetUpDrawnFrame();
        ShellFixture.Pump();

        var theme = Assert.IsType<ControlTheme>(window.WindowDecorationsTheme);
        Assert.Equal(typeof(WindowDrawnDecorations), theme.TargetType);
        Assert.NotNull(theme.BasedOn);
        var setters = theme.Setters.OfType<Setter>().ToDictionary(s => s.Property!, s => s.Value);
        Assert.Equal(new Thickness(MainWindow.DrawnFrameThickness), setters[WindowDrawnDecorations.DefaultFrameThicknessProperty]);
        Assert.Equal(default(Thickness), setters[WindowDrawnDecorations.DefaultShadowThicknessProperty]);

        Assert.True(window.WindowFrame.IsVisible);
        window.WindowState = WindowState.Maximized;
        Assert.False(window.WindowFrame.IsVisible);
        window.WindowState = WindowState.Normal;
        Assert.True(window.WindowFrame.IsVisible);
    }

    [AvaloniaFact]
    public async Task The_setting_says_it_is_Linux_s_alone_and_a_change_from_this_start_s_offers_a_restart_there()
    {
        await using var f = ShellFixture.Create();
        var descriptor = Assert.Single(f.Shell.Workbench.Settings.Descriptors, d => d.Key == MergedTitleBar.Setting);
        Assert.StartsWith("Linux only:", descriptor.Description, StringComparison.Ordinal);
        Assert.Equal("Appearance", descriptor.Category);
        Assert.True(f.Shell.Workbench.Settings.GetBoolean(MergedTitleBar.Setting));

        // The headless test's start didn't merge it (App.MergedTitleBar is false): turning it off is no change.
        await f.Shell.Workbench.Settings.SetAsync(MergedTitleBar.Setting, false, SettingScope.User, CancellationToken.None);
        ShellFixture.Pump();
        Assert.DoesNotContain(f.Shell.Workbench.Notifications.Items, n => n.Message.Contains("title bar", StringComparison.Ordinal));

        await f.Shell.Workbench.Settings.SetAsync(MergedTitleBar.Setting, true, SettingScope.User, CancellationToken.None);
        if (OperatingSystem.IsLinux())
        {
            await ShellFixture.PumpUntil(() => f.Shell.Workbench.Notifications.Items.Any(n => n.Message.Contains("title bar", StringComparison.Ordinal)));
        }
        else
        {
            ShellFixture.Pump();
            Assert.DoesNotContain(f.Shell.Workbench.Notifications.Items, n => n.Message.Contains("title bar", StringComparison.Ordinal));
        }
    }
}
