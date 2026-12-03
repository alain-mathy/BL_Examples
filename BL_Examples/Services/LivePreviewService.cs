using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Components.QuickGrid;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Razor.Language;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Razor;
using System.ComponentModel.DataAnnotations;
using System.Runtime.Loader;
using System.Text.RegularExpressions;

namespace BL_Examples.Services
{
    public class LivePreviewService
    {
        private readonly List<MetadataReference> _references;
        private readonly IReadOnlyList<TagHelperDescriptor> _tagHelpers;
        private readonly RazorSourceDocument _importsDoc;
        private readonly RazorConfiguration _blazorConfig;

        public LivePreviewService()
        {
            _blazorConfig = RazorConfiguration.Create(
                RazorLanguageVersion.Latest,
                "MVC-3.0",
                Array.Empty<RazorExtension>());

            _ = typeof(QuickGrid<>).Assembly;
            _ = typeof(RequiredAttribute).Assembly;
            _ = typeof(InputFileChangeEventArgs).Assembly;
            _ = typeof(RenderMode).Assembly;

            _references = AppDomain.CurrentDomain.GetAssemblies()
                .Where(a => !a.IsDynamic && !string.IsNullOrEmpty(a.Location))
                .Select(a => MetadataReference.CreateFromFile(a.Location))
                .Cast<MetadataReference>()
                .ToList();

            var globalImports = """
            @using System
            @using System.Collections.Generic
            @using System.Linq
            @using System.Threading.Tasks
            @using System.ComponentModel.DataAnnotations
            @using Microsoft.AspNetCore.Components
            @using Microsoft.AspNetCore.Components.Forms
            @using Microsoft.AspNetCore.Components.Routing
            @using Microsoft.AspNetCore.Components.Web
            @using Microsoft.AspNetCore.Components.QuickGrid
            @using Microsoft.JSInterop
            @using BL_Examples
            @using BL_Examples.Components
            @using BL_Examples.Components.Layout
            """;
            _importsDoc = RazorSourceDocument.Create(globalImports, "_Imports.razor");

            var discoveryEngine = RazorProjectEngine.Create(
                _blazorConfig,
                RazorProjectFileSystem.Create("."),
                builder =>
                {
                    builder.Features.Add(new CompilationTagHelperFeature());
                    builder.Features.Add(new DefaultMetadataReferenceFeature { References = _references });
                });

            _tagHelpers = discoveryEngine.EngineFeatures.OfType<ITagHelperFeature>().First().GetDescriptors();
        }

        public (Type? ComponentType, List<string> Errors) BuildFromHtml(string razorContent)
        {
            var className = $"LiveComp_{Guid.NewGuid():N}";

            // Nettoie les directives incompatibles avec un sous-composant dynamique
            var cleanCode = Regex.Replace(razorContent, @"^\s*@(page|rendermode)\s+.*$", "", RegexOptions.Multiline);
            cleanCode = Regex.Replace(cleanCode, @"<PageTitle>.*?</PageTitle>", "", RegexOptions.Singleline);

            var engine = RazorProjectEngine.Create(
                _blazorConfig,
                RazorProjectFileSystem.Create("."),
                builder =>
                {
                    builder.SetNamespace("BL_Examples.Live");
                    builder.ConfigureClass((doc, node) => node.ClassName = className);
                });

            var sourceDoc = RazorSourceDocument.Create(cleanCode, $"{className}.razor");
            var codeDoc = engine.Process(
                sourceDoc,
                FileKinds.Component,
                importSources: [_importsDoc],
                tagHelpers: _tagHelpers);

            var csharpCode = codeDoc.GetCSharpDocument().GeneratedCode;
            var tree = CSharpSyntaxTree.ParseText(csharpCode);

            var compilation = CSharpCompilation.Create(
                $"LiveAsm_{Guid.NewGuid():N}",
                [tree],
                _references,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

            using var ms = new MemoryStream();
            var result = compilation.Emit(ms);

            if (!result.Success)
            {
                var errors = result.Diagnostics
                    .Where(d => d.Severity == DiagnosticSeverity.Error)
                    .Select(d => d.GetMessage())
                    .Distinct()
                    .ToList();
                return (null, errors);
            }

            ms.Seek(0, SeekOrigin.Begin);
            var asm = AssemblyLoadContext.Default.LoadFromStream(ms);
            return (asm.GetType($"BL_Examples.Live.{className}"), []);
        }
    }
}
