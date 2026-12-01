using System.Text.Json;

namespace Codalus.Shell.Infrastructure;

/// <summary>
/// <c>workbench.titleBar.merged</c> (#619, Linux): the title row (the menu, the search box and the solution's name) is the
/// window's title bar, as on Windows, instead of sitting under the window manager's. Avalonia's X11 backend then draws the
/// window's frame itself (<c>X11PlatformOptions.EnableDrawnDecorations</c>): it asks the window manager for no title bar
/// or border, draws the minimize, maximize and close buttons, and hands moves and resizes back to the window manager
/// (<c>_NET_WM_MOVERESIZE</c>). Wayland sessions run the IDE through XWayland, so it holds there too. The option is
/// Avalonia's, read once as the windowing system starts, so the setting is read from the user's settings file before
/// then and takes effect at the next start. On by default; off keeps the window manager's title bar.
/// </summary>
internal static class MergedTitleBar
{
    public const string Setting = "workbench.titleBar.merged";

    /// <summary>Whether a settings file's text leaves the title bar merged: anything but <c>false</c> does.</summary>
    internal static bool Read(string settingsJson)
    {
        try
        {
            using var document = JsonDocument.Parse(settingsJson, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            return !(document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty(Setting, out var value)
                && value.ValueKind == JsonValueKind.False);
        }
        catch (JsonException)
        {
            return true;
        }
    }

    /// <summary>Whether this start merges the title bar: on Linux, unless <paramref name="settingsFile"/> turns it off.</summary>
    internal static bool Applies(string settingsFile, bool linux)
    {
        if (!linux)
        {
            return false;
        }

        try
        {
            return !File.Exists(settingsFile) || Read(File.ReadAllText(settingsFile));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }
}
