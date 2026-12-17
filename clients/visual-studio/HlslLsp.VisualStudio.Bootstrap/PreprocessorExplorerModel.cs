using System;
using System.Text.Json.Serialization;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace HlslLsp.VisualStudio.Bootstrap;

public sealed class PreprocessorExplorerModel
{
    [JsonPropertyName("context")]
    public EffectiveShaderContextModel Context { get; set; }

    [JsonPropertyName("rootUri")]
    public string RootUri { get; set; }

    [JsonPropertyName("files")]
    public IReadOnlyList<PreprocessorFileModel> Files { get; set; } =
        Array.Empty<PreprocessorFileModel>();

    [JsonPropertyName("skippedRegions")]
    public IReadOnlyList<PreprocessorSkippedRegionModel> SkippedRegions { get; set; } =
        Array.Empty<PreprocessorSkippedRegionModel>();

    [JsonPropertyName("macros")]
    public IReadOnlyList<PreprocessorMacroModel> Macros { get; set; } =
        Array.Empty<PreprocessorMacroModel>();

    [JsonPropertyName("settings")]
    public IReadOnlyList<PreprocessorSettingModel> Settings { get; set; } =
        Array.Empty<PreprocessorSettingModel>();

    [JsonPropertyName("compilerAnalysis")]
    public PreprocessorCompilerAnalysisModel CompilerAnalysis { get; set; } =
        new PreprocessorCompilerAnalysisModel();

    [JsonPropertyName("diagnostics")]
    public IReadOnlyList<string> Diagnostics { get; set; } =
        Array.Empty<string>();
}

public sealed class PreprocessorCompilerAnalysisModel
{
    [JsonPropertyName("skippedRegions")]
    public PreprocessorAnalysisCapabilityModel SkippedRegions { get; set; } =
        new PreprocessorAnalysisCapabilityModel();

    [JsonPropertyName("compilerMacros")]
    public PreprocessorAnalysisCapabilityModel CompilerMacros { get; set; } =
        new PreprocessorAnalysisCapabilityModel();
}

public sealed class PreprocessorAnalysisCapabilityModel
{
    [JsonPropertyName("available")]
    public bool Available { get; set; } = true;

    [JsonPropertyName("reason")]
    public string Reason { get; set; }
}

public sealed class PreprocessorFileModel
{
    [JsonPropertyName("uri")]
    public string Uri { get; set; }

    [JsonPropertyName("logicalPath")]
    public string LogicalPath { get; set; }

    [JsonPropertyName("physicalPath")]
    public string PhysicalPath { get; set; }

    // "open" or "disk".
    [JsonPropertyName("source")]
    public string Source { get; set; }

    [JsonPropertyName("includes")]
    public IReadOnlyList<PreprocessorIncludeModel> Includes { get; set; } =
        Array.Empty<PreprocessorIncludeModel>();
}

// The requested #include text and its own reported position within the
// owning file, exactly as the compiler's lexer/preprocessor state reports
// them against the current (possibly unsaved) document snapshot -- never
// derived by this client from source text.
public sealed class PreprocessorIncludeModel
{
    [JsonPropertyName("path")]
    public string Path { get; set; }

    [JsonPropertyName("line")]
    public long Line { get; set; }

    [JsonPropertyName("character")]
    public long Character { get; set; }

    // "quoted", "angled", or "macro".
    [JsonPropertyName("kind")]
    public string Kind { get; set; }

    // "resolved", "missing", "cyclic", or "dynamic".
    [JsonPropertyName("status")]
    public string Status { get; set; }

    // Populated only when the server was able to resolve a target file for
    // this include; null otherwise (e.g. Status == "missing" or
    // "dynamic"). Never guessed by this client from Path.
    [JsonPropertyName("resolvedUri")]
    public string ResolvedUri { get; set; }

    [JsonPropertyName("logicalPath")]
    public string LogicalPath { get; set; }

    // Populated only when a virtual-directory-mapping prefix (see the
    // virtualDirectoryMappings entry in PreprocessorSettingModel) was used
    // to resolve this include; null otherwise.
    [JsonPropertyName("mapping")]
    public string Mapping { get; set; }

    [JsonPropertyName("expandedPath")]
    public string ExpandedPath { get; set; }

    [JsonPropertyName("configurationMacro")]
    public string ConfigurationMacro { get; set; }

    [JsonPropertyName("configurationOrigin")]
    public string ConfigurationOrigin { get; set; }

    [JsonPropertyName("configurationOriginUri")]
    public string ConfigurationOriginUri { get; set; }
}

internal sealed class PreprocessorIncludePresentation
{
    public string TargetLabel { get; private set; }

    public string ResolvedUri { get; private set; }

    public string ExpandedPath { get; private set; }

    public string Mapping { get; private set; }

    public string ConfigurationOrigin { get; private set; }

    public string ConfigurationOriginUri { get; private set; }

    public static PreprocessorIncludePresentation Create(PreprocessorIncludeModel include)
    {
        if (include == null)
        {
            throw new ArgumentNullException(nameof(include));
        }
        return new PreprocessorIncludePresentation
        {
            TargetLabel = string.IsNullOrEmpty(include.ResolvedUri)
                ? "-"
                : include.LogicalPath ?? include.ResolvedUri,
            ResolvedUri = include.ResolvedUri,
            ExpandedPath = include.ExpandedPath,
            Mapping = include.Mapping,
            ConfigurationOrigin = include.ConfigurationOrigin,
            ConfigurationOriginUri = include.ConfigurationOriginUri,
        };
    }
}

public sealed class PreprocessorSkippedRegionModel
{
    [JsonPropertyName("uri")]
    public string Uri { get; set; }

    [JsonPropertyName("start")]
    public CompilationSourcePositionModel Start { get; set; }

    [JsonPropertyName("end")]
    public CompilationSourcePositionModel End { get; set; }
}

public sealed class PreprocessorMacroModel
{
    [JsonPropertyName("name")]
    public string Name { get; set; }

    [JsonPropertyName("value")]
    public string Value { get; set; }

    // "compiler" (defined by an actual #define the compiler evaluated) or
    // "configuration" (supplied via shadertoolsconfig.json or an editor
    // setting, with no single definition site in source text).
    [JsonPropertyName("source")]
    public string Source { get; set; }

    [JsonPropertyName("origin")]
    public string Origin { get; set; }

    [JsonPropertyName("originUri")]
    public string OriginUri { get; set; }

    // Populated only when Source == "compiler": the macro's own definition
    // site as reported by the compiler's preprocessor state. Never guessed
    // from Name when null.
    [JsonPropertyName("uri")]
    public string Uri { get; set; }

    [JsonPropertyName("line")]
    public long? Line { get; set; }

    [JsonPropertyName("character")]
    public long? Character { get; set; }
}

// Value mirrors whatever JSON shape the underlying setting has: a plain
// string/number/boolean for a scalar setting (languageVersion,
// targetProfile, entryPoint), a JSON array for a list setting
// (includeDirectories, additionalArguments), or a JSON object for a mapping
// setting (virtualDirectoryMappings). Kept as a raw JToken (rather than a
// strongly typed field) so the WPF presentation code can format whichever
// shape arrives without a bespoke converter per setting.
public sealed class PreprocessorSettingModel
{
    [JsonPropertyName("name")]
    public string Name { get; set; }

    [JsonPropertyName("value")]
    public JToken Value { get; set; }

    [JsonPropertyName("origin")]
    public string Origin { get; set; }

    [JsonPropertyName("originUri")]
    public string OriginUri { get; set; }
}

// The bridge decouples the WPF tool window (Bootstrap assembly) from the
// language client (Client assembly), mirroring CompilationInfoBridge and
// MemoryLayoutBridge. There is no hover trigger for this feature, so only a
// request handler is registered; presentation is driven entirely by the
// context command and its refresh hooks.
public static class PreprocessorExplorerBridge
{
    private static Func<Uri, CancellationToken, Task<PreprocessorExplorerModel>> request;

    public static void Register(
        Func<Uri, CancellationToken, Task<PreprocessorExplorerModel>> handler)
    {
        Volatile.Write(
            ref request,
            handler ?? throw new ArgumentNullException(nameof(handler)));
    }

    public static Task<PreprocessorExplorerModel> RequestAsync(
        Uri uri,
        CancellationToken cancellationToken)
    {
        var handler = Volatile.Read(ref request);
        return handler == null
            ? Task.FromResult<PreprocessorExplorerModel>(null)
            : handler(uri, cancellationToken);
    }
}
