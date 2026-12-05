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

    /// <summary>
    /// The project's suppressors that may hide a compiler diagnostic. Every .NET project has one that hides only an
    /// analyzer's (the runtime's interop generator, <c>CA1822</c>), as ASP.NET Core's hide the trimming analyzer's: where
    /// no analyzer runs they hide nothing, and the passes that run them for the compiler's diagnostics cost a bind.
    /// </summary>
    public static ImmutableArray<DiagnosticSuppressor> Of(Project project) =>
        [.. project.AnalyzerReferences.SelectMany(r => r.GetAnalyzers(project.Language)).OfType<DiagnosticSuppressor>().Where(s => HidesCompilerDiagnostics(s, project.Language))];

    /// <summary>Whether <paramref name="suppressor"/> names a compiler diagnostic of <paramref name="language"/>.</summary>
    public static bool HidesCompilerDiagnostics(DiagnosticSuppressor suppressor, string language)
    {
        try
        {
            return suppressor.SupportedSuppressions.Any(s => IsCompilerId(s.SuppressedDiagnosticId, language));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return false; // a broken suppressor hides nothing here (HiddenIds)
        }
    }

    /// <summary>Whether <paramref name="id"/> is a compiler diagnostic's of <paramref name="language"/>: <c>CS8618</c>, <c>BC42024</c>.</summary>
    public static bool IsCompilerId(string? id, string language) =>
        language switch
        {
            LanguageNames.CSharp => "CS",
            LanguageNames.VisualBasic => "BC",
            _ => null,
        } is { } prefix
        && id is { Length: > 2 }
        && id.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
        && !id.AsSpan(2).ContainsAnyExceptInRange('0', '9');

    /// <summary>The ids of the diagnostics <paramref name="suppressors"/> may hide (each names them).</summary>
    public static HashSet<string> HiddenIds(ImmutableArray<DiagnosticSuppressor> suppressors)
    {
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

        return ids;
    }

    /// <summary>
    /// A document's compiler diagnostics (<paramref name="diagnostics"/>, from its semantic model, in
    /// <paramref name="span"/>) without those the project's suppressors hide. Only where one of them has an id a
    /// suppressor names does the compiler's analyzer run in <paramref name="analyzers"/> (a compilation with analyzers
    /// that has it, created on first use); a diagnostic with such an id stays where that analyzer reports it too, after
    /// the suppressors. The rest stay as they are: the analyzer reports neither unnecessary usings (<c>CS8019</c>) nor
    /// what the compiler finds only for a whole compilation (unused fields, <c>CS0169</c>…).
    /// </summary>
    public static async Task<List<Diagnostic>> WithoutSuppressedAsync(List<Diagnostic> diagnostics, ImmutableArray<DiagnosticSuppressor> suppressors,
        Func<CompilationWithAnalyzers?> analyzers, SemanticModel model, Microsoft.CodeAnalysis.Text.TextSpan? span, CancellationToken cancellationToken)
    {
        if (suppressors.IsEmpty || HiddenIds(suppressors) is not { Count: > 0 } ids || !diagnostics.Any(d => !d.IsSuppressed && ids.Contains(d.Id))
            || CompilerAnalyzer(model.Language) is not { } compiler || analyzers() is not { } suppressing || !suppressing.Analyzers.Contains(compiler))
        {
            return diagnostics;
        }

        ImmutableArray<DiagnosticAnalyzer> only = [compiler];
        var kept = (await suppressing.GetAnalyzerSyntaxDiagnosticsAsync(model.SyntaxTree, span, only, cancellationToken).ConfigureAwait(false))
            .Concat(await suppressing.GetAnalyzerSemanticDiagnosticsAsync(model, span, only, cancellationToken).ConfigureAwait(false))
            .Where(d => ids.Contains(d.Id))
            .Select(d => (d.Id, d.Location.SourceSpan))
            .ToHashSet();
        return [.. diagnostics.Where(d => !ids.Contains(d.Id) || kept.Contains((d.Id, d.Location.SourceSpan)))];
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
