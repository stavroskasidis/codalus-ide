using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Codalus.LanguageServices.Host;

/// <summary>
/// A project's <see cref="DiagnosticSuppressor"/>s over the compiler's warnings, as the build applies them (#659):
/// EF Core's hides <c>CS8618</c> on a context's <c>DbSet</c> properties, xUnit's and NUnit's hide others. Roslyn runs
/// suppressors over what analyzers report, and over the compiler's diagnostics only where it gets them all at once
/// (<see cref="CompilationWithAnalyzers.GetAllDiagnosticsAsync(CancellationToken)"/>); for one document, the compiler's
/// own analyzer (the one Roslyn's IDE runs for them) reports them among the analyzers, where the suppressors see them.
/// </summary>
internal static class Suppressors
{
    private static readonly ConcurrentDictionary<string, DiagnosticAnalyzer?> s_compiler = new(StringComparer.Ordinal);

    /// <summary>The project's suppressors.</summary>
    public static ImmutableArray<DiagnosticSuppressor> Of(Project project) =>
        [.. project.AnalyzerReferences.SelectMany(r => r.GetAnalyzers(project.Language)).OfType<DiagnosticSuppressor>()];

    /// <summary>Whether <paramref name="suppressors"/> may hide one of <paramref name="diagnostics"/> (each names the ids it hides).</summary>
    public static bool MayHide(ImmutableArray<DiagnosticSuppressor> suppressors, IEnumerable<Diagnostic> diagnostics)
    {
        if (suppressors.IsEmpty)
        {
            return false;
        }

        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var suppressor in suppressors)
        {
            try
            {
                ids.UnionWith(suppressor.SupportedSuppressions.Select(s => s.SuppressedDiagnosticId));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                // A broken suppressor hides nothing here; running it reports its failure where analyzers' failures go.
            }
        }

        return ids.Count > 0 && diagnostics.Any(d => !d.IsSuppressed && ids.Contains(d.Id));
    }

    /// <summary>
    /// The compiler's analyzer for <paramref name="language"/> (internal to Roslyn, created the way the Features
    /// assemblies' analyzers are, <see cref="Features.ProviderCatalog"/>); null where this Roslyn has none.
    /// </summary>
    public static DiagnosticAnalyzer? CompilerAnalyzer(string language) => s_compiler.GetOrAdd(language, static l => l switch
    {
        LanguageNames.CSharp => Create(typeof(CSharpCompilation).Assembly, "Microsoft.CodeAnalysis.Diagnostics.CSharp.CSharpCompilerDiagnosticAnalyzer"),
        LanguageNames.VisualBasic => Create(typeof(Microsoft.CodeAnalysis.VisualBasic.VisualBasicCompilation).Assembly, "Microsoft.CodeAnalysis.Diagnostics.VisualBasic.VisualBasicCompilerDiagnosticAnalyzer"),
        _ => null,
    });

    /// <summary>Whether <paramref name="analyzers"/> report the compiler's diagnostics (it has <see cref="CompilerAnalyzer"/>).</summary>
    public static bool ReportsCompilerDiagnostics(CompilationWithAnalyzers analyzers) =>
        CompilerAnalyzer(analyzers.Compilation.Language) is { } compiler && analyzers.Analyzers.Contains(compiler);

    private static DiagnosticAnalyzer? Create(Assembly assembly, string name)
    {
        try
        {
            return assembly.GetType(name) is { } type && !type.IsAbstract && typeof(DiagnosticAnalyzer).IsAssignableFrom(type)
                ? Activator.CreateInstance(type, nonPublic: true) as DiagnosticAnalyzer
                : null;
        }
        catch (Exception ex) when (ex is MissingMethodException or TargetInvocationException or MemberAccessException)
        {
            return null;
        }
    }
}
