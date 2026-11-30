using System.Runtime.Versioning;

namespace Codalus.Workbench.Sdks;

/// <summary>
/// A program in Windows' list of installed programs (Settings → Apps), from the registry's <c>Uninstall</c> keys
/// (ADR 0113): how the SDK manager removes .NET from <c>%ProgramFiles%\dotnet</c>, whatever installed it (Microsoft's
/// installer, winget, which runs the same installer, or the classic IDE's installer).
/// </summary>
/// <param name="DisplayName">Its name in Settings → Apps: <c>Microsoft .NET SDK 10.0.104 (x64)</c>.</param>
public sealed record WindowsUninstallEntry(string DisplayName)
{
    /// <summary>
    /// The installer Windows keeps to remove it: a .NET installer's copy in <c>C:\ProgramData\Package Cache</c>. Null when
    /// the entry names none (a Windows Installer product, removed with <c>msiexec</c>).
    /// </summary>
    public string? Installer { get; init; }

    /// <summary>Whether <see cref="Installer"/> is still on disk (a disk cleaner can delete the Package Cache).</summary>
    public bool InstallerExists { get; init; }
}

/// <summary>Reads <see cref="WindowsUninstallEntry"/> from the registry.</summary>
public static class WindowsUninstallEntries
{
    private const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

    /// <summary>
    /// The .NET entries Settings → Apps shows, for all users (<c>HKLM</c>, both registry views: .NET's installers are
    /// 32-bit programs). Hidden ones (<c>SystemComponent</c>), the parts an installer brought, aren't removable alone.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public static IReadOnlyList<WindowsUninstallEntry> Read()
    {
        var entries = new List<WindowsUninstallEntry>();
        foreach (var view in new[] { Microsoft.Win32.RegistryView.Registry64, Microsoft.Win32.RegistryView.Registry32 })
        {
            try
            {
                using var hive = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine, view);
                using var uninstall = hive.OpenSubKey(UninstallKey);
                if (uninstall is null)
                {
                    continue;
                }

                foreach (var name in uninstall.GetSubKeyNames())
                {
                    using var key = uninstall.OpenSubKey(name);
                    if (key?.GetValue("DisplayName") is not string display || !IsDotnet(display)
                        || key.GetValue("SystemComponent") is int and 1)
                    {
                        continue;
                    }

                    var installer = key.GetValue("BundleCachePath") as string
                        ?? InstallerOf(key.GetValue("QuietUninstallString") as string)
                        ?? InstallerOf(key.GetValue("UninstallString") as string);
                    entries.Add(new WindowsUninstallEntry(display.Trim()) { Installer = installer, InstallerExists = installer is not null && File.Exists(installer) });
                }
            }
            catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
            {
                // A view that can't be read lists nothing: its SDKs are refused with Settings → Apps, nothing breaks.
            }
        }

        return [.. entries.DistinctBy(e => (e.DisplayName, e.Installer))];
    }

    /// <summary>
    /// Whether an entry's name is .NET's: <c>.NET</c> in it, or the Windows Desktop Runtime's, whose name has none
    /// (<c>Microsoft Windows Desktop Runtime - 8.0.34 (x64)</c>, found missing on a Windows machine).
    /// </summary>
    public static bool IsDotnet(string displayName) =>
        displayName.Contains(".NET", StringComparison.Ordinal) || displayName.StartsWith("Microsoft Windows Desktop Runtime", StringComparison.Ordinal);

    /// <summary>
    /// The program an uninstall command line runs, when it's an installer of its own: <c>"C:\…\dotnet-sdk-10.0.104-win-x64.exe"
    /// /uninstall</c> → the <c>.exe</c>; null for <c>msiexec</c> and for anything that isn't an <c>.exe</c>.
    /// </summary>
    public static string? InstallerOf(string? command)
    {
        if (string.IsNullOrWhiteSpace(command))
        {
            return null;
        }

        command = command.Trim();
        string program;
        if (command[0] == '"')
        {
            var end = command.IndexOf('"', 1);
            if (end < 0)
            {
                return null;
            }

            program = command[1..end];
        }
        else
        {
            var exe = command.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            program = exe < 0 ? command.Split(' ', 2)[0] : command[..(exe + 4)];
        }

        var file = program.Replace('/', '\\');
        var fileName = file[(file.LastIndexOf('\\') + 1)..];
        return !fileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || fileName.Equals("msiexec.exe", StringComparison.OrdinalIgnoreCase) ? null : program;
    }
}
