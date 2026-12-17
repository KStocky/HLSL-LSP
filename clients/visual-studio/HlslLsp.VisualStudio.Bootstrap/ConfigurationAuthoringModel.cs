using System;
using System.Text.Json.Serialization;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;

namespace HlslLsp.VisualStudio.Bootstrap;

public sealed class ConfigurationAuthoringRequestModel
{
    public int ProtocolVersion { get; set; } = 1;

    public ConfigurationWorkspaceFolderModel WorkspaceFolder { get; set; }

    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
    public ConfigurationExistingModel ExistingConfiguration { get; set; }

    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
    public IReadOnlyList<ConfigurationSelectionModel> Selections { get; set; }

    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
    public string DraftContent { get; set; }
}

public sealed class ConfigurationWorkspaceFolderModel
{
    public string Uri { get; set; }
}

public sealed class ConfigurationExistingModel
{
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
    public string Content { get; set; }

    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
    public long? Version { get; set; }

    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
    public string ContentHash { get; set; }
}

public sealed class ConfigurationSelectionModel
{
    [JsonPropertyName("relativePath")]
    public string RelativePath { get; set; }

    [JsonPropertyName("entryPoint")]
    public string EntryPoint { get; set; }

    [JsonPropertyName("targetProfile")]
    public string TargetProfile { get; set; }
}

public class ConfigurationAuthoringModel
{
    [JsonPropertyName("protocolVersion")]
    public int ProtocolVersion { get; set; }

    [JsonPropertyName("configuration")]
    public ConfigurationFileModel Configuration { get; set; }

    [JsonPropertyName("discovery")]
    public ConfigurationDiscoveryModel Discovery { get; set; }

    [JsonPropertyName("preview")]
    public ConfigurationPreviewModel Preview { get; set; }
}

public sealed class ConfigurationAuthoringResultModel : ConfigurationAuthoringModel
{
}

public sealed class ConfigurationFileModel
{
    [JsonPropertyName("uri")]
    public string Uri { get; set; }

    [JsonPropertyName("exists")]
    public bool Exists { get; set; }

    [JsonPropertyName("expectedContentVersion")]
    public long? ExpectedContentVersion { get; set; }

    [JsonPropertyName("expectedContentHash")]
    public string ExpectedContentHash { get; set; }
}

public sealed class ConfigurationDiscoveryModel
{
    [JsonPropertyName("files")]
    public IReadOnlyList<ConfigurationDiscoveryFileModel> Files { get; set; } =
        Array.Empty<ConfigurationDiscoveryFileModel>();

    [JsonPropertyName("nestedConfigurations")]
    public IReadOnlyList<string> NestedConfigurations { get; set; } =
        Array.Empty<string>();

    [JsonPropertyName("directoriesVisited")]
    public int DirectoriesVisited { get; set; }

    [JsonPropertyName("compilerProbes")]
    public int CompilerProbes { get; set; }

    [JsonPropertyName("truncated")]
    public bool Truncated { get; set; }

    [JsonPropertyName("truncationReason")]
    public string TruncationReason { get; set; }

    [JsonPropertyName("limits")]
    public ConfigurationDiscoveryLimitsModel Limits { get; set; }
}

public sealed class ConfigurationDiscoveryLimitsModel
{
    [JsonPropertyName("maxDirectories")]
    public int MaxDirectories { get; set; }

    [JsonPropertyName("maxFiles")]
    public int MaxFiles { get; set; }

    [JsonPropertyName("maxFileSize")]
    public int MaxFileSize { get; set; }

    [JsonPropertyName("maxEntryPointsPerFile")]
    public int MaxEntryPointsPerFile { get; set; }

    [JsonPropertyName("maxCompilerProbes")]
    public int MaxCompilerProbes { get; set; }
}

public sealed class ConfigurationDiscoveryFileModel
{
    [JsonPropertyName("uri")]
    public string Uri { get; set; }

    [JsonPropertyName("relativePath")]
    public string RelativePath { get; set; }

    [JsonPropertyName("size")]
    public long Size { get; set; }

    [JsonPropertyName("entryPoints")]
    public IReadOnlyList<ConfigurationEntryPointModel> EntryPoints { get; set; } =
        Array.Empty<ConfigurationEntryPointModel>();

    [JsonPropertyName("truncated")]
    public bool Truncated { get; set; }

    [JsonPropertyName("analysisError")]
    public string AnalysisError { get; set; }
}

public sealed class ConfigurationEntryPointModel
{
    [JsonPropertyName("name")]
    public string Name { get; set; }

    [JsonPropertyName("location")]
    public ConfigurationLocationModel Location { get; set; }

    [JsonPropertyName("targetProfiles")]
    public IReadOnlyList<string> TargetProfiles { get; set; } = Array.Empty<string>();

    [JsonPropertyName("state")]
    public string State { get; set; }

    [JsonPropertyName("explanation")]
    public string Explanation { get; set; }
}

public sealed class ConfigurationLocationModel
{
    [JsonPropertyName("line")]
    public int Line { get; set; }

    [JsonPropertyName("character")]
    public int Character { get; set; }
}

public sealed class ConfigurationPreviewModel
{
    [JsonPropertyName("content")]
    public string Content { get; set; }

    [JsonPropertyName("contentHash")]
    public string ContentHash { get; set; }

    [JsonPropertyName("valid")]
    public bool Valid { get; set; }

    [JsonPropertyName("changed")]
    public bool Changed { get; set; }

    [JsonPropertyName("errors")]
    public IReadOnlyList<ConfigurationValidationErrorModel> Errors { get; set; } =
        Array.Empty<ConfigurationValidationErrorModel>();
}

public sealed class ConfigurationValidationErrorModel
{
    [JsonPropertyName("code")]
    public string Code { get; set; }

    [JsonPropertyName("field")]
    public string Field { get; set; }

    [JsonPropertyName("message")]
    public string Message { get; set; }
}

public sealed class ConfigurationCandidateModel
{
    public ConfigurationSelectionModel Selection { get; internal set; }

    public string State { get; internal set; }

    public string Explanation { get; internal set; }

    public bool IsSelected { get; internal set; }
}

public sealed class ConfigurationSelectionListModel
{
    private readonly IReadOnlyList<ConfigurationCandidateModel> candidates;

    public ConfigurationSelectionListModel(ConfigurationAuthoringModel result)
    {
        if (result == null)
        {
            throw new ArgumentNullException(nameof(result));
        }

        candidates = (result.Discovery?.Files ?? Array.Empty<ConfigurationDiscoveryFileModel>())
            .Where(file => file != null)
            .SelectMany(file => (file.EntryPoints ?? Array.Empty<ConfigurationEntryPointModel>())
                .Where(entry => entry != null)
                .SelectMany(entry => (entry.TargetProfiles ?? Array.Empty<string>())
                    .Where(profile => !string.IsNullOrEmpty(profile))
                    .Select(profile => new ConfigurationCandidateModel
                    {
                        Selection = new ConfigurationSelectionModel
                        {
                            RelativePath = file.RelativePath,
                            EntryPoint = entry.Name,
                            TargetProfile = profile,
                        },
                        State = entry.State,
                        Explanation = entry.Explanation,
                        IsSelected = string.Equals(entry.State, "resolved", StringComparison.Ordinal) &&
                            entry.TargetProfiles?.Count == 1,
                    })))
            .ToArray();
    }

    public IReadOnlyList<ConfigurationCandidateModel> Candidates => candidates;

    public IReadOnlyList<ConfigurationSelectionModel> SelectedSelections =>
        candidates.Where(candidate => candidate.IsSelected)
            .Select(candidate => candidate.Selection)
            .ToArray();

    public void SetSelected(ConfigurationCandidateModel candidate, bool selected)
    {
        if (candidate == null || !candidates.Contains(candidate))
        {
            throw new ArgumentException("Candidate is not part of this discovery.", nameof(candidate));
        }
        candidate.IsSelected = selected;
    }
}

public static class ConfigurationPreviewValidation
{
    public static bool CanConfirm(ConfigurationAuthoringModel result) =>
        result?.Preview?.Valid == true && result.Preview.Changed;

    public static string FormatErrors(ConfigurationAuthoringModel result) =>
        string.Join(
            Environment.NewLine,
            (result?.Preview?.Errors ?? Array.Empty<ConfigurationValidationErrorModel>())
                .Where(error => error != null)
                .Select(error => $"{error.Field}: {error.Message} [{error.Code}]"));
}

public static class ConfigurationAuthoringBridge
{
    private static Func<Uri, string, long?, string, IReadOnlyList<ConfigurationSelectionModel>,
        string,
        CancellationToken, Task<ConfigurationAuthoringModel>> request;

    public static void Register(
        Func<Uri, string, long?, string, IReadOnlyList<ConfigurationSelectionModel>,
            string,
            CancellationToken, Task<ConfigurationAuthoringModel>> handler)
    {
        Volatile.Write(ref request, handler ?? throw new ArgumentNullException(nameof(handler)));
    }

    public static bool IsAvailable => Volatile.Read(ref request) != null;

    public static Task<ConfigurationAuthoringModel> RequestAsync(
        Uri workspaceFolderUri,
        string existingContent,
        long? existingVersion,
        string existingContentHash,
        IReadOnlyList<ConfigurationSelectionModel> selections,
        CancellationToken cancellationToken)
        => RequestDraftAsync(
            workspaceFolderUri, existingContent, existingVersion,
            existingContentHash, selections, null, cancellationToken);

    public static Task<ConfigurationAuthoringModel> RequestDraftAsync(
        Uri workspaceFolderUri,
        string existingContent,
        long? existingVersion,
        string existingContentHash,
        IReadOnlyList<ConfigurationSelectionModel> selections,
        string draftContent,
        CancellationToken cancellationToken)
    {
        var handler = Volatile.Read(ref request);
        return handler == null
            ? Task.FromResult<ConfigurationAuthoringModel>(null)
            : handler(
                workspaceFolderUri,
                existingContent,
                existingVersion,
                existingContentHash,
                selections,
                draftContent,
                cancellationToken);
    }
}
