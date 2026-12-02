using System.Globalization;
using System.Text.Json;
using Codalus.Workbench.Commands;
using Codalus.Workbench.Localization;

namespace Codalus.Workbench.Settings;

public enum SettingType
{
    String,
    Boolean,
    Integer,
    Number,
    StringArray,

    /// <summary>A JSON object (M23a: the color customizations), edited as JSON.</summary>
    Object,
}

public static class SettingTypes
{
    /// <summary>Maps a manifest type name (JSON Schema subset) to <see cref="SettingType"/>.</summary>
    public static SettingType? Parse(string? name) => name switch
    {
        "string" => SettingType.String,
        "boolean" => SettingType.Boolean,
        "integer" => SettingType.Integer,
        "number" => SettingType.Number,
        "string[]" or "array" => SettingType.StringArray,
        "object" => SettingType.Object,
        _ => null,
    };
}

/// <summary>What a path setting's Browse button asks for (<see cref="SettingDescriptor.Browse"/>).</summary>
public enum SettingBrowse
{
    /// <summary>Not a path: no Browse button.</summary>
    None,

    /// <summary>An existing folder.</summary>
    Folder,

    /// <summary>An existing file.</summary>
    File,
}

public enum SettingScope
{
    /// <summary>Only in the user's settings.json.</summary>
    User,

    /// <summary>In user settings, overridable per workspace (.codalus/settings.json).</summary>
    Workspace,
}

/// <summary>
/// The schema of one setting (ADR 0003, a JSON-Schema subset). Settings are flat, dotted keys such as
/// <c>workbench.colorTheme</c>; the part before the last dot is the default category in the Settings UI.
/// </summary>
public sealed record SettingDescriptor(string Key, SettingType Type, JsonElement Default, ContributionSource Source)
{
    public string? Title { get; init; }

    public string? Description { get; init; }

    public string? Category { get; init; }

    /// <summary>
    /// <see cref="Category"/> in the display language (the shell's settings, from the catalogue), which the Settings page
    /// shows. <see cref="Category"/> stays the name the category is known by, which places it in the Options tree.
    /// </summary>
    public string? CategoryTitle { get; init; }

    public IReadOnlyList<string>? Enum { get; init; }

    public IReadOnlyList<string>? EnumDescriptions { get; init; }

    /// <summary>
    /// What the Settings page's drop-down shows for each of <see cref="Enum"/>'s values instead of the value itself
    /// (<c>enumItemLabels</c> in VS Code), as given: names that read the same in every language, such as each display
    /// language named in itself.
    /// </summary>
    public IReadOnlyList<string>? EnumItemLabels { get; init; }

    /// <summary>
    /// False when the enum's names are found at run time and aren't text to translate (the terminal's shells, M23c):
    /// they stay as given, and the catalogue leaves them out.
    /// </summary>
    public bool TranslateEnumDescriptions { get; init; } = true;

    public double? Minimum { get; init; }

    public double? Maximum { get; init; }

    public SettingScope Scope { get; init; } = SettingScope.Workspace;

    public int Order { get; init; }

    /// <summary>The value is a path on this computer: the Settings UI puts a Browse button beside it (the maintainer's 0.5 review).</summary>
    public SettingBrowse Browse { get; init; }

    public string DisplayCategory => Category ?? (Key.LastIndexOf('.') is var i and > 0 ? Key[..i] : "General");

    /// <summary>The category as the Settings page shows it: <see cref="CategoryTitle"/>, else <see cref="DisplayCategory"/>.</summary>
    public string DisplayCategoryTitle => CategoryTitle ?? DisplayCategory;

    public string DisplayTitle => Title ?? Humanize(Key[(Key.LastIndexOf('.') + 1)..]);

    public static SettingDescriptor Create(string key, string defaultJson, SettingType type, ContributionSource source)
    {
        using var doc = JsonDocument.Parse(defaultJson);
        return new SettingDescriptor(key, type, doc.RootElement.Clone(), source);
    }

    /// <summary>Checks a value against the type, enum and range; returns null when valid.</summary>
    public string? Validate(JsonElement value)
    {
        switch (Type)
        {
            case SettingType.Boolean when value.ValueKind is not (JsonValueKind.True or JsonValueKind.False):
                return Localizer.Get("msg.settingDescriptor.expectedBoolean", "Expected true or false.");
            case SettingType.String when value.ValueKind != JsonValueKind.String:
                return Localizer.Get("msg.settingDescriptor.expectedString", "Expected a string.");
            case SettingType.String when Enum is { Count: > 0 } && !Enum.Contains(value.GetString()!):
                return Localizer.Format("msg.settingDescriptor.expectedOneOf", "Expected one of: {0}.", string.Join(", ", Enum));
            case SettingType.Integer when value.ValueKind != JsonValueKind.Number || !value.TryGetInt64(out _):
                return Localizer.Get("msg.settingDescriptor.expectedInteger", "Expected an integer.");
            case SettingType.Number when value.ValueKind != JsonValueKind.Number:
                return Localizer.Get("msg.settingDescriptor.expectedNumber", "Expected a number.");
            case SettingType.StringArray when value.ValueKind != JsonValueKind.Array || value.EnumerateArray().Any(e => e.ValueKind != JsonValueKind.String):
                return Localizer.Get("msg.settingDescriptor.expectedStringArray", "Expected an array of strings.");
            case SettingType.Object when value.ValueKind != JsonValueKind.Object:
                return Localizer.Get("msg.settingDescriptor.expectedObject", "Expected an object.");
        }

        if (Type is SettingType.Integer or SettingType.Number)
        {
            var number = value.GetDouble();
            if (Minimum is { } min && number < min)
            {
                return Localizer.Format("msg.settingDescriptor.atLeast", "Must be at least {0}.", min.ToString(CultureInfo.InvariantCulture));
            }

            if (Maximum is { } max && number > max)
            {
                return Localizer.Format("msg.settingDescriptor.atMost", "Must be at most {0}.", max.ToString(CultureInfo.InvariantCulture));
            }
        }

        return null;
    }

    private static string Humanize(string name)
    {
        if (name.Length == 0)
        {
            return name;
        }

        var sb = new System.Text.StringBuilder();
        sb.Append(char.ToUpperInvariant(name[0]));
        for (var i = 1; i < name.Length; i++)
        {
            if (char.IsUpper(name[i]) && !char.IsUpper(name[i - 1]))
            {
                sb.Append(' ');
            }

            sb.Append(name[i]);
        }

        return sb.ToString();
    }
}
