using System.Reflection;
using System.Text.Json.Nodes;

namespace Codalus.Tests;

/// <summary>
/// Pins the repository's SDK (the <c>sdk</c> section of its <c>global.json</c>) above fixtures copied out of the
/// repository. Such a copy otherwise gets the newest SDK installed, a preview included. The regular fixtures stay on
/// the SDK the repository builds with, and samples/Net11 brings its own <c>global.json</c> for .NET 11 (M30).
/// </summary>
internal static class FixtureSdk
{
    private static readonly Lazy<string> s_globalJson = new(() =>
    {
        var repo = typeof(FixtureSdk).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == "CodalusRepoRoot").Value!;
        var sdk = JsonNode.Parse(File.ReadAllText(Path.Combine(repo, "global.json")))!["sdk"]!.DeepClone();
        return new JsonObject { ["sdk"] = sdk }.ToJsonString() + "\n";
    });

    /// <summary>Writes the pin into <paramref name="root"/>, the folder above the copied fixtures.</summary>
    public static void Pin(string root)
    {
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root, "global.json"), s_globalJson.Value);
    }

    /// <summary>
    /// Adds the pin to a fixture's own <c>global.json</c> (one that sets only the test runner, say), which would otherwise
    /// hide the pin above it.
    /// </summary>
    public static void PinInto(string globalJson)
    {
        var json = JsonNode.Parse(File.ReadAllText(globalJson))!.AsObject();
        json["sdk"] = JsonNode.Parse(s_globalJson.Value)!["sdk"]!.DeepClone();
        File.WriteAllText(globalJson, json.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }) + "\n");
    }
}
