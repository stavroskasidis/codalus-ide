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
/// suppressors only in a <see cref="CompilationWithAnalyzers"/>, whose copy of the compilation binds the project again:
/// <see cref="Without"/> runs them itself over diagnostics the language service has (Roslyn's context for them has an
/// internal constructor), in the compilation that found them. Where this Roslyn's constructor differs, the callers fall
/// back to Roslyn's way: <see cref="CompilationWithAnalyzers.GetAllDiagnosticsAsync(CancellationToken)"/> for a
/// project, and for one document the compiler's own analyzer (the one Roslyn's IDE runs), which reports the compiler's
/// diagnostics among the analyzers', where the suppressors see them.
/// </summary>
internal static class Suppressors
{
    private static readonly ConcurrentDictionary<string, DiagnosticAnalyzer?> s_compiler = new(StringComparer.Ordinal);

    /// <summary>
    /// <see cref="SuppressionAnalysisContext"/>'s internal constructor: the compilation, its options, the diagnostics the
    /// suppressor may hide, where its suppressions go, which descriptors are its, and its semantic models.
    /// </summary>
    private static readonly ConstructorInfo? s_context = typeof(SuppressionAnalysisContext).GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null,
        [typeof(Compilation), typeof(AnalyzerOptions), typeof(ImmutableArray<Diagnostic>), typeof(Action<Suppression>), typeof(Func<SuppressionDescriptor, bool>),
         typeof(Func<SyntaxTree, SemanticModel>), typeof(CancellationToken)], null);

    /// <summary>Whether <see cref="Without"/> can run suppressors in this Roslyn (a test checks it does).</summary>
    public static bool CanRunDirectly => s_context is not null;

    /// <summary>
    /// The project's suppressors that may hide a compiler diagnostic. Every .NET project has one that hides only an
    /// analyzer's (the runtime's interop generator, <c>CA1822</c>), as ASP.NET Core's hide the trimming analyzer's: where
    /// no analyzer runs they hide nothing, and the passes that run them for the compiler's diagnostics cost a bind.
    /// </summary>
    public static ImmutableArray<DiagnosticSuppressor> Of(Project project) =>
        [.. project.AnalyzerReferences.Where(MayHaveSuppressors).SelectMany(r => r.GetAnalyzers(project.Language)).OfType<DiagnosticSuppressor>()
            .Where(s => HidesCompilerDiagnostics(s, project.Language))];

    /// <summary>
    /// Whether <paramref name="reference"/> may have a suppressor: an analyzer assembly that refers to
    /// <see cref="DiagnosticSuppressor"/> (read from its metadata). Loading one creates all its analyzers, and the
    /// background pass needs none of the SDK's code-quality rules' (about 270), which it didn't load before.
    /// </summary>
    private static bool MayHaveSuppressors(AnalyzerReference reference) =>
        reference is not AnalyzerFileReference { FullPath: { Length: > 0 } path } || RefersToSuppressor(path);

    private static readonly ConcurrentDictionary<(string Path, DateTime Written), bool> s_refersToSuppressor = new();

    /// <summary>Whether the assembly at <paramref name="path"/> refers to <see cref="DiagnosticSuppressor"/>; true where it can't be read.</summary>
    public static bool RefersToSuppressor(string path)
    {
        DateTime written;
        try
        {
            written = File.GetLastWriteTimeUtc(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return true;
        }

        return s_refersToSuppressor.GetOrAdd((path, written), static key =>
        {
            try
            {
                using var stream = File.OpenRead(key.Path);
                using var pe = new System.Reflection.PortableExecutable.PEReader(stream);
                if (!pe.HasMetadata)
                {
                    return false;
                }

                var metadata = System.Reflection.Metadata.PEReaderExtensions.GetMetadataReader(pe);
                return metadata.TypeReferences.Select(metadata.GetTypeReference).Any(t =>
                    metadata.StringComparer.Equals(t.Name, nameof(DiagnosticSuppressor))
                    && metadata.StringComparer.Equals(t.Namespace, "Microsoft.CodeAnalysis.Diagnostics"));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or BadImageFormatException or InvalidOperationException)
            {
                return true; // as before: Roslyn's loader reports what's wrong with it
            }
        });
    }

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
    /// <paramref name="diagnostics"/>, the compiler's in <paramref name="compilation"/>, without those
    /// <paramref name="suppressors"/> hide, as the build would: each suppressor sees the warnings it names, with
    /// semantic models from <paramref name="models"/>. Null where this Roslyn can't run them so
    /// (<see cref="CanRunDirectly"/>). A suppressor that fails hides nothing, and <paramref name="log"/> says why.
    /// </summary>
    public static List<Diagnostic>? Without(IReadOnlyList<Diagnostic> diagnostics, ImmutableArray<DiagnosticSuppressor> suppressors, Compilation compilation,
        AnalyzerOptions options, Func<SyntaxTree, SemanticModel> models, Action<string>? log, CancellationToken cancellationToken)
    {
        if (s_context is null)
        {
            return null;
        }

        var hidden = new HashSet<Diagnostic>();
        foreach (var suppressor in suppressors)
        {
            ImmutableArray<SuppressionDescriptor> descriptors;
            try
            {
                descriptors = suppressor.SupportedSuppressions;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                continue; // as HiddenIds
            }

            var ids = descriptors.Select(d => d.SuppressedDiagnosticId).ToHashSet(StringComparer.OrdinalIgnoreCase);

            // What Roslyn's driver lets a suppressor hide: a warning or less, configurable, not hidden already.
            ImmutableArray<Diagnostic> reported = [.. diagnostics.Where(d => ids.Contains(d.Id) && d.Severity != DiagnosticSeverity.Error && !d.IsSuppressed
                && !d.Descriptor.CustomTags.Contains(WellKnownDiagnosticTags.NotConfigurable) && !hidden.Contains(d))];
            if (reported.IsEmpty)
            {
                continue;
            }

            var found = new List<Diagnostic>();
            void Hide(Suppression suppression)
            {
                lock (found)
                {
                    found.Add(suppression.SuppressedDiagnostic);
                }
            }

            SuppressionAnalysisContext context;
            try
            {
                context = (SuppressionAnalysisContext)s_context.Invoke([compilation, options, reported, (Action<Suppression>)Hide,
                    (Func<SuppressionDescriptor, bool>)descriptors.Contains, models, cancellationToken]);
            }
            catch (Exception ex) when (ex is TargetInvocationException or ArgumentException or MemberAccessException)
            {
                return null; // the constructor isn't what it was: Roslyn's way
            }

            try
            {
                suppressor.ReportSuppressions(context);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                log?.Invoke($"Suppressor {suppressor.GetType().Name} failed: {ex.Message}");
                continue;
            }

            hidden.UnionWith(found);
        }

        return [.. diagnostics.Where(d => !hidden.Contains(d))];
    }

    /// <summary>
    /// A document's compiler diagnostics (<paramref name="diagnostics"/>, from its semantic model, in
    /// <paramref name="span"/>) without those the project's suppressors hide, where one of them has an id a suppressor
    /// names. <paramref name="direct"/>: by <see cref="Without"/>, in the model's compilation. Otherwise (or where
    /// <see cref="Without"/> can't) the compiler's analyzer runs in <paramref name="analyzers"/> (a compilation with
    /// analyzers that has it, created on first use); a diagnostic with such an id stays where that analyzer reports it
    /// too, after the suppressors. The rest stay as they are: the analyzer reports neither unnecessary usings
    /// (<c>CS8019</c>) nor what the compiler finds only for a whole compilation (unused fields, <c>CS0169</c>…).
    /// </summary>
    public static async Task<List<Diagnostic>> WithoutSuppressedAsync(List<Diagnostic> diagnostics, ImmutableArray<DiagnosticSuppressor> suppressors,
        Func<CompilationWithAnalyzers?> analyzers, SemanticModel model, AnalyzerOptions options, Microsoft.CodeAnalysis.Text.TextSpan? span, bool direct,
        Action<string>? log, CancellationToken cancellationToken)
    {
        if (suppressors.IsEmpty || HiddenIds(suppressors) is not { Count: > 0 } ids || !diagnostics.Any(d => !d.IsSuppressed && ids.Contains(d.Id)))
        {
            return diagnostics;
        }

        if (direct && Without(diagnostics, suppressors, model.Compilation, options, t => t == model.SyntaxTree ? model : model.Compilation.GetSemanticModel(t),
                log, cancellationToken) is { } filtered)
        {
            return filtered;
        }

        if (CompilerAnalyzer(model.Language) is not { } compiler || analyzers() is not { } suppressing || !suppressing.Analyzers.Contains(compiler))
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
