using System.Text.Json;
using Codalus.Workbench.Localization;
using Codalus.Workbench.Settings;

namespace Codalus.Shell;

/// <summary>A language the IDE can show: its catalogue's locale, and its name in itself ("Italiano").</summary>
public sealed record DisplayLanguage(string Locale, string Name);

/// <summary>
/// The display language (M23b, <see cref="Localizer"/>): <c>--locale</c>, else <c>CODALUS_LOCALE</c>, else the setting
/// <see cref="LocaleSetting"/>, else English. The operating system's language is never picked on its own (#620): the user
/// chooses one, in the first-run setup's welcome page or in Options. The catalogues are
/// <c>Localization/&lt;locale&gt;.json</c>, embedded; <c>en.json</c> is the source translators work from, and each names
/// its language in itself (<c>language.name</c>), which is what offers it. It is read once, before the built-ins register (their titles are
/// translated as they register); a change applies at the next start, which a changed setting offers. The pseudo-locales
/// <c>qps-ploc</c> and <c>qps-plocm</c> (right to left) are for finding untranslated text.
/// </summary>
public sealed partial class ShellHost
{
    public const string LocaleSetting = "workbench.locale";
    private const string CatalogPrefix = "Codalus.Shell.Localization.";

    /// <summary>The locales with a catalogue, English first.</summary>
    public static IReadOnlyList<string> AvailableLocales { get; } =
        [.. typeof(ShellHost).Assembly.GetManifestResourceNames()
            .Where(n => n.StartsWith(CatalogPrefix, StringComparison.Ordinal) && n.EndsWith(".json", StringComparison.Ordinal))
            .Select(n => n[CatalogPrefix.Length..^".json".Length])
            .OrderBy(l => l == "en" ? 0 : 1).ThenBy(l => l, StringComparer.Ordinal)];

    private IReadOnlyList<DisplayLanguage> _displayLanguages = [];

    /// <summary>
    /// The languages the IDE can show, English first: the setup's picker and the setting's values. Tests set others, which
    /// the setting then takes too.
    /// </summary>
    internal IReadOnlyList<DisplayLanguage> DisplayLanguages
    {
        get => _displayLanguages;
        set
        {
            _displayLanguages = value;
            Workbench.Settings.Register([LocaleDescriptor()]);
        }
    }

    /// <summary>The language the setting chooses: English when it's empty (a value from before #620) or not set.</summary>
    internal string ChosenLocale => Workbench.Settings.GetString(LocaleSetting).Trim() is { Length: > 0 } chosen ? chosen : "en";

    internal SettingDescriptor LocaleDescriptor() =>
        SettingDescriptor.Create(LocaleSetting, "\"en\"", SettingType.String, Codalus.Workbench.Commands.ContributionSource.Shell) with
        {
            Title = "Display Language",
            Category = "Environment",
            Description = "The language of menus, commands and windows: English unless you choose another. qps-ploc and qps-plocm are pseudo-languages for testing translations (the second lays the window out right to left). Applies at the next start.",
            Enum = [.. DisplayLanguages.Select(l => l.Locale), Localizer.PseudoLocale, Localizer.PseudoMirroredLocale],
            EnumDescriptions = [.. DisplayLanguages.Select(l => l.Name), "Pseudo-language", "Pseudo-language, right to left"],
            Scope = SettingScope.User,
        };

    private void LoadLocalization()
    {
        // The setting, to read the chosen language (named by locale until the display language is loaded), then each
        // language by its own name.
        DisplayLanguages = [.. AvailableLocales.Select(l => new DisplayLanguage(l, l))];
        var locale = Options.Locale ?? (Environment.GetEnvironmentVariable("CODALUS_LOCALE") is { Length: > 0 } variable ? variable : null);
        Localizer.Load(locale ?? ChosenLocale, Catalog);
        Workbench.Context.Set("locale", Localizer.Locale);
        // A translation is offered once it names its language (language.name): one merged while still in progress isn't.
        // --locale and CODALUS_LOCALE still show any catalogue.
        DisplayLanguages = Offered(AvailableLocales, LanguageName);

        // The plugin hosts (and every process started from here) learn it from the environment: PluginLocalization (API 0.2.9).
        Environment.SetEnvironmentVariable("CODALUS_DISPLAY_LOCALE", Localizer.Locale);
    }

    /// <summary>The languages offered: English, and each catalogue that names its language (<paramref name="name"/>).</summary>
    internal static IReadOnlyList<DisplayLanguage> Offered(IEnumerable<string> locales, Func<string, string?> name) =>
        [.. locales.Select(l => (Locale: l, Name: name(l))).Where(l => l.Locale == "en" || l.Name is not null).Select(l => new DisplayLanguage(l.Locale, l.Name ?? l.Locale))];

    private static Stream? Catalog(string locale) =>
        typeof(ShellHost).Assembly.GetManifestResourceStream(CatalogPrefix + locale + ".json");

    /// <summary>
    /// A language's name in itself, as its translators wrote it (<c>language.name</c>): the shell runs without the
    /// operating system's culture data (invariant globalization), so it can't ask .NET. Null when the catalogue has none.
    /// </summary>
    internal static string? LanguageName(string locale)
    {
        if (locale == "en")
        {
            // Through the catalogue only while English (or a pseudo-language) shows: the call puts the key in en.json, the
            // template translators fill; in Italian it would answer "Italiano".
            return Localizer.Locale == "en" || Localizer.IsPseudo ? Localizer.Get("language.name", "English") : "English";
        }

        try
        {
            using var stream = Catalog(locale);
            if (stream is null)
            {
                return null;
            }

            // Read at every start for each catalogue (the setting's values), so the catalogue isn't parsed whole: the reader
            // stops at the name, which the catalogues have first.
            var bytes = new byte[stream.Length];
            stream.ReadExactly(bytes);
            return NameIn(bytes);
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            return null;
        }
    }

    /// <summary>A catalogue's <c>language.name</c>, read up to it (null when it has none, or it's empty).</summary>
    internal static string? NameIn(ReadOnlySpan<byte> catalogue)
    {
        var reader = new Utf8JsonReader(catalogue, new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
        {
            return null;
        }

        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            var isName = reader.ValueTextEquals("language.name"u8);
            if (!reader.Read())
            {
                return null;
            }

            if (isName)
            {
                return reader.TokenType == JsonTokenType.String && reader.GetString() is { Length: > 0 } name ? name : null;
            }

            reader.Skip(); // a value that isn't a string (an object or an array) as a whole
        }

        return null;
    }

    /// <summary>
    /// The display language changed in Options (or settings.json): it applies at the next start, so a restart is offered.
    /// Not while the setup is open: it offers its own when it ends (<see cref="OnSetupClosedAsync"/>).
    /// </summary>
    private void OfferRestartForLocale(object? sender, SettingsChangedEventArgs e)
    {
        if (!e.Affects(LocaleSetting) || IsSetupOpen)
        {
            return;
        }

        Infrastructure.Ui.Post(() => _ = OfferRestartForLocaleAsync());
    }

    /// <summary>Offers a restart when the chosen language isn't the one shown (it changed, and not back).</summary>
    internal async Task OfferRestartForLocaleAsync()
    {
        var chosen = ChosenLocale;
        if (string.Equals(chosen, Localizer.Locale, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var restart = Localizer.Get("msg.locale.restart", "Restart");
        var name = DisplayLanguages.FirstOrDefault(l => string.Equals(l.Locale, chosen, StringComparison.OrdinalIgnoreCase))?.Name ?? chosen;
        if (await Workbench.Notifications.Info(Localizer.Format("msg.locale.changed", "Codalus IDE shows in {0} when it starts again.", name), restart).Result.ConfigureAwait(true) == restart)
        {
            Restart();
        }
    }
}
