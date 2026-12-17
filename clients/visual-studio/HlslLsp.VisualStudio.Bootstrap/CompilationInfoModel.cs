using System;
using System.Text.Json.Serialization;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace HlslLsp.VisualStudio.Bootstrap;

public sealed class CompilationInfoModel
{
    [JsonPropertyName("compilerBackend")]
    public string CompilerBackend { get; set; } = "dxc";
    [JsonPropertyName("compilerRuntimePath")]
    public string CompilerRuntimePath { get; set; }
    [JsonPropertyName("context")]
    public EffectiveShaderContextModel Context { get; set; }

    [JsonPropertyName("entryPoint")]
    public string EntryPoint { get; set; }

    [JsonPropertyName("stage")]
    public string Stage { get; set; }

    [JsonPropertyName("targetProfile")]
    public string TargetProfile { get; set; }

    [JsonPropertyName("languageVersion")]
    public string LanguageVersion { get; set; }

    [JsonPropertyName("defines")]
    public IReadOnlyList<string> Defines { get; set; } =
        Array.Empty<string>();

    [JsonPropertyName("compilerArguments")]
    public IReadOnlyList<string> CompilerArguments { get; set; } =
        Array.Empty<string>();

    [JsonPropertyName("includeDirectories")]
    public IReadOnlyList<string> IncludeDirectories { get; set; } =
        Array.Empty<string>();

    [JsonPropertyName("resolvedIncludePaths")]
    public IReadOnlyList<string> ResolvedIncludePaths { get; set; } =
        Array.Empty<string>();

    [JsonPropertyName("activeVariant")]
    public string ActiveVariant { get; set; }

    [JsonPropertyName("success")]
    public bool Success { get; set; }

    [JsonPropertyName("diagnostics")]
    public IReadOnlyList<CompilationDiagnosticModel> Diagnostics { get; set; } =
        Array.Empty<CompilationDiagnosticModel>();

    [JsonPropertyName("output")]
    public CompilationOutputModel Output { get; set; }

    // Present exactly when Output is present (both reflect "a compiled
    // object exists to describe"): null only when compilation produced no
    // output at all (for example, a failed compilation). See
    // CompilationDisassemblyModel for the available/unavailable/truncated
    // shape.
    [JsonPropertyName("disassembly")]
    public CompilationDisassemblyModel Disassembly { get; set; }

    [JsonPropertyName("reflection")]
    public CompilationReflectionModel Reflection { get; set; }

    // Present whenever compilation produced any output at all, for both
    // DXIL and SPIR-V output; SPIR-V is represented via
    // Availability == "notApplicable" rather than this being null. Null
    // only when there is no output (for example, a failed compilation).
    // See RootSignatureInfoModel.Availability for the distinct
    // absent/notApplicable/presentDetailsUnavailable/present states.
    [JsonPropertyName("rootSignature")]
    public RootSignatureInfoModel RootSignature { get; set; }

    // Non-null whenever RootSignature is non-null: unconditionally for
    // SPIR-V output, and for DXIL output regardless of whether reflection
    // metadata itself is available. When DXIL reflection is unavailable
    // (for example, no root signature, or the reflected resource list
    // needed to compare against a present root signature could not be
    // obtained), Status reads "unknown" with an explanation rather than
    // this field being null -- reporting null compatibility while a root
    // signature is present would risk treating an unanalyzed result as
    // compatible. Both RootSignature and Compatibility are null only when
    // compilation produced no output at all (for example, a failed
    // compilation). Never treat a null value as "compatible".
    [JsonPropertyName("compatibility")]
    public CompilationCompatibilityModel Compatibility { get; set; }
}

public sealed class CompilationDiagnosticModel
{
    [JsonPropertyName("severity")]
    public string Severity { get; set; }

    [JsonPropertyName("message")]
    public string Message { get; set; }

    [JsonPropertyName("path")]
    public string Path { get; set; }

    [JsonPropertyName("line")]
    public long Line { get; set; }

    [JsonPropertyName("column")]
    public long Column { get; set; }
}

public sealed class CompilationOutputModel
{
    [JsonPropertyName("type")]
    public string Type { get; set; }

    [JsonPropertyName("size")]
    public long Size { get; set; }
}

// Text emitted by DXC's own disassembler for the compiled object (see
// docs/compilation-info.md). The server bounds retained text to 4 MiB, so
// Text may be shorter than OriginalSize reports; Truncated says so
// explicitly rather than leaving a client to compare the two sizes itself.
// Never decoded, reconstructed, or annotated beyond that by this client.
public sealed class CompilationDisassemblyModel
{
    [JsonPropertyName("available")]
    public bool Available { get; set; }

    [JsonPropertyName("text")]
    public string Text { get; set; }

    [JsonPropertyName("unavailableReason")]
    public string UnavailableReason { get; set; }

    [JsonPropertyName("truncated")]
    public bool Truncated { get; set; }

    [JsonPropertyName("originalSize")]
    public long OriginalSize { get; set; }

    [JsonPropertyName("displayedSize")]
    public long DisplayedSize { get; set; }

    // "dxil" or "spirv", matching CompilationOutputModel.Type.
    [JsonPropertyName("format")]
    public string Format { get; set; }
}

public sealed class CompilationSignatureParameterModel
{
    [JsonPropertyName("semanticName")]
    public string SemanticName { get; set; }

    [JsonPropertyName("semanticIndex")]
    public long SemanticIndex { get; set; }

    [JsonPropertyName("register")]
    public long Register { get; set; }

    [JsonPropertyName("systemValue")]
    public string SystemValue { get; set; }

    [JsonPropertyName("componentType")]
    public string ComponentType { get; set; }

    [JsonPropertyName("mask")]
    public long Mask { get; set; }

    [JsonPropertyName("readWriteMask")]
    public long ReadWriteMask { get; set; }

    [JsonPropertyName("stream")]
    public long Stream { get; set; }
}

// The register class a resource binds through: "cbv", "srv", "uav",
// "sampler", or "unknown". Kept as a raw string (rather than a C# enum) so
// an unrecognized future value from the server never fails deserialization.
public sealed class CompilationResourceBindingModel
{
    [JsonPropertyName("name")]
    public string Name { get; set; }

    [JsonPropertyName("type")]
    public string Type { get; set; }

    [JsonPropertyName("bindPoint")]
    public long BindPoint { get; set; }

    [JsonPropertyName("bindCount")]
    public long BindCount { get; set; }

    [JsonPropertyName("space")]
    public long Space { get; set; }

    [JsonPropertyName("dimension")]
    public string Dimension { get; set; }

    [JsonPropertyName("returnType")]
    public string ReturnType { get; set; }

    [JsonPropertyName("registerClass")]
    public string RegisterClass { get; set; }

    [JsonPropertyName("rawFlags")]
    public long RawFlags { get; set; }

    [JsonPropertyName("rangeId")]
    public long? RangeId { get; set; }

    // Reused by the compiler for structured-buffer byte stride on
    // SIT_STRUCTURED/SIT_UAV_RWSTRUCTURED* resources; 0xFFFFFFFF ("not
    // applicable") for ordinary non-multisampled textures. Passed through
    // unchanged; do not infer sample-count semantics from this value alone.
    [JsonPropertyName("sampleCount")]
    public long SampleCount { get; set; }

    // True when BindCount == 0 (the shader-side unbounded-array sentinel).
    // Distinct from a root-signature descriptor range's own unbounded
    // convention (NumDescriptors == null); see
    // RootSignatureDescriptorRangeModel.NumDescriptors.
    [JsonPropertyName("unbounded")]
    public bool Unbounded { get; set; }

    [JsonPropertyName("systemReservedSpace")]
    public bool SystemReservedSpace { get; set; }

    // "used", "unused", or "unknown"; see ResourceUsageStatus in
    // intellisense.h for why "unused"/"unknown" are not expected in
    // practice for the shader profiles this server reflects.
    [JsonPropertyName("usage")]
    public string Usage { get; set; }

    // The declaration site of this resource in the current unsaved source
    // snapshot, or null when the compiler-reflected resource name could not
    // be matched to exactly one declaration cursor in DXC's own cursor
    // tree (absent when the name is not found at all, or when it matches
    // more than one declaration -- a genuine ambiguity the server never
    // guesses through). Never inferred client-side by searching source
    // text for the name.
    [JsonPropertyName("sourceLocation")]
    public CompilationResourceSourceLocationModel SourceLocation { get; set; }
}

// A zero-based LSP position, matching the "line"/"character" JSON keys the
// server emits for every other LSP-shaped position in this protocol.
public sealed class CompilationSourcePositionModel
{
    [JsonPropertyName("line")]
    public long Line { get; set; }

    [JsonPropertyName("character")]
    public long Character { get; set; }
}

public sealed class CompilationSourceRangeModel
{
    [JsonPropertyName("start")]
    public CompilationSourcePositionModel Start { get; set; }

    [JsonPropertyName("end")]
    public CompilationSourcePositionModel End { get; set; }
}

// The declaration site of a reflected resource, populated only when DXC's
// cursor tree identifies exactly one unambiguous declaration for it against
// the current unsaved document snapshot; see
// CompilationResourceBindingModel.SourceLocation.
public sealed class CompilationResourceSourceLocationModel
{
    [JsonPropertyName("uri")]
    public string Uri { get; set; }

    [JsonPropertyName("range")]
    public CompilationSourceRangeModel Range { get; set; }
}

public sealed class ResourceBindingRangeModel
{
    [JsonPropertyName("resourceName")]
    public string ResourceName { get; set; }

    [JsonPropertyName("baseRegister")]
    public long BaseRegister { get; set; }

    [JsonPropertyName("unbounded")]
    public bool Unbounded { get; set; }

    // Null when Unbounded is true; only meaningful otherwise.
    [JsonPropertyName("endRegister")]
    public long? EndRegister { get; set; }
}

public sealed class ResourceBindingCollisionModel
{
    [JsonPropertyName("firstResource")]
    public string FirstResource { get; set; }

    [JsonPropertyName("secondResource")]
    public string SecondResource { get; set; }

    [JsonPropertyName("registerClass")]
    public string RegisterClass { get; set; }

    [JsonPropertyName("space")]
    public long Space { get; set; }

    [JsonPropertyName("message")]
    public string Message { get; set; }
}

public sealed class ResourceBindingGroupModel
{
    [JsonPropertyName("registerClass")]
    public string RegisterClass { get; set; }

    [JsonPropertyName("space")]
    public long Space { get; set; }

    [JsonPropertyName("systemReservedSpace")]
    public bool SystemReservedSpace { get; set; }

    [JsonPropertyName("ranges")]
    public IReadOnlyList<ResourceBindingRangeModel> Ranges { get; set; } =
        Array.Empty<ResourceBindingRangeModel>();
}

// Groups are reported by the server in first-encountered order, not
// pre-sorted by space/class; presentation code must sort them (by space
// ascending, then register class in cbv/srv/uav/sampler/unknown order) to
// satisfy the space-major/class-minor grouping the Resource Bindings view
// presents.
public sealed class ResourceBindingAnalysisModel
{
    [JsonPropertyName("groups")]
    public IReadOnlyList<ResourceBindingGroupModel> Groups { get; set; } =
        Array.Empty<ResourceBindingGroupModel>();

    [JsonPropertyName("collisions")]
    public IReadOnlyList<ResourceBindingCollisionModel> Collisions { get; set; } =
        Array.Empty<ResourceBindingCollisionModel>();
}

public sealed class CompilationThreadGroupSizeModel
{
    [JsonPropertyName("x")]
    public long X { get; set; }

    [JsonPropertyName("y")]
    public long Y { get; set; }

    [JsonPropertyName("z")]
    public long Z { get; set; }
}

// Exact D3D12_SHADER_DESC counts reported by DXC. They describe compiler
// output and are not GPU timing, occupancy, latency, or performance estimates.
public sealed class CompilationStatisticsModel
{
    [JsonPropertyName("instructionCount")]
    public long InstructionCount { get; set; }
    [JsonPropertyName("tempRegisterCount")]
    public long TempRegisterCount { get; set; }
    [JsonPropertyName("tempArrayCount")]
    public long TempArrayCount { get; set; }
    [JsonPropertyName("defineCount")]
    public long DefineCount { get; set; }
    [JsonPropertyName("declarationCount")]
    public long DeclarationCount { get; set; }
    [JsonPropertyName("textureNormalInstructionCount")]
    public long TextureNormalInstructionCount { get; set; }
    [JsonPropertyName("textureLoadInstructionCount")]
    public long TextureLoadInstructionCount { get; set; }
    [JsonPropertyName("textureComparisonInstructionCount")]
    public long TextureComparisonInstructionCount { get; set; }
    [JsonPropertyName("textureBiasInstructionCount")]
    public long TextureBiasInstructionCount { get; set; }
    [JsonPropertyName("textureGradientInstructionCount")]
    public long TextureGradientInstructionCount { get; set; }
    [JsonPropertyName("floatInstructionCount")]
    public long FloatInstructionCount { get; set; }
    [JsonPropertyName("intInstructionCount")]
    public long IntInstructionCount { get; set; }
    [JsonPropertyName("uintInstructionCount")]
    public long UintInstructionCount { get; set; }
    [JsonPropertyName("staticFlowControlCount")]
    public long StaticFlowControlCount { get; set; }
    [JsonPropertyName("dynamicFlowControlCount")]
    public long DynamicFlowControlCount { get; set; }
    [JsonPropertyName("macroInstructionCount")]
    public long MacroInstructionCount { get; set; }
    [JsonPropertyName("arrayInstructionCount")]
    public long ArrayInstructionCount { get; set; }
    [JsonPropertyName("cutInstructionCount")]
    public long CutInstructionCount { get; set; }
    [JsonPropertyName("emitInstructionCount")]
    public long EmitInstructionCount { get; set; }
    [JsonPropertyName("geometryShaderMaxOutputVertexCount")]
    public long GeometryShaderMaxOutputVertexCount { get; set; }
    [JsonPropertyName("geometryShaderInstanceCount")]
    public long GeometryShaderInstanceCount { get; set; }
    [JsonPropertyName("controlPointCount")]
    public long ControlPointCount { get; set; }
    [JsonPropertyName("patchConstantParameterCount")]
    public long PatchConstantParameterCount { get; set; }
    [JsonPropertyName("barrierInstructionCount")]
    public long BarrierInstructionCount { get; set; }
    [JsonPropertyName("interlockedInstructionCount")]
    public long InterlockedInstructionCount { get; set; }
    [JsonPropertyName("textureStoreInstructionCount")]
    public long TextureStoreInstructionCount { get; set; }
}

internal sealed class CompilationStatisticsGroup
{
    internal CompilationStatisticsGroup(
        string title,
        params KeyValuePair<string, long>[] values)
    {
        Title = title;
        Values = values;
    }

    internal string Title { get; }

    internal IReadOnlyList<KeyValuePair<string, long>> Values { get; }
}

internal static class CompilationStatisticsPresentation
{
    internal static IReadOnlyList<CompilationStatisticsGroup> Groups(
        string stage,
        CompilationStatisticsModel statistics)
    {
        var groups = new List<CompilationStatisticsGroup>
        {
            new(
                "Overview",
                Pair("Instructions", statistics.InstructionCount),
                Pair("Temporary registers", statistics.TempRegisterCount),
                Pair("Temporary arrays", statistics.TempArrayCount)),
            new(
                "Instruction classes",
                Pair("Floating-point", statistics.FloatInstructionCount),
                Pair("Signed integer", statistics.IntInstructionCount),
                Pair("Unsigned integer", statistics.UintInstructionCount),
                Pair("Array", statistics.ArrayInstructionCount),
                Pair("Macro", statistics.MacroInstructionCount)),
            new(
                "Texture operations",
                Pair("Normal", statistics.TextureNormalInstructionCount),
                Pair("Load", statistics.TextureLoadInstructionCount),
                Pair("Comparison", statistics.TextureComparisonInstructionCount),
                Pair("Bias", statistics.TextureBiasInstructionCount),
                Pair("Gradient", statistics.TextureGradientInstructionCount),
                Pair("Store", statistics.TextureStoreInstructionCount)),
            new(
                "Flow and synchronization",
                Pair("Static flow-control constructs", statistics.StaticFlowControlCount),
                Pair("Dynamic flow-control instructions", statistics.DynamicFlowControlCount),
                Pair("Barrier instructions", statistics.BarrierInstructionCount),
                Pair("Interlocked instructions", statistics.InterlockedInstructionCount)),
            new(
                "Compiler metadata",
                Pair("Definition instructions", statistics.DefineCount),
                Pair("Declaration instructions", statistics.DeclarationCount)),
        };

        if (string.Equals(stage, "geometry", StringComparison.OrdinalIgnoreCase))
        {
            groups.Add(new CompilationStatisticsGroup(
                "Geometry stage",
                Pair("Cut instructions", statistics.CutInstructionCount),
                Pair("Emit instructions", statistics.EmitInstructionCount),
                Pair(
                    "Maximum output vertices",
                    statistics.GeometryShaderMaxOutputVertexCount),
                Pair("Instances", statistics.GeometryShaderInstanceCount)));
        }
        else if (
            string.Equals(stage, "hull", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(stage, "domain", StringComparison.OrdinalIgnoreCase))
        {
            groups.Add(new CompilationStatisticsGroup(
                "Tessellation stage",
                Pair("Control points", statistics.ControlPointCount),
                Pair(
                    "Patch-constant parameters",
                    statistics.PatchConstantParameterCount)));
        }

        return groups;
    }

    private static KeyValuePair<string, long> Pair(string label, long value)
        => new(label, value);
}

public sealed class CompilationReflectionModel
{
    [JsonPropertyName("available")]
    public bool Available { get; set; }

    [JsonPropertyName("unavailableReason")]
    public string UnavailableReason { get; set; }

    [JsonPropertyName("inputSignature")]
    public IReadOnlyList<CompilationSignatureParameterModel> InputSignature { get; set; } =
        Array.Empty<CompilationSignatureParameterModel>();

    [JsonPropertyName("outputSignature")]
    public IReadOnlyList<CompilationSignatureParameterModel> OutputSignature { get; set; } =
        Array.Empty<CompilationSignatureParameterModel>();

    [JsonPropertyName("resources")]
    public IReadOnlyList<CompilationResourceBindingModel> Resources { get; set; } =
        Array.Empty<CompilationResourceBindingModel>();

    [JsonPropertyName("threadGroupSize")]
    public CompilationThreadGroupSizeModel ThreadGroupSize { get; set; }

    [JsonPropertyName("statistics")]
    public CompilationStatisticsModel Statistics { get; set; }

    [JsonPropertyName("bindingAnalysis")]
    public ResourceBindingAnalysisModel BindingAnalysis { get; set; } =
        new ResourceBindingAnalysisModel();
}

public sealed class RootSignatureDescriptorRangeModel
{
    // "srv", "uav", "cbv", "sampler", or "unknown".
    [JsonPropertyName("type")]
    public string Type { get; set; }

    [JsonPropertyName("unbounded")]
    public bool Unbounded { get; set; }

    // Null when Unbounded is true (the root-signature descriptor-range
    // unbounded convention, serialized as UINT_MAX/null - distinct from the
    // shader-side BindCount == 0 convention on CompilationResourceBindingModel).
    [JsonPropertyName("numDescriptors")]
    public long? NumDescriptors { get; set; }

    [JsonPropertyName("baseRegister")]
    public long BaseRegister { get; set; }

    [JsonPropertyName("space")]
    public long Space { get; set; }

    [JsonPropertyName("rawFlags")]
    public long RawFlags { get; set; }

    [JsonPropertyName("offsetInDescriptorsFromTableStart")]
    public long OffsetInDescriptorsFromTableStart { get; set; }
}

public sealed class RootSignatureRootConstantsModel
{
    [JsonPropertyName("shaderRegister")]
    public long ShaderRegister { get; set; }

    [JsonPropertyName("space")]
    public long Space { get; set; }

    [JsonPropertyName("num32BitValues")]
    public long Num32BitValues { get; set; }
}

public sealed class RootSignatureRootDescriptorModel
{
    [JsonPropertyName("type")]
    public string Type { get; set; }

    [JsonPropertyName("shaderRegister")]
    public long ShaderRegister { get; set; }

    [JsonPropertyName("space")]
    public long Space { get; set; }

    [JsonPropertyName("rawFlags")]
    public long RawFlags { get; set; }
}

// Exactly one of DescriptorTableRanges (non-empty), Constants, or
// RootDescriptor is populated, matching Kind
// ("descriptorTable"/"constants"/"rootDescriptor").
public sealed class RootSignatureParameterModel
{
    [JsonPropertyName("kind")]
    public string Kind { get; set; }

    // "all", "vertex", "hull", "domain", "geometry", "pixel",
    // "amplification", "mesh", or "unknown".
    [JsonPropertyName("visibility")]
    public string Visibility { get; set; }

    [JsonPropertyName("descriptorTableRanges")]
    public IReadOnlyList<RootSignatureDescriptorRangeModel> DescriptorTableRanges { get; set; } =
        Array.Empty<RootSignatureDescriptorRangeModel>();

    [JsonPropertyName("constants")]
    public RootSignatureRootConstantsModel Constants { get; set; }

    [JsonPropertyName("rootDescriptor")]
    public RootSignatureRootDescriptorModel RootDescriptor { get; set; }
}

public sealed class RootSignatureStaticSamplerModel
{
    [JsonPropertyName("shaderRegister")]
    public long ShaderRegister { get; set; }

    [JsonPropertyName("space")]
    public long Space { get; set; }

    [JsonPropertyName("visibility")]
    public string Visibility { get; set; }

    [JsonPropertyName("filter")]
    public long Filter { get; set; }

    [JsonPropertyName("addressU")]
    public long AddressU { get; set; }

    [JsonPropertyName("addressV")]
    public long AddressV { get; set; }

    [JsonPropertyName("addressW")]
    public long AddressW { get; set; }

    [JsonPropertyName("mipLodBias")]
    public double MipLodBias { get; set; }

    [JsonPropertyName("maxAnisotropy")]
    public long MaxAnisotropy { get; set; }

    [JsonPropertyName("comparisonFunc")]
    public long ComparisonFunc { get; set; }

    [JsonPropertyName("borderColor")]
    public long BorderColor { get; set; }

    [JsonPropertyName("minLod")]
    public double MinLod { get; set; }

    [JsonPropertyName("maxLod")]
    public double MaxLod { get; set; }
}

public sealed class RootSignatureDetailsModel
{
    // The signature's true, unconverted version ("1.0" or "1.1"); all
    // parameters/ranges are always exposed through the version-1.1 shape
    // regardless (flags default to NONE for a 1.0 signature).
    [JsonPropertyName("version")]
    public string Version { get; set; }

    [JsonPropertyName("rawFlags")]
    public long RawFlags { get; set; }

    [JsonPropertyName("cbvSrvUavHeapDirectlyIndexed")]
    public bool CbvSrvUavHeapDirectlyIndexed { get; set; }

    [JsonPropertyName("samplerHeapDirectlyIndexed")]
    public bool SamplerHeapDirectlyIndexed { get; set; }

    [JsonPropertyName("parameters")]
    public IReadOnlyList<RootSignatureParameterModel> Parameters { get; set; } =
        Array.Empty<RootSignatureParameterModel>();

    [JsonPropertyName("staticSamplers")]
    public IReadOnlyList<RootSignatureStaticSamplerModel> StaticSamplers { get; set; } =
        Array.Empty<RootSignatureStaticSamplerModel>();
}

public sealed class RootSignatureInfoModel
{
    // "present", "absent", "notApplicable", or "presentDetailsUnavailable".
    [JsonPropertyName("availability")]
    public string Availability { get; set; }

    // Populated for "notApplicable" (e.g. SPIR-V) and
    // "presentDetailsUnavailable" (e.g. non-Windows platforms), explaining
    // why. Empty otherwise.
    [JsonPropertyName("unavailableReason")]
    public string UnavailableReason { get; set; }

    // Populated only when Availability == "present".
    [JsonPropertyName("details")]
    public RootSignatureDetailsModel Details { get; set; }
}

public sealed class ResourceCompatibilityIssueModel
{
    [JsonPropertyName("resourceName")]
    public string ResourceName { get; set; }

    [JsonPropertyName("registerClass")]
    public string RegisterClass { get; set; }

    [JsonPropertyName("space")]
    public long Space { get; set; }

    [JsonPropertyName("message")]
    public string Message { get; set; }
}

public sealed class CompilationCompatibilityModel
{
    // "compatible", "incompatible", or "unknown". Bindless
    // (ResourceDescriptorHeap/SamplerDescriptorHeap) accesses are invisible
    // to reflection and are never inferred; an "unknown" status must never
    // be presented as compatible.
    [JsonPropertyName("status")]
    public string Status { get; set; }

    // Populated when Status == "unknown", explaining why compatibility
    // could not be determined.
    [JsonPropertyName("explanation")]
    public string Explanation { get; set; }

    [JsonPropertyName("issues")]
    public IReadOnlyList<ResourceCompatibilityIssueModel> Issues { get; set; } =
        Array.Empty<ResourceCompatibilityIssueModel>();
}

// Pure, unit-testable logic for the Save Disassembly dialog's suggested
// file name: keeps the source document's own base name and swaps in the
// extension conventional for the compiler's output format, so DXIL and
// SPIR-V disassembly are never saved with the wrong tooling association
// (and a document with no recognizable name still gets a sensible default).
public static class DisassemblyFileNaming
{
    public const string DxilExtension = ".ll";
    public const string SpirvExtension = ".spvasm";

    public static string SuggestedFileName(string documentPath, string format)
    {
        string baseName = null;
        if (!string.IsNullOrEmpty(documentPath))
        {
            try
            {
                baseName = System.IO.Path.GetFileNameWithoutExtension(documentPath);
            }
            catch (ArgumentException)
            {
                // documentPath contains characters that are invalid for a
                // file name (for example, an untitled buffer's scheme-only
                // "uri"); fall through to the generic default below.
            }
        }
        if (string.IsNullOrEmpty(baseName))
        {
            baseName = "shader";
        }
        var extension = string.Equals(format, "spirv", StringComparison.OrdinalIgnoreCase)
            ? SpirvExtension
            : DxilExtension;
        return baseName + extension;
    }
}

internal static class DisassemblyFileContent
{
    private static readonly Encoding Utf8WithoutBom = new UTF8Encoding(false);

    internal static byte[] Encode(string text)
        => Utf8WithoutBom.GetBytes(text ?? string.Empty);
}

// The bridge decouples the WPF tool window (Bootstrap assembly) from the
// language client (Client assembly), mirroring MemoryLayoutBridge. There is no
// hover trigger for this feature, so only a request handler is registered;
// presentation is driven entirely by the context command and its refresh hooks.
public static class CompilationInfoBridge
{
    private static Func<Uri, CancellationToken, Task<CompilationInfoModel>> request;

    public static void Register(
        Func<Uri, CancellationToken, Task<CompilationInfoModel>> handler)
    {
        Volatile.Write(
            ref request,
            handler ?? throw new ArgumentNullException(nameof(handler)));
    }

    public static Task<CompilationInfoModel> RequestAsync(
        Uri uri,
        CancellationToken cancellationToken)
    {
        var handler = Volatile.Read(ref request);
        return handler == null
            ? Task.FromResult<CompilationInfoModel>(null)
            : handler(uri, cancellationToken);
    }
}
