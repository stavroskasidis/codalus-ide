using System.Collections.Concurrent;
using Codalus.LanguageServices.Protocol;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Codalus.LanguageServices.Host.Tests;

/// <summary>
/// A project's diagnostic suppressor hides the compiler warnings it suppresses in the build on every path, with the
/// default analysis scope too (#659): EF Core's hides CS8618 on a context's <c>DbSet</c> properties. A suppressor like
/// it, compiled into a temp folder, and a project of one file.
/// </summary>
public sealed class DiagnosticSuppressorTests : IDisposable
{
    private const string Source = """
        #nullable enable
        using System.Text;

        namespace Contoso.Data;

        public class DbSet<T> { }

        public class Product { private int _unused; public string Name { get; set; } }

        public class ShopContext
        {
            public DbSet<Product> Products { get; set; }

            public int Count() { return 1; }
        }
        """;

    /// <summary>Suppresses CS8618 on a line that declares a <c>DbSet</c>, as EF Core's suppressor does.</summary>
    private const string Suppressor = """
        using System.Collections.Immutable;
        using Microsoft.CodeAnalysis;
        using Microsoft.CodeAnalysis.Diagnostics;

        [DiagnosticAnalyzer(LanguageNames.CSharp)]
        public sealed class DbSetSuppressor : DiagnosticSuppressor
        {
            private static readonly SuppressionDescriptor s_rule = new("TEST0001", "CS8618", "A context sets its DbSet properties.");

            public override ImmutableArray<SuppressionDescriptor> SupportedSuppressions => ImmutableArray.Create(s_rule);

            public override void ReportSuppressions(SuppressionAnalysisContext context)
            {
                foreach (var diagnostic in context.ReportedDiagnostics)
                {
                    if (diagnostic.Location.SourceTree is { } tree
                        && tree.GetText(context.CancellationToken).Lines.GetLineFromPosition(diagnostic.Location.SourceSpan.Start).ToString().Contains("DbSet<"))
                    {
                        context.ReportSuppression(Suppression.Create(s_rule, diagnostic));
                    }
                }
            }
        }
        """;

    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(60);

    private readonly string _root = Path.Combine(Codalus.Platform.RealPath.Resolve(Path.GetTempPath()), "codalus-suppressors-" + Guid.NewGuid().ToString("N"));
    private readonly ConcurrentDictionary<string, PublishDiagnosticsParams> _published = new(StringComparer.Ordinal);
    private readonly List<string> _log = [];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    /// <summary>The language service runs suppressors itself, in the compilation it has: Roslyn's way binds the project again.</summary>
    [Fact]
    public void This_Roslyn_runs_suppressors_in_the_compilation_the_service_has() => Assert.True(Suppressors.CanRunDirectly);

    /// <summary>Only an analyzer assembly that refers to suppressors is loaded to look for them: the SDK's code-quality rules aren't.</summary>
    [Fact]
    public void Only_assemblies_that_refer_to_suppressors_are_loaded_for_them()
    {
        var analyzer = Path.Combine(_root, "Suppressor.dll");
        Directory.CreateDirectory(_root);
        File.WriteAllBytes(analyzer, CompileSuppressor());
        Assert.True(Suppressors.RefersToSuppressor(analyzer));
        Assert.False(Suppressors.RefersToSuppressor(typeof(Uri).Assembly.Location));
    }

    // Each test runs suppressors directly (Suppressors.Without) and Roslyn's way, the fallback.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_background_pass_applies_suppressors_with_the_open_documents_scope(bool direct)
    {
        var (workspace, diagnostics, path) = Load(direct);
        using (workspace)
        using (diagnostics)
        {
            Assert.Equal(DiagnosticsService.ScopeOpenDocuments, diagnostics.AnalysisScope);
            await BackgroundPassAsync(diagnostics);
            var published = await PublishedAsync(path, p => p.Version is null);
            AssertSuppressed(published);

            // What the compiler reports only for the whole compilation stays.
            Assert.Contains(published.Diagnostics, d => d.Code == "CS0169");
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_open_document_and_its_code_fixes_apply_suppressors(bool direct)
    {
        var (workspace, diagnostics, path) = Load(direct);
        using (workspace)
        using (diagnostics)
        {
            workspace.Open(path, Source, 1);
            diagnostics.DocumentOpened(path);
            AssertSuppressed(await PublishedAsync(path, p => p.Version == 1));

            var document = workspace.CurrentSolution.Projects.SelectMany(p => p.Documents).Single(d => d.FilePath == path);
            var found = await diagnostics.DiagnosticsInSpanAsync(document, null, Ct);
            Assert.Single(found, d => d.Id == "CS8618" && !d.IsSuppressed);
            Assert.Contains("'Name'", found.Single(d => d.Id == "CS8618").GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);

            // The unnecessary using the compiler reports (it fades) stays: the compiler's analyzer doesn't report it.
            Assert.Contains(found, d => d.Id == "CS8019");

            // The light bulb on the DbSet's line: no fix for the suppressed warning.
            var text = await document.GetTextAsync(Ct);
            var line = text.Lines.Single(l => l.ToString().Contains("DbSet<Product>", StringComparison.Ordinal));
            Assert.DoesNotContain(await diagnostics.DiagnosticsInSpanAsync(document, line.Span, Ct), d => d.Id == "CS8618");
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_edit_inside_a_method_body_keeps_the_suppression(bool direct)
    {
        var (workspace, diagnostics, path) = Load(direct);
        using (workspace)
        using (diagnostics)
        {
            // The solution scope, whose full pass applied suppressors before: the partial pass after the edit didn't.
            diagnostics.AnalysisScope = DiagnosticsService.ScopeSolution;
            workspace.Open(path, Source, 1);
            await BackgroundPassAsync(diagnostics);

            // Only a method body changed: a partial pass, which applies the suppressor to the changed file.
            var line = Source.Split('\n').Select((text, i) => (text, i)).Single(l => l.text.Contains("return 1;", StringComparison.Ordinal));
            var column = line.text.IndexOf("1;", StringComparison.Ordinal);
            Assert.True(workspace.Change(path, 2, [new TextDocumentContentChangeEvent(new Protocol.Range(new Position(line.i, column), new Position(line.i, column + 1)), "2")]));
            await BackgroundPassAsync(diagnostics);

            // Closed, the document shows what the background pass found.
            _published.TryRemove(DocumentUris.FromPath(path), out _);
            diagnostics.DocumentClosed(path);
            var published = await PublishedAsync(path, p => p.Version is null);
            AssertSuppressed(published);
            Assert.Contains(published.Diagnostics, d => d.Code == "CS0169"); // carried over from the full pass
        }
    }

    [Theory]
    [InlineData("CS8618", LanguageNames.CSharp, true)]
    [InlineData("cs0169", LanguageNames.CSharp, true)]
    [InlineData("BC42024", LanguageNames.VisualBasic, true)]
    [InlineData("BC42024", LanguageNames.CSharp, false)]
    [InlineData("CA1822", LanguageNames.CSharp, false)] // the runtime's interop generator's, in every .NET project
    [InlineData("IL2026", LanguageNames.CSharp, false)] // ASP.NET Core's
    [InlineData("CSX123", LanguageNames.CSharp, false)]
    [InlineData("CS", LanguageNames.CSharp, false)]
    public void Only_suppressors_of_compiler_diagnostics_run_for_them(string id, string language, bool runs) =>
        Assert.Equal(runs, Suppressors.IsCompilerId(id, language));

    private static void AssertSuppressed(PublishDiagnosticsParams published)
    {
        // Product.Name keeps its warning: the suppressor hides only the DbSet's.
        var warnings = published.Diagnostics.Where(d => d.Code == "CS8618").ToList();
        Assert.Single(warnings);
        Assert.Contains("'Name'", warnings[0].Message, StringComparison.Ordinal);
    }

    private async Task BackgroundPassAsync(DiagnosticsService diagnostics)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Completed(int projects, int documents, bool finished) => done.TrySetResult();
        diagnostics.BackgroundPassCompleted += Completed;
        try
        {
            diagnostics.ScheduleBackground(TimeSpan.Zero);
            await done.Task.WaitAsync(s_timeout, Ct);
        }
        finally
        {
            diagnostics.BackgroundPassCompleted -= Completed;
        }
    }

    private async Task<PublishDiagnosticsParams> PublishedAsync(string path, Func<PublishDiagnosticsParams, bool> condition)
    {
        var uri = DocumentUris.FromPath(path);
        var deadline = DateTime.UtcNow + s_timeout;
        while (!(_published.TryGetValue(uri, out var published) && condition(published)))
        {
            Assert.True(DateTime.UtcNow < deadline, $"Nothing published for {path}. Log:\n{string.Join('\n', _log)}");
            await Task.Delay(50, Ct);
        }

        return _published[uri];
    }

    private (WorkspaceManager Workspace, DiagnosticsService Diagnostics, string Path) Load(bool direct)
    {
        var project = Path.Combine(_root, "Data");
        Directory.CreateDirectory(project);
        var path = Path.Combine(project, "ShopContext.cs");
        File.WriteAllText(path, Source);
        var analyzer = Path.Combine(_root, "analyzers", "Suppressor.dll");
        Directory.CreateDirectory(Path.GetDirectoryName(analyzer)!);
        File.WriteAllBytes(analyzer, CompileSuppressor());

        var framework = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Where(p => Path.GetFileName(p) is "System.Private.CoreLib.dll" or "System.Runtime.dll");
        var output = Path.Combine(project, "obj", "Data.dll");
        var data = new ProjectData(Path.Combine(project, "Data.csproj"), "Data", "C#", "net10.0",
            ["/target:library", "/nullable:enable", $"/out:{output}", .. framework.Select(p => $"/reference:{p}"), $"/analyzer:{analyzer}", "ShopContext.cs"],
            output, null);

        var workspace = new WorkspaceManager();
        workspace.UpdateProjects([data]);
        void Log(string line)
        {
            lock (_log)
            {
                _log.Add(line);
            }
        }

        var diagnostics = new DiagnosticsService(workspace, new AnalysisSolution(workspace, Log), p =>
        {
            _published[p.Uri] = p;
            return Task.CompletedTask;
        }, Log)
        {
            RunSuppressorsDirectly = direct,
        };
        return (workspace, diagnostics, path);
    }

    private static byte[] CompileSuppressor()
    {
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Where(p => Path.GetFileName(p) is "System.Private.CoreLib.dll" or "System.Runtime.dll" or "netstandard.dll" or "System.Collections.Immutable.dll")
            .Append(typeof(DiagnosticSuppressor).Assembly.Location)
            .Select(p => MetadataReference.CreateFromFile(p));
        var compilation = CSharpCompilation.Create("Suppressor", [CSharpSyntaxTree.ParseText(Suppressor)], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var stream = new MemoryStream();
        var result = compilation.Emit(stream);
        Assert.True(result.Success, string.Join("\n", result.Diagnostics));
        return stream.ToArray();
    }
}
