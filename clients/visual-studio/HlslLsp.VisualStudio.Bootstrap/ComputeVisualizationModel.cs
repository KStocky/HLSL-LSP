using System;
using System.Text.Json.Serialization;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace HlslLsp.VisualStudio.Bootstrap;

public sealed class ComputeDimensionsModel
{
    [JsonPropertyName("x")]
    public uint X { get; set; }
    [JsonPropertyName("y")]
    public uint Y { get; set; }
    [JsonPropertyName("z")]
    public uint Z { get; set; }
}

public sealed class ComputeHardwareProfileModel
{
    public string Name { get; set; }
    public uint WaveSize { get; set; }
    public uint MaxThreadsPerGroup { get; set; }
    public uint MaxThreadsPerComputeUnit { get; set; }
    public uint MaxGroupsPerComputeUnit { get; set; }
    public uint SharedMemoryBytesPerComputeUnit { get; set; }
}

public sealed class ComputeVisualizationOptions
{
    // Desired logical workload in total threads/elements. This is not the
    // group-count argument passed to D3D Dispatch(); the server derives that
    // count with ceil(dispatchDimensions / numthreads).
    public ComputeDimensionsModel DispatchDimensions { get; set; }
    public ComputeHardwareProfileModel HardwareProfile { get; set; }
}

public sealed class ComputeSystemValueModel
{
    [JsonPropertyName("semantic")]
    public string Semantic { get; set; }
    [JsonPropertyName("name")]
    public string Name { get; set; }
    [JsonPropertyName("formula")]
    public string Formula { get; set; }
    [JsonPropertyName("description")]
    public string Description { get; set; }
}

public sealed class ComputeSourceLocationModel
{
    [JsonPropertyName("label")]
    public string Label { get; set; }
    [JsonPropertyName("uri")]
    public string Uri { get; set; }
    [JsonPropertyName("range")]
    public CompilationSourceRangeModel Range { get; set; }
}

public sealed class ComputeBarrierAnalysisModel
{
    [JsonPropertyName("available")]
    public bool Available { get; set; }
    [JsonPropertyName("unavailableReason")]
    public string UnavailableReason { get; set; }
    [JsonPropertyName("instructionCount")]
    public ulong? InstructionCount { get; set; }
    [JsonPropertyName("locationsAvailable")]
    public bool LocationsAvailable { get; set; }
    [JsonPropertyName("locationsUnavailableReason")]
    public string LocationsUnavailableReason { get; set; }
    [JsonPropertyName("locationsTruncated")]
    public bool LocationsTruncated { get; set; }
    [JsonPropertyName("locations")]
    public IReadOnlyList<ComputeSourceLocationModel> Locations { get; set; } =
        Array.Empty<ComputeSourceLocationModel>();
}

public sealed class ComputeGroupSharedDeclarationModel
{
    [JsonPropertyName("name")]
    public string Name { get; set; }
    [JsonPropertyName("type")]
    public string Type { get; set; }
    [JsonPropertyName("declaration")]
    public string Declaration { get; set; }
    [JsonPropertyName("bytes")]
    public ulong? Bytes { get; set; }
    [JsonPropertyName("sizeUnavailableReason")]
    public string SizeUnavailableReason { get; set; }
    [JsonPropertyName("uri")]
    public string Uri { get; set; }
    [JsonPropertyName("range")]
    public CompilationSourceRangeModel Range { get; set; }
}

public sealed class ComputeGroupSharedAnalysisModel
{
    [JsonPropertyName("available")]
    public bool Available { get; set; }
    [JsonPropertyName("unavailableReason")]
    public string UnavailableReason { get; set; }
    [JsonPropertyName("totalBytes")]
    public ulong? TotalBytes { get; set; }
    [JsonPropertyName("totalBytesUnavailableReason")]
    public string TotalBytesUnavailableReason { get; set; }
    [JsonPropertyName("truncated")]
    public bool Truncated { get; set; }
    [JsonPropertyName("declarations")]
    public IReadOnlyList<ComputeGroupSharedDeclarationModel> Declarations { get; set; } =
        Array.Empty<ComputeGroupSharedDeclarationModel>();
}

public sealed class ComputeWaveSizeModel
{
    [JsonPropertyName("known")]
    public bool Known { get; set; }
    [JsonPropertyName("min")]
    public uint? Min { get; set; }
    [JsonPropertyName("max")]
    public uint? Max { get; set; }
    [JsonPropertyName("preferred")]
    public uint? Preferred { get; set; }
    [JsonPropertyName("minMaxSource")]
    public string MinMaxSource { get; set; }
    [JsonPropertyName("preferredSource")]
    public string PreferredSource { get; set; }
    [JsonPropertyName("explanation")]
    public string Explanation { get; set; }
}

public sealed class ComputeOccupancyModel
{
    [JsonPropertyName("hardwareProfile")]
    public string HardwareProfile { get; set; }
    [JsonPropertyName("estimatedResidentGroups")]
    public ulong? EstimatedResidentGroups { get; set; }
    [JsonPropertyName("estimatedResidentThreads")]
    public ulong? EstimatedResidentThreads { get; set; }
    [JsonPropertyName("estimatedResidentWaves")]
    public ulong? EstimatedResidentWaves { get; set; }
    [JsonPropertyName("limitingFactors")]
    public IReadOnlyList<string> LimitingFactors { get; set; } = Array.Empty<string>();
    [JsonPropertyName("assumptions")]
    public IReadOnlyList<string> Assumptions { get; set; } = Array.Empty<string>();
}

public sealed class ComputeVisualizationModel
{
    [JsonPropertyName("context")]
    public EffectiveShaderContextModel Context { get; set; }

    [JsonPropertyName("applicable")]
    public bool Applicable { get; set; }
    [JsonPropertyName("explanation")]
    public string Explanation { get; set; }
    [JsonPropertyName("entryPoint")]
    public string EntryPoint { get; set; }
    [JsonPropertyName("stage")]
    public string Stage { get; set; }
    [JsonPropertyName("targetProfile")]
    public string TargetProfile { get; set; }
    [JsonPropertyName("threadGroupSize")]
    public ComputeDimensionsModel ThreadGroupSize { get; set; }
    [JsonPropertyName("dispatchDimensions")]
    public ComputeDimensionsModel DispatchDimensions { get; set; }
    [JsonPropertyName("groupCount")]
    public ComputeDimensionsModel GroupCount { get; set; }
    [JsonPropertyName("launchedThreads")]
    public ulong? LaunchedThreads { get; set; }
    [JsonPropertyName("inactiveThreads")]
    public ulong? InactiveThreads { get; set; }
    [JsonPropertyName("systemValues")]
    public IReadOnlyList<ComputeSystemValueModel> SystemValues { get; set; } =
        Array.Empty<ComputeSystemValueModel>();
    [JsonPropertyName("barriers")]
    public ComputeBarrierAnalysisModel Barriers { get; set; }
    [JsonPropertyName("groupShared")]
    public ComputeGroupSharedAnalysisModel GroupShared { get; set; }
    [JsonPropertyName("waveSize")]
    public ComputeWaveSizeModel WaveSize { get; set; }
    [JsonPropertyName("occupancy")]
    public ComputeOccupancyModel Occupancy { get; set; }
}

internal static class ComputeVisualizationDisplay
{
    internal const string LogicalWorkloadHelp =
        "Desired logical workload in total threads/elements, not D3D Dispatch() " +
        "group counts. The server derives group counts using " +
        "ceil(workload / numthreads).";

    internal static string Dimensions(ComputeDimensionsModel value)
        => value == null ? "Unavailable" : $"{value.X} x {value.Y} x {value.Z}";

    internal static string Number(ulong? value)
        => value?.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)
           ?? "Unavailable";

    internal static string UnavailableReason(string reason, string fallback)
        => string.IsNullOrWhiteSpace(reason) ? fallback : reason;

    internal static string OccupancyHeading => "Hardware-dependent occupancy estimate";

    internal static string OccupancyUnavailable(ComputeHardwareProfileModel profile)
        => profile == null
            ? "No hardware profile was supplied. Occupancy is intentionally not guessed."
            : "The server could not produce an occupancy estimate for the supplied hardware profile.";

    internal static string BarrierLocationsMessage(
        ulong? instructionCount,
        bool locationsAvailable,
        string unavailableReason,
        int locationCount)
    {
        if (instructionCount == 0)
        {
            return "(no barrier instructions)";
        }
        if (!locationsAvailable)
        {
            return UnavailableReason(
                unavailableReason,
                instructionCount.HasValue
                    ? "Barrier instructions were found, but compiler source locations are unavailable."
                    : "Barrier instruction count and compiler source locations are unavailable.");
        }
        if (locationCount == 0)
        {
            return "(no barrier locations reported)";
        }
        return null;
    }
}

internal static class ComputeVisualizationInput
{
    internal static bool TryParsePositiveUInt32(string value, out uint parsed)
        => uint.TryParse(
               value,
               System.Globalization.NumberStyles.None,
               System.Globalization.CultureInfo.InvariantCulture,
               out parsed) &&
           parsed != 0;

    internal static bool TryParseOptionalPositiveUInt32(string value, out uint parsed)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            parsed = 0;
            return true;
        }
        return TryParsePositiveUInt32(value, out parsed);
    }

}

public static class ComputeVisualizationBridge
{
    private static Func<
        Uri,
        ComputeVisualizationOptions,
        CancellationToken,
        Task<ComputeVisualizationModel>> request;
    private static Action<Uri, ComputeVisualizationOptions> presenter;

    public static void Register(
        Func<
            Uri,
            ComputeVisualizationOptions,
            CancellationToken,
            Task<ComputeVisualizationModel>> handler)
        => Volatile.Write(
            ref request,
            handler ?? throw new ArgumentNullException(nameof(handler)));

    public static Task<ComputeVisualizationModel> RequestAsync(
        Uri uri,
        ComputeVisualizationOptions options,
        CancellationToken cancellationToken)
    {
        var handler = Volatile.Read(ref request);
        return handler == null
            ? Task.FromResult<ComputeVisualizationModel>(null)
            : handler(uri, options ?? new ComputeVisualizationOptions(), cancellationToken);
    }

    public static void RegisterPresenter(Action<Uri, ComputeVisualizationOptions> handler)
        => Volatile.Write(
            ref presenter,
            handler ?? throw new ArgumentNullException(nameof(handler)));

    public static void Show(Uri uri, ComputeVisualizationOptions options)
        => Volatile.Read(ref presenter)?.Invoke(uri, options ?? new ComputeVisualizationOptions());
}

internal static class ComputeVisualizationRefreshLogic
{
    internal static ComputeVisualizationOptions OptionsForBackgroundRefresh(
        ComputeVisualizationOptions current)
        => current ?? new ComputeVisualizationOptions();

    internal static bool ShouldPreserveContentOnFailure(Uri priorDocumentUri, Uri requestedUri)
        => EntryPointDataFlowRefreshLogic.ShouldPreserveContentOnFailure(
            priorDocumentUri,
            requestedUri);

    internal static bool ShouldRevealToolWindow(bool existingWindowSupplied)
        => EntryPointDataFlowRefreshLogic.ShouldRevealToolWindow(existingWindowSupplied);

    internal static bool IsHlslOrConfigRelevantPath(
        string path,
        IEnumerable<string> configuredExtensions)
        => EntryPointDataFlowRefreshLogic.IsHlslOrConfigRelevantPath(
            path,
            configuredExtensions);
}

internal sealed class ComputeVisualizationInteractionState
{
    internal ComputeVisualizationInteractionState()
    {
        LastSubmittedOptions = new ComputeVisualizationOptions();
    }

    internal Uri RequestedDocumentUri { get; private set; }

    internal Uri DisplayedDocumentUri { get; private set; }

    internal ComputeVisualizationOptions LastSubmittedOptions { get; private set; }

    internal void TrackRequest(Uri uri)
        => RequestedDocumentUri = uri ?? throw new ArgumentNullException(nameof(uri));

    internal void MarkDisplayed(Uri uri)
    {
        TrackRequest(uri);
        DisplayedDocumentUri = uri;
    }

    internal void Submit(ComputeVisualizationOptions options)
        => LastSubmittedOptions =
            options ?? throw new ArgumentNullException(nameof(options));

    internal bool ShouldPreserveDisplayedContentOnFailure(Uri requestedUri)
        => ComputeVisualizationRefreshLogic.ShouldPreserveContentOnFailure(
            DisplayedDocumentUri,
            requestedUri);
}
