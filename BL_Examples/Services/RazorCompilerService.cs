using Microsoft.AspNetCore.Components.QuickGrid;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Razor.Language;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Razor;
using Microsoft.CodeAnalysis.Text;
using System.ComponentModel.DataAnnotations;
using System.Reflection;
using System.Runtime.Loader;
using System.Text;
using System.Text.RegularExpressions;

namespace BL_Examples.Services
{
    public class RazorCompilerService
    {
        private readonly List<MetadataReference> _references;
        private readonly ISourceGenerator _razorGenerator;

        public RazorCompilerService()
        {
            // 1. Force le chargement des assemblies nécessaires
            _ = typeof(QuickGrid<>).Assembly;
            _ = typeof(RequiredAttribute).Assembly;
            _ = typeof(RenderMode).Assembly;

            _references = AppDomain.CurrentDomain.GetAssemblies()
                .Where(a => !a.IsDynamic && !string.IsNullOrEmpty(a.Location))
                .Select(a => MetadataReference.CreateFromFile(a.Location))
                .Cast<MetadataReference>()
                .ToList();

            // 2. Localise automatiquement Microsoft.NET.Sdk.Razor.SourceGenerators.dll dans C:\Program Files\dotnet\sdk
            var runtimeDir = System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory();
            var dotnetRoot = Directory.GetParent(runtimeDir)!.Parent!.Parent!.Parent!.FullName;
            var sdkFolder = Path.Combine(dotnetRoot, "sdk");

            var generatorDll = Directory.GetFiles(sdkFolder, "Microsoft.NET.Sdk.Razor.SourceGenerators.dll", SearchOption.AllDirectories)
                .OrderByDescending(f => f)
                .First();

            var generatorAssembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(generatorDll);
            var generatorType = generatorAssembly.GetTypes()
                .First(t => typeof(IIncrementalGenerator).IsAssignableFrom(t) || typeof(ISourceGenerator).IsAssignableFrom(t));

            var instance = Activator.CreateInstance(generatorType)!;
            _razorGenerator = instance is IIncrementalGenerator inc
                ? inc.AsSourceGenerator()
                : (ISourceGenerator)instance;
        }

        public (Type? ComponentType, List<string> Errors) Compile(string razorCode)
        {
            var nomClasse = $"DynamicComp_{Guid.NewGuid():N}";

            // Retire @rendermode et @page pour éviter tout conflit dans DynamicComponent
            var codeNettoye = Regex.Replace(razorCode, @"^\s*@(rendermode|page)\s+.*$", "", RegexOptions.Multiline);
            codeNettoye = Regex.Replace(codeNettoye, @"<PageTitle>.*?</PageTitle>", "", RegexOptions.Singleline);

            // Ajoute les @using globaux en tête du fichier
            var imports = """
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
                @using BL_Examples.Components.Pages

                """;

            var fullRazor = imports + codeNettoye;
            var filePath = Path.Combine(Path.GetTempPath(), $"{nomClasse}.razor");

            var additionalText = new InMemoryAdditionalText(filePath, fullRazor);
            var optionsProvider = new RazorAnalyzerConfigOptionsProvider(filePath, nomClasse);

            var baseCompilation = CSharpCompilation.Create(
                assemblyName: $"DynAsm_{Guid.NewGuid():N}",
                references: _references,
                options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

            // Exécute le générateur officiel Blazor
            GeneratorDriver driver = CSharpGeneratorDriver.Create(
                generators: [_razorGenerator],
                additionalTexts: [additionalText],
                parseOptions: (CSharpParseOptions)CSharpSyntaxTree.ParseText("").Options,
                optionsProvider: optionsProvider);

            driver = driver.RunGeneratorsAndUpdateCompilation(baseCompilation, out var outputCompilation, out var diagnostics);

            using var ms = new MemoryStream();
            var emitResult = outputCompilation.Emit(ms);

            if (!emitResult.Success)
            {
                var errors = emitResult.Diagnostics
                    .Concat(diagnostics)
                    .Where(d => d.Severity == DiagnosticSeverity.Error)
                    .Select(d => d.GetMessage())
                    .Distinct()
                    .ToList();
                return (null, errors);
            }

            ms.Seek(0, SeekOrigin.Begin);
            var assembly = AssemblyLoadContext.Default.LoadFromStream(ms);
            var componentType = assembly.GetType($"BL_Examples.Dynamic.{nomClasse}");

            return (componentType, []);
        }

        private sealed class InMemoryAdditionalText(string path, string text) : AdditionalText
        {
            public override string Path { get; } = path;
            public override SourceText GetText(CancellationToken cancellationToken = default) =>
                SourceText.From(text, Encoding.UTF8);
        }

        private sealed class RazorAnalyzerConfigOptionsProvider(string filePath, string className) : AnalyzerConfigOptionsProvider
        {
            public override AnalyzerConfigOptions GlobalOptions => new DictOptions(new Dictionary<string, string>
            {
                ["build_property.RootNamespace"] = "BL_Examples.Dynamic",
                ["build_property.RazorLangVersion"] = "Latest"
            });

            public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => DictOptions.Empty;

            public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) =>
                textFile.Path == filePath
                    ? new DictOptions(new Dictionary<string, string>
                    {
                        ["build_metadata.AdditionalFiles.TargetPath"] = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{className}.razor"))
                    })
                    : DictOptions.Empty;
        }

        private sealed class DictOptions(Dictionary<string, string> dict) : AnalyzerConfigOptions
        {
            public static readonly DictOptions Empty = new([]);
            public override bool TryGetValue(string key, out string value) => dict.TryGetValue(key, out value!);
        }
    }
}
