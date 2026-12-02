using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Codalus.Shell.Tests;

/// <summary>
/// Every translation follows its English (#620): the shell's catalogues (<c>Localization/&lt;locale&gt;.json</c> against
/// <c>en.json</c>) and the built-in plugins' (<c>codalus-plugin.nls.&lt;locale&gt;.json</c> against
/// <c>codalus-plugin.nls.json</c>). A translation keeps its English's <c>{0}</c> placeholders (in any order),
/// <c>$(name)</c> tokens and underscores (a menu's access key, or a name such as <c>JAVA_HOME</c>), has only keys the
/// English has, and is named by a BCP 47 locale. An empty string is untranslated and shows the English. With
/// <c>CODALUS_UPDATE_LOCALIZATION=1</c>, keys the English no longer has are removed from every translation. A shell
/// catalogue that names its language (<c>language.name</c>), and so is offered in the setup and Options, is complete: it
/// translates every string of <c>en.json</c>, so new UI text is translated in the change that adds it (CLAUDE.md).
/// </summary>
public sealed partial class TranslationCatalogTests
{
    private static readonly JsonSerializerOptions s_catalogJson = new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static bool Update => Environment.GetEnvironmentVariable("CODALUS_UPDATE_LOCALIZATION") == "1";

    // A composite format item: {0}, {0,-8}, {0:N0}.
    [GeneratedRegex(@"(?<!\{)\{(\d+)(?:,\s*-?\d+)?(?::[^{}]*)?\}")]
    private static partial Regex FormatItem();

    [GeneratedRegex(@"\$\([^()\s]+\)")]
    private static partial Regex Token();

    // en, it, pt-BR, zh-Hans, es-419, sr-Latn-RS.
    [GeneratedRegex(@"^[a-z]{2,3}(?:-[A-Z][a-z]{3})?(?:-(?:[A-Z]{2}|\d{3}))?$")]
    private static partial Regex LocaleName();

    /// <summary>The English and its translations, by file: the shell's catalogues and each built-in plugin's.</summary>
    private static IEnumerable<(string English, string[] Translations)> Catalogues()
    {
        var shell = Path.Combine(ShellFixture.RepoRoot, "src", "Codalus.Shell", "Localization");
        yield return (Path.Combine(shell, "en.json"), [.. Directory.EnumerateFiles(shell, "*.json").Where(f => Path.GetFileName(f) != "en.json").Order(StringComparer.Ordinal)]);
        foreach (var english in Directory.EnumerateFiles(Path.Combine(ShellFixture.RepoRoot, "src", "Plugins"), "codalus-plugin.nls.json", SearchOption.AllDirectories)
                     .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                                 && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
                     .Order(StringComparer.Ordinal))
        {
            yield return (english, [.. Directory.EnumerateFiles(Path.GetDirectoryName(english)!, "codalus-plugin.nls.*.json").Where(f => f != english).Order(StringComparer.Ordinal)]);
        }
    }

    /// <summary>The locale a translation file is for: <c>it</c> for <c>it.json</c> and <c>codalus-plugin.nls.it.json</c>.</summary>
    private static string LocaleOf(string path)
    {
        const string Plugin = "codalus-plugin.nls.";
        var name = Path.GetFileNameWithoutExtension(path);
        return name.StartsWith(Plugin, StringComparison.Ordinal) ? name[Plugin.Length..] : name;
    }

    private static string Relative(string path) => Path.GetRelativePath(ShellFixture.RepoRoot, path).Replace('\\', '/');

    [Fact]
    public async Task Every_translation_keeps_its_englishs_placeholders_tokens_and_keys()
    {
        var problems = new List<string>();
        foreach (var (englishPath, translations) in Catalogues())
        {
            var english = Strings(await File.ReadAllTextAsync(englishPath, TestContext.Current.CancellationToken), out var englishProblems);
            Assert.Empty(englishProblems);
            foreach (var path in translations)
            {
                var text = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);
                if (Update && RemoveObsoleteKeys(text, english) is { } pruned)
                {
                    await File.WriteAllTextAsync(path, pruned, TestContext.Current.CancellationToken);
                    text = pruned;
                }

                problems.AddRange(Problems(LocaleOf(path), text, english).Select(p => $"{Relative(path)}: {p}"));
            }
        }

        Assert.True(problems.Count == 0, $"{problems.Count} translation problems (docs/translating.md):\n" + string.Join("\n", problems.Take(50)));
    }

    [Fact]
    public async Task Every_offered_translation_has_every_string_of_the_english()
    {
        var folder = Path.Combine(ShellFixture.RepoRoot, "src", "Codalus.Shell", "Localization");
        var english = Strings(await File.ReadAllTextAsync(Path.Combine(folder, "en.json"), TestContext.Current.CancellationToken), out _);
        var gaps = new List<string>();
        foreach (var path in Directory.EnumerateFiles(folder, "*.json").Where(f => Path.GetFileName(f) != "en.json").Order(StringComparer.Ordinal))
        {
            var missing = Missing(Strings(await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken), out _), english);
            if (missing.Count > 0)
            {
                gaps.Add($"{Relative(path)}: {missing.Count} strings untranslated: {string.Join(", ", missing.Take(15))}{(missing.Count > 15 ? ", …" : "")}");
            }
        }

        Assert.True(gaps.Count == 0, "Translate new or changed UI text into every language that ships, in the same change (CLAUDE.md, docs/translating.md):\n" + string.Join("\n", gaps));
    }

    /// <summary>
    /// A built-in plugin's text is translated with the shell's: each language the shell offers has the plugin's
    /// <c>codalus-plugin.nls.&lt;locale&gt;.json</c>, with every string of its <c>codalus-plugin.nls.json</c>.
    /// </summary>
    [Fact]
    public async Task Every_offered_language_translates_every_built_in_plugin()
    {
        var shell = Path.Combine(ShellFixture.RepoRoot, "src", "Codalus.Shell", "Localization");
        var offered = new List<string>();
        foreach (var path in Directory.EnumerateFiles(shell, "*.json").Where(f => Path.GetFileName(f) != "en.json").Order(StringComparer.Ordinal))
        {
            if (Strings(await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken), out _).GetValueOrDefault("language.name") is { Length: > 0 })
            {
                offered.Add(LocaleOf(path));
            }
        }

        var gaps = new List<string>();
        foreach (var (englishPath, _) in Catalogues().Skip(1))
        {
            var english = Strings(await File.ReadAllTextAsync(englishPath, TestContext.Current.CancellationToken), out _);
            foreach (var locale in offered)
            {
                var path = Path.Combine(Path.GetDirectoryName(englishPath)!, $"codalus-plugin.nls.{locale}.json");
                var translation = File.Exists(path) ? Strings(await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken), out _) : [];
                var missing = english.Keys.Where(k => translation.GetValueOrDefault(k) is not { Length: > 0 }).ToList();
                if (missing.Count > 0)
                {
                    gaps.Add($"{Relative(path)}: {missing.Count} strings untranslated: {string.Join(", ", missing.Take(15))}");
                }
            }
        }

        Assert.NotEmpty(offered);
        Assert.True(gaps.Count == 0, "Translate a built-in plugin's text into every language that ships (CLAUDE.md, docs/translating.md):\n" + string.Join("\n", gaps));
    }

    /// <summary>
    /// What a built-in plugin's manifest shows (its name and description, command titles, setting texts, providers' labels)
    /// comes from its <c>nls</c> files as a <c>%key%</c>, so it's translated. Names that read the same in every language stay
    /// as written, and so does a category that is the shell's own (Testing, Test), which the shell translates.
    /// </summary>
    [Fact]
    public void Every_built_in_plugin_manifest_text_is_translatable()
    {
        HashSet<string> asWritten = ["GitHub", "GitLab", "Azure DevOps", "Anthropic", "Ollama", "x64", "x86", "ARM64", "Testing", "Test"];
        string[] textFields = ["displayName", "description", "title", "label", "category"];
        var problems = new List<string>();
        foreach (var manifest in Directory.EnumerateFiles(Path.Combine(ShellFixture.RepoRoot, "src", "Plugins"), "codalus-plugin.json", SearchOption.AllDirectories)
                     .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                                 && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
                     .Order(StringComparer.Ordinal))
        {
            var root = JsonNode.Parse(File.ReadAllText(manifest))!;
            foreach (var (path, text) in Texts(root, "$"))
            {
                if (!(text.StartsWith('%') && text.EndsWith('%')) && !asWritten.Contains(text))
                {
                    problems.Add($"{Relative(manifest)} {path}: \"{text}\"");
                }
            }
        }

        Assert.True(problems.Count == 0, "Put a built-in plugin's text in its codalus-plugin.nls.json and use %key% (docs/plugins.md):\n" + string.Join("\n", problems));

        IEnumerable<(string Path, string Text)> Texts(JsonNode node, string path) => node switch
        {
            JsonObject o => o.SelectMany(p => p.Value is JsonValue v && v.TryGetValue<string>(out var s) && textFields.Contains(p.Key)
                ? [($"{path}.{p.Key}", s)]
                : p.Key == "enumDescriptions" && p.Value is JsonArray names
                    ? names.Select((n, i) => ($"{path}.{p.Key}[{i}]", n!.GetValue<string>()))
                    : p.Value is { } child ? Texts(child, $"{path}.{p.Key}") : []),
            JsonArray a => a.SelectMany((n, i) => n is null ? [] : Texts(n, $"{path}[{i}]")),
            _ => [],
        };
    }

    /// <summary>
    /// The strings of <paramref name="english"/> an offered translation leaves out or empty; none for one still in progress
    /// (no <c>language.name</c>: it isn't offered, and its gaps show in English).
    /// </summary>
    internal static List<string> Missing(Dictionary<string, string> translation, Dictionary<string, string> english) =>
        translation.GetValueOrDefault("language.name") is not { Length: > 0 }
            ? []
            : [.. english.Keys.Where(k => translation.GetValueOrDefault(k) is not { Length: > 0 })];

    [Fact]
    public void An_offered_translation_must_be_complete_and_one_in_progress_needn_t()
    {
        Assert.Empty(Missing(new() { ["language.name"] = "Italiano", ["saved"] = "Salvati", ["size"] = "{0:N0} byte" }, new() { ["language.name"] = "English", ["saved"] = "Saved", ["size"] = "{0:N0} bytes" }));
        Assert.Equal(["size"], Missing(new() { ["language.name"] = "Italiano", ["saved"] = "Salvati" }, new() { ["language.name"] = "English", ["saved"] = "Saved", ["size"] = "{0:N0} bytes" }));
        Assert.Equal(["saved"], Missing(new() { ["language.name"] = "Italiano", ["saved"] = "", ["size"] = "x" }, new() { ["language.name"] = "English", ["saved"] = "Saved", ["size"] = "{0:N0} bytes" })); // empty is untranslated
        Assert.Empty(Missing(new() { ["saved"] = "Salvati" }, new() { ["language.name"] = "English", ["saved"] = "Saved", ["size"] = "{0:N0} bytes" })); // in progress
    }

    /// <summary>What's wrong with the translation <paramref name="json"/> for <paramref name="locale"/> against its English.</summary>
    internal static List<string> Problems(string locale, string json, Dictionary<string, string> english)
    {
        var problems = new List<string>();
        if (!LocaleName().IsMatch(locale) || locale == "en")
        {
            problems.Add($"\"{locale}\" isn't a translation's locale: name the file by its BCP 47 name (it, pt-BR, zh-Hans)");
        }

        var translation = Strings(json, out var parseProblems);
        problems.AddRange(parseProblems);
        foreach (var (key, text) in translation)
        {
            if (!english.TryGetValue(key, out var source))
            {
                problems.Add($"\"{key}\" isn't in the English (renamed or removed; CODALUS_UPDATE_LOCALIZATION=1 removes it)");
            }
            else if (text.Length > 0)
            {
                problems.AddRange(StringProblems(source, text).Select(p => $"\"{key}\": {p}"));
            }
        }

        return problems;
    }

    /// <summary>What's wrong with one translated string: the placeholders, tokens and underscores its English has.</summary>
    internal static IEnumerable<string> StringProblems(string english, string translation)
    {
        var items = FormatItems(english);
        if (items.Count > 0 && IsPattern(english, items))
        {
            var translated = FormatItems(translation);
            if (!translated.SetEquals(items))
            {
                yield return $"placeholders {Show(translated)} instead of {Show(items)}";
            }
            else if (!IsPattern(translation, items))
            {
                yield return "isn't a valid pattern (an unbalanced { or }: write {{ and }} for a brace)";
            }
        }

        var tokens = Token().Matches(english).Select(m => m.Value).ToHashSet(StringComparer.Ordinal);
        var translatedTokens = Token().Matches(translation).Select(m => m.Value).ToHashSet(StringComparer.Ordinal);
        if (!translatedTokens.SetEquals(tokens))
        {
            yield return $"tokens {Show(translatedTokens)} instead of {Show(tokens)} (icons and names in $(…) stay as they are)";
        }

        var underscores = english.Count(c => c == '_');
        var translatedUnderscores = translation.Count(c => c == '_');
        if (translatedUnderscores != underscores)
        {
            yield return $"{translatedUnderscores} underscores instead of {underscores} (the _ before a menu's access key, or a name such as JAVA_HOME)";
        }
        else if (translation.EndsWith('_') && !english.EndsWith('_'))
        {
            yield return "ends with _ (an access key's _ goes before its letter)";
        }
    }

    private static HashSet<string> FormatItems(string text) =>
        FormatItem().Matches(text).Select(m => m.Value).ToHashSet(StringComparer.Ordinal);

    private static string Show(HashSet<string> items) => items.Count == 0 ? "none" : string.Join(" ", items.Order(StringComparer.Ordinal));

    /// <summary>Whether <paramref name="text"/> formats with as many arguments as <paramref name="items"/> needs.</summary>
    private static bool IsPattern(string text, HashSet<string> items)
    {
        var count = items.Max(i => int.Parse(FormatItem().Match(i).Groups[1].Value, CultureInfo.InvariantCulture)) + 1;
        try
        {
            _ = string.Format(CultureInfo.InvariantCulture, text, Enumerable.Repeat<object?>(0, count).ToArray());
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    /// <summary>A catalogue's strings; a key twice, a value that isn't a string or JSON that doesn't parse is a problem.</summary>
    private static Dictionary<string, string> Strings(string json, out List<string> problems)
    {
        problems = [];
        var strings = new Dictionary<string, string>(StringComparer.Ordinal);
        try
        {
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                problems.Add("isn't a JSON object of \"key\": \"text\"");
                return strings;
            }

            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (property.Value.ValueKind != JsonValueKind.String)
                {
                    problems.Add($"\"{property.Name}\" isn't a string");
                }
                else if (!strings.TryAdd(property.Name, property.Value.GetString()!))
                {
                    problems.Add($"\"{property.Name}\" is there twice");
                }
            }
        }
        catch (JsonException ex)
        {
            problems.Add($"isn't valid JSON ({ex.Message}); the whole file would show in English");
        }

        return strings;
    }

    /// <summary>The translation without the keys its English no longer has, in its own order; null when none.</summary>
    private static string? RemoveObsoleteKeys(string json, Dictionary<string, string> english)
    {
        if (JsonNode.Parse(json) is not JsonObject translation)
        {
            return null;
        }

        var obsolete = translation.Select(p => p.Key).Where(k => !english.ContainsKey(k)).ToList();
        foreach (var key in obsolete)
        {
            translation.Remove(key);
        }

        return obsolete.Count == 0 ? null : translation.ToJsonString(s_catalogJson).Replace("\r\n", "\n", StringComparison.Ordinal) + "\n";
    }

    private static readonly Dictionary<string, string> s_english = new(StringComparer.Ordinal)
    {
        ["language.name"] = "English",
        ["saved"] = "Saved {0} of {1} files",
        ["size"] = "{0:N0} bytes",
        ["menu.file"] = "_File",
        ["jdk"] = "Empty: JAVA_HOME",
        ["bell"] = "$(bell) Notifications",
        ["example"] = """Add { "debug.inlineValues": false }""",
    };

    [Fact]
    public void A_good_translation_passes()
    {
        const string Italian = """
            {
              "language.name": "Italiano",
              "saved": "{1} file, {0} salvati",
              "size": "{0:N0} byte",
              "menu.file": "_File",
              "jdk": "Vuoto: JAVA_HOME",
              "bell": "$(bell) Notifiche",
              "example": "Aggiungi { \"debug.inlineValues\": false }"
            }
            """;
        Assert.Empty(Problems("it", Italian, s_english));
        Assert.Empty(Problems("pt-BR", """{ "language.name": "Português (Brasil)", "saved": "" }""", s_english)); // empty: untranslated
        Assert.Empty(Problems("zh-Hans", """{ "language.name": "中文(简体)" }""", s_english));
    }

    [Theory]
    [InlineData("saved", "Salvati {0} file", "placeholders {0} instead of {0} {1}")]
    [InlineData("saved", "Salvati {0} di {2} file", "placeholders {0} {2} instead of {0} {1}")]
    [InlineData("saved", "Salvati {0} di {1} file }", "isn't a valid pattern")]
    [InlineData("size", "{0} byte", "placeholders {0} instead of {0:N0}")]
    [InlineData("menu.file", "File", "0 underscores instead of 1")]
    [InlineData("menu.file", "File_", "ends with _")]
    [InlineData("jdk", "Vuoto: JAVA HOME", "0 underscores instead of 1")]
    [InlineData("bell", "$(campana) Notifiche", "tokens $(campana) instead of $(bell)")]
    public void A_translation_that_loses_a_placeholder_token_or_access_key_fails(string key, string translation, string problem)
    {
        var problems = Problems("it", JsonSerializer.Serialize(new Dictionary<string, string> { [key] = translation }), s_english);
        Assert.Contains(problems, p => p.Contains(problem, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("it", """{ "removed": "Rimosso" }""", "\"removed\" isn't in the English")]
    [InlineData("it", """{ "saved": 3 }""", "\"saved\" isn't a string")]
    [InlineData("it", """{ "saved": "{0} {1}", "saved": "{1} {0}" }""", "\"saved\" is there twice")]
    [InlineData("it", """{ "saved": "{0} {1}" """, "isn't valid JSON")]
    [InlineData("Italian", "{}", "isn't a translation's locale")]
    [InlineData("it_IT", "{}", "isn't a translation's locale")]
    [InlineData("en", "{}", "isn't a translation's locale")]
    public void A_broken_catalogue_fails(string locale, string json, string problem) =>
        Assert.Contains(Problems(locale, json, s_english), p => p.Contains(problem, StringComparison.Ordinal));

    [Fact]
    public void Updating_removes_the_keys_the_english_no_longer_has()
    {
        var pruned = RemoveObsoleteKeys("""{ "size": "{0:N0} byte", "removed": "Rimosso", "menu.file": "_File" }""", s_english);
        Assert.Equal("{\n  \"size\": \"{0:N0} byte\",\n  \"menu.file\": \"_File\"\n}\n", pruned);
        Assert.Null(RemoveObsoleteKeys("""{ "size": "{0:N0} byte" }""", s_english));
    }
}
