using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.LanguageServer.Client;
using Microsoft.VisualStudio.Threading;
using Newtonsoft.Json.Linq;
using StreamJsonRpc;
using HlslLsp.VisualStudio.Bootstrap;

namespace HlslLsp.VisualStudio;

internal sealed class HlslLanguageClient :
    ILanguageClient,
    ILanguageClientCustomMessage2
{
    private Process serverProcess;
    private readonly object serverProcessGate = new();
    private readonly SemaphoreSlim lifecycleGate = new(1, 1);
    private bool stopping;
    private string languageVersion;
    private string dxcRuntimeDirectory;
    private CompilerSettings compilerSettings;
    private string activeVariant;
    private InlayHintOptionsSnapshot inlayHints;
    private JsonRpc rpc;
    private readonly AsyncManualResetEvent rpcAttached = new();
    private readonly HlslCustomMessageTarget customMessageTarget;
    private readonly Action<bool> onConnectionStateChanged;

    internal HlslLanguageClient(
        string languageVersion,
        string dxcRuntimeDirectory,
        string activeVariant,
        Func<string, string, Task> onRuntimeRestartRequested,
        Func<string, Task> onActiveVariantChangedFromServer,
        Func<Task> onConfigurationChangedFromServer = null,
        Action<bool> onConnectionStateChanged = null,
        string compilerBackend = "",
        string fxcRuntimePath = "")
        : this(
            languageVersion,
            dxcRuntimeDirectory,
            activeVariant,
            new InlayHintOptionsSnapshot(true, true, false, false, false, false, true),
            onRuntimeRestartRequested,
            onActiveVariantChangedFromServer,
            onConfigurationChangedFromServer,
            onConnectionStateChanged,
            compilerBackend,
            fxcRuntimePath)
    {
    }

    internal HlslLanguageClient(
        string languageVersion,
        string dxcRuntimeDirectory,
        string activeVariant,
        InlayHintOptionsSnapshot inlayHints,
        Func<string, string, Task> onRuntimeRestartRequested,
        Func<string, Task> onActiveVariantChangedFromServer,
        Func<Task> onConfigurationChangedFromServer = null,
        Action<bool> onConnectionStateChanged = null,
        string compilerBackend = "",
        string fxcRuntimePath = "")
    {
        this.languageVersion = languageVersion;
        this.dxcRuntimeDirectory = dxcRuntimeDirectory ?? string.Empty;
        compilerSettings = new CompilerSettings(compilerBackend, fxcRuntimePath);
        this.activeVariant = activeVariant ?? string.Empty;
        this.inlayHints = inlayHints ?? throw new ArgumentNullException(nameof(inlayHints));
        this.onConnectionStateChanged = onConnectionStateChanged;
        customMessageTarget = new HlslCustomMessageTarget(
            onRuntimeRestartRequested,
            async variant =>
            {
                // Keep the cached value (reapplied via InitializationOptions
                // on the next runtime restart) in sync with what the server
                // reports before telling the rest of the client about it.
                SetActiveVariantFromServer(variant);
                if (onActiveVariantChangedFromServer != null)
                {
                    await onActiveVariantChangedFromServer(variant).ConfigureAwait(false);
                }
            },
            onConfigurationChangedFromServer);
    }

    public string Name => "HLSL-LSP";

    public IEnumerable<string> ConfigurationSections
    {
        get { yield return "hlsl"; }
    }

    public object InitializationOptions
    {
        get
        {
            var variant = Volatile.Read(ref activeVariant);
            var hints = Volatile.Read(ref inlayHints);
            var settings = CompilerSettingsJson();
            settings["languageVersion"] = Volatile.Read(ref languageVersion);
            settings["dxcRuntimeDirectory"] = Volatile.Read(ref dxcRuntimeDirectory);
            settings["activeVariant"] = string.IsNullOrEmpty(variant) ? null : variant;
            settings["inlayHints"] = JObject.FromObject(HintSettings(hints));
            return new
            {
                hlsl = settings,
            };
        }
    }

    public IEnumerable<string> FilesToWatch { get; } =
        new[] { "**/shadertoolsconfig.json" };

    public bool ShowNotificationOnInitializeFailed => true;

    public event AsyncEventHandler<EventArgs> StartAsync;

    public event AsyncEventHandler<EventArgs> StopAsync;

    public object MiddleLayer { get; } = new HlslDocumentSymbolMiddleLayer();

    public object CustomMessageTarget => customMessageTarget;

    public Task AttachForCustomMessageAsync(JsonRpc jsonRpc)
    {
        Volatile.Write(
            ref rpc,
            jsonRpc ?? throw new ArgumentNullException(nameof(jsonRpc)));
        rpcAttached.Set();
        return Task.CompletedTask;
    }

    internal async Task UpdateLanguageVersionAsync(string value)
    {
        await lifecycleGate.WaitAsync().ConfigureAwait(false);
        try
        {
            Volatile.Write(ref languageVersion, value);
            var currentRpc = Volatile.Read(ref rpc);
            if (currentRpc != null)
            {
                await currentRpc.NotifyAsync(
                    "hlsl/didChangeClientDefaults",
                    new
                    {
                        hlsl = new
                        {
                            languageVersion = value,
                        },
                    }).ConfigureAwait(false);
            }
        }
        finally
        {
            lifecycleGate.Release();
        }
    }

    internal Task UpdateInlayHintsAsync(InlayHintOptionsSnapshot value)
    {
        Volatile.Write(
            ref inlayHints,
            value ?? throw new ArgumentNullException(nameof(value)));
        return SendCompilerConfigurationAsync();
    }

    internal Task UpdateCompilerSettingsAsync(string backend, string runtimePath)
    {
        Volatile.Write(ref compilerSettings, new CompilerSettings(backend, runtimePath));
        return SendCompilerConfigurationAsync();
    }

    private Task SendCompilerConfigurationAsync()
    {
        var settings = CompilerSettingsJson();
        settings["inlayHints"] = JObject.FromObject(HintSettings(Volatile.Read(ref inlayHints)));
        var currentRpc = Volatile.Read(ref rpc);
        return currentRpc == null
            ? Task.CompletedTask
            : currentRpc.NotifyAsync(
                "workspace/didChangeConfiguration",
                new
                {
                    settings = new
                    {
                        hlsl = settings,
                    },
                });
    }

    private JObject CompilerSettingsJson()
    {
        var snapshot = Volatile.Read(ref compilerSettings);
        var result = new JObject();
        if (!string.IsNullOrWhiteSpace(snapshot.Backend))
            result["compilerBackend"] = snapshot.Backend.Trim();
        if (!string.IsNullOrWhiteSpace(snapshot.RuntimePath))
            result["fxcRuntimePath"] = snapshot.RuntimePath.Trim();
        return result;
    }

    private sealed class CompilerSettings
    {
        internal CompilerSettings(string backend, string runtimePath)
        {
            Backend = backend ?? string.Empty;
            RuntimePath = runtimePath ?? string.Empty;
        }

        internal string Backend { get; }
        internal string RuntimePath { get; }
    }

    private static object HintSettings(InlayHintOptionsSnapshot value)
        => new
        {
            types = value.Types,
            parameters = value.Parameters,
            matrixOrientation = value.MatrixOrientation,
            registers = value.Registers,
            packedOffsets = value.PackedOffsets,
            arrayStrides = value.ArrayStrides,
            activeVariant = value.ActiveVariant,
        };

    // The active variant is remembered so it is reapplied through
    // InitializationOptions after a runtime restart. Changing it only notifies the
    // server, which reanalyzes open documents rather than restarting.
    internal Task UpdateActiveVariantAsync(string variant)
    {
        var value = variant ?? string.Empty;
        Volatile.Write(ref activeVariant, value);
        var currentRpc = Volatile.Read(ref rpc);
        return currentRpc == null
            ? Task.CompletedTask
            : currentRpc.NotifyWithParameterObjectAsync(
                "hlsl/didChangeActiveVariant",
                new
                {
                    variant = value.Length == 0 ? null : value,
                });
    }

    internal Task NotifyConfigurationFileChangedAsync(Uri uri)
    {
        if (uri == null)
        {
            throw new ArgumentNullException(nameof(uri));
        }
        var currentRpc = Volatile.Read(ref rpc);
        return currentRpc == null
            ? Task.CompletedTask
            : currentRpc.NotifyWithParameterObjectAsync(
                "workspace/didChangeWatchedFiles",
                new
                {
                    changes = new[]
                    {
                        new { uri = uri.AbsoluteUri, type = 2 },
                    },
                });
    }

    internal string ActiveVariant => Volatile.Read(ref activeVariant);

    // Records a variant the server itself already applied and is only
    // reporting back (e.g. after hlsl-lsp.selectVariant), so the cached value
    // used by InitializationOptions on the next runtime restart stays in
    // sync without re-notifying the server of a change it already made.
    internal void SetActiveVariantFromServer(string variant)
    {
        Volatile.Write(ref activeVariant, variant ?? string.Empty);
    }

    internal async Task<VariantListModel> GetVariantsAsync(
        Uri documentUri,
        CancellationToken cancellationToken)
    {
        var currentRpc = Volatile.Read(ref rpc);
        if (currentRpc == null)
        {
            await rpcAttached.WaitAsync(cancellationToken).ConfigureAwait(false);
            currentRpc = Volatile.Read(ref rpc);
            if (currentRpc == null)
            {
                throw new InvalidOperationException(
                    "The HLSL language server connection is unavailable.");
            }
        }
        var parameters = documentUri == null
            ? (object)new { }
            : new
            {
                textDocument = new
                {
                    uri = documentUri.AbsoluteUri,
                },
            };
        return await currentRpc.InvokeWithParameterObjectAsync<VariantListModel>(
                "hlsl/variants",
                parameters,
                cancellationToken)
            .ConfigureAwait(false);
    }

    internal async Task<ConfigurationAuthoringResultModel> GetConfigurationAuthoringAsync(
        ConfigurationAuthoringRequestModel request,
        CancellationToken cancellationToken)
    {
        if (request?.ProtocolVersion != 1 ||
            string.IsNullOrWhiteSpace(request.WorkspaceFolder?.Uri))
        {
            throw new ArgumentException(
                "Configuration authoring requires protocol version 1 and a workspace URI.",
                nameof(request));
        }
        var currentRpc = Volatile.Read(ref rpc);
        if (currentRpc == null)
        {
            await rpcAttached.WaitAsync(cancellationToken).ConfigureAwait(false);
            currentRpc = Volatile.Read(ref rpc);
            if (currentRpc == null)
            {
                throw new InvalidOperationException(
                    "The HLSL language server connection is unavailable.");
            }
        }
        var parameters = new Dictionary<string, object>
        {
            ["protocolVersion"] = request.ProtocolVersion,
            ["workspaceFolder"] = new { uri = request.WorkspaceFolder.Uri },
        };
        if (request.ExistingConfiguration != null)
        {
            parameters["existingConfiguration"] = new
            {
                content = request.ExistingConfiguration.Content,
                version = request.ExistingConfiguration.Version,
                contentHash = request.ExistingConfiguration.ContentHash,
            };
        }
        if (request.Selections != null)
        {
            parameters["selections"] = request.Selections.Select(selection => new
            {
                relativePath = selection.RelativePath,
                entryPoint = selection.EntryPoint,
                targetProfile = selection.TargetProfile,
            }).ToArray();
        }
        if (request.DraftContent != null)
        {
            parameters["draftContent"] = request.DraftContent;
        }
        return await currentRpc.InvokeWithParameterObjectAsync<ConfigurationAuthoringResultModel>(
                "hlsl/configurationAuthoring",
                parameters,
                cancellationToken)
            .ConfigureAwait(false);
    }

    internal async Task<ConfigurationAuthoringModel> GetConfigurationAuthoringAsync(
        Uri workspaceFolderUri,
        string existingContent,
        long? existingVersion,
        string existingContentHash,
        IReadOnlyList<ConfigurationSelectionModel> selections,
        string draftContent,
        CancellationToken cancellationToken)
    {
        if (workspaceFolderUri == null)
        {
            throw new ArgumentNullException(nameof(workspaceFolderUri));
        }
        return await GetConfigurationAuthoringAsync(
                new ConfigurationAuthoringRequestModel
                {
                    WorkspaceFolder = new ConfigurationWorkspaceFolderModel
                    {
                        Uri = workspaceFolderUri.AbsoluteUri,
                    },
                    ExistingConfiguration =
                        existingContent != null || existingVersion.HasValue ||
                        existingContentHash != null
                            ? new ConfigurationExistingModel
                            {
                                Content = existingContent,
                                Version = existingVersion,
                                ContentHash = existingContentHash,
                            }
                            : null,
                    Selections = selections,
                    DraftContent = draftContent,
                },
                cancellationToken)
            .ConfigureAwait(false);
    }

    internal Task<ConfigurationAuthoringModel> GetConfigurationAuthoringAsync(
        Uri workspaceFolderUri,
        string existingContent,
        long? existingVersion,
        string existingContentHash,
        IReadOnlyList<ConfigurationSelectionModel> selections,
        CancellationToken cancellationToken)
        => GetConfigurationAuthoringAsync(
            workspaceFolderUri, existingContent, existingVersion,
            existingContentHash, selections, null, cancellationToken);

    private async Task<JsonRpc> CaptureRpcAsync(CancellationToken cancellationToken)
    {
        var currentRpc = Volatile.Read(ref rpc);
        if (currentRpc == null)
        {
            await rpcAttached.WaitAsync(cancellationToken).ConfigureAwait(false);
            currentRpc = Volatile.Read(ref rpc);
        }
        return currentRpc ?? throw new InvalidOperationException(
            "The HLSL language server connection is unavailable.");
    }

    internal async Task<RuntimeCaptureStartModel> StartRuntimeCaptureAsync(
        CancellationToken cancellationToken)
    {
        var currentRpc = await CaptureRpcAsync(cancellationToken).ConfigureAwait(false);
        return await currentRpc.InvokeWithParameterObjectAsync<RuntimeCaptureStartModel>(
                "hlsl/capture/start",
                new { protocolVersion = 1 },
                cancellationToken)
            .ConfigureAwait(false);
    }

    internal async Task<RuntimeCaptureSnapshotModel> SnapshotRuntimeCaptureAsync(
        Uri workspaceFolder,
        CancellationToken cancellationToken)
    {
        var currentRpc = await CaptureRpcAsync(cancellationToken).ConfigureAwait(false);
        return await currentRpc.InvokeWithParameterObjectAsync<RuntimeCaptureSnapshotModel>(
                "hlsl/capture/snapshot",
                workspaceFolder == null
                    ? (object)new { protocolVersion = 1 }
                    : new
                    {
                        protocolVersion = 1,
                        workspaceFolder = new { uri = workspaceFolder.AbsoluteUri },
                    },
                cancellationToken)
            .ConfigureAwait(false);
    }

    internal async Task StopRuntimeCaptureAsync(
        string token,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            throw new ArgumentException("No capture session token is available.", nameof(token));
        }
        var currentRpc = await CaptureRpcAsync(cancellationToken).ConfigureAwait(false);
        await currentRpc.InvokeWithParameterObjectAsync<JObject>(
                "hlsl/capture/stop",
                new { protocolVersion = 1, token },
                cancellationToken)
            .ConfigureAwait(false);
    }

    internal async Task<RuntimeCapturePreviewModel> PreviewRuntimeCaptureAsync(
        Uri workspaceFolder,
        string sessionId,
        IReadOnlyList<string> selectedEntryIds,
        string existingContent,
        long? existingVersion,
        string existingContentHash,
        IReadOnlyList<RuntimeCaptureVariantModel> variants,
        IReadOnlyList<RuntimeCapturePipelineModel> pipelines,
        CancellationToken cancellationToken)
    {
        if (workspaceFolder == null || string.IsNullOrWhiteSpace(sessionId) ||
            selectedEntryIds == null || selectedEntryIds.Count == 0)
        {
            throw new ArgumentException(
                "Capture preview requires a workspace, session, and selected entries.");
        }
        var parameters = new Dictionary<string, object>
        {
            ["protocolVersion"] = 1,
            ["workspaceFolder"] = new { uri = workspaceFolder.AbsoluteUri },
            ["sessionId"] = sessionId,
            ["selectedEntryIds"] = selectedEntryIds,
        };
        if (existingContent != null || existingVersion.HasValue ||
            existingContentHash != null)
        {
            parameters["existingConfiguration"] = new
            {
                content = existingContent,
                version = existingVersion,
                contentHash = existingContentHash,
            };
        }
        if (variants != null && variants.Count > 0)
        {
            parameters["variants"] = variants.Select(variant => new
            {
                entryId = variant.EntryId,
                name = variant.Name,
            }).ToArray();
        }
        if (pipelines != null && pipelines.Count > 0)
        {
            parameters["pipelines"] = pipelines.Select(pipeline => new
            {
                name = pipeline.Name,
                source = pipeline.Source,
                stages = pipeline.Stages,
            }).ToArray();
        }
        var currentRpc = await CaptureRpcAsync(cancellationToken).ConfigureAwait(false);
        return await currentRpc.InvokeWithParameterObjectAsync<RuntimeCapturePreviewModel>(
                "hlsl/capture/preview", parameters, cancellationToken)
            .ConfigureAwait(false);
    }

    internal string RuntimeDirectory => Volatile.Read(ref dxcRuntimeDirectory);

    // The DXC runtime is loaded into the server process, so changing it requires
    // recreating that process. Stopping and re-raising StartAsync makes the shell
    // call ActivateAsync again with the updated selection.
    internal async Task RestartWithRuntimeAsync(
        string languageVersion,
        string dxcRuntimeDirectory)
    {
        await lifecycleGate.WaitAsync().ConfigureAwait(false);
        try
        {
            HlslStatusBridge.ReportLifecycle(HlslLifecycleState.Restarting);
            await StopServerCoreAsync(() =>
            {
                Volatile.Write(ref this.languageVersion, languageVersion);
                Volatile.Write(
                    ref this.dxcRuntimeDirectory,
                    dxcRuntimeDirectory ?? string.Empty);
            }).ConfigureAwait(false);
            if (StartAsync != null)
            {
                await StartAsync.InvokeAsync(this, EventArgs.Empty).ConfigureAwait(false);
            }
        }
        catch (Exception error)
        {
            HlslStatusBridge.ReportFailure(
                "The HLSL language server could not restart: " + error.Message);
            throw;
        }
        finally
        {
            lifecycleGate.Release();
        }
    }

    internal async Task<JArray> GetDocumentSymbolsAsync(
        Uri documentUri,
        CancellationToken cancellationToken)
    {
        var currentRpc = Volatile.Read(ref rpc);
        if (currentRpc == null)
        {
            await rpcAttached.WaitAsync(cancellationToken).ConfigureAwait(false);
            currentRpc = Volatile.Read(ref rpc);
            if (currentRpc == null)
            {
                throw new InvalidOperationException(
                    "The HLSL language server connection is unavailable.");
            }

        }
        for (var attempt = 0; ; ++attempt)
        {
            try
            {
                var result = await currentRpc.InvokeWithParameterObjectAsync<JToken>(
                        "textDocument/documentSymbol",
                        new
                        {
                            textDocument = new
                            {
                                uri = documentUri.AbsoluteUri,
                            },
                        },
                        cancellationToken)
                    .ConfigureAwait(false);
                return result as JArray ?? new JArray();
            }
            catch (RemoteInvocationException error)
                when (error.ErrorCode == -32602 && attempt < 20)
            {
                await Task.Delay(250, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    internal async Task<MemoryLayoutModel> GetMemoryLayoutAsync(
        Uri documentUri,
        int line,
        int character,
        CancellationToken cancellationToken)
    {
        var currentRpc = Volatile.Read(ref rpc);
        if (currentRpc == null)
        {
            await rpcAttached.WaitAsync(cancellationToken).ConfigureAwait(false);
            currentRpc = Volatile.Read(ref rpc);
            if (currentRpc == null)
            {
                throw new InvalidOperationException(
                    "The HLSL language server connection is unavailable.");
            }
        }
        return await currentRpc.InvokeWithParameterObjectAsync<MemoryLayoutModel>(
                "hlsl/memoryLayout",
                new
                {
                    textDocument = new
                    {
                        uri = documentUri.AbsoluteUri,
                    },
                    position = new
                    {
                        line,
                        character,
                    },
                },
                cancellationToken)
            .ConfigureAwait(false);
    }

    internal async Task<MacroExpansionModel> GetMacroExpansionAsync(
        Uri documentUri,
        int line,
        int character,
        CancellationToken cancellationToken)
    {
        var currentRpc = Volatile.Read(ref rpc);
        if (currentRpc == null)
        {
            await rpcAttached.WaitAsync(cancellationToken).ConfigureAwait(false);
            currentRpc = Volatile.Read(ref rpc);
            if (currentRpc == null)
            {
                throw new InvalidOperationException(
                    "The HLSL language server connection is unavailable.");
            }
        }
        return await currentRpc.InvokeWithParameterObjectAsync<MacroExpansionModel>(
                "hlsl/macroExpansion",
                new
                {
                    textDocument = new
                    {
                        uri = documentUri.AbsoluteUri,
                    },
                    position = new
                    {
                        line,
                        character,
                    },
                },
                cancellationToken)
            .ConfigureAwait(false);
    }

    internal async Task<HlslCommandContextModel> GetCommandContextAsync(
        Uri documentUri,
        int line,
        int character,
        CancellationToken cancellationToken)
    {
        var currentRpc = Volatile.Read(ref rpc);
        if (currentRpc == null)
        {
            await rpcAttached.WaitAsync(cancellationToken).ConfigureAwait(false);
            currentRpc = Volatile.Read(ref rpc);
            if (currentRpc == null)
            {
                throw new InvalidOperationException(
                    "The HLSL language server connection is unavailable.");
            }
        }
        return await currentRpc.InvokeWithParameterObjectAsync<HlslCommandContextModel>(
                "hlsl/commandContext",
                new
                {
                    textDocument = new
                    {
                        uri = documentUri.AbsoluteUri,
                    },
                    position = new
                    {
                        line,
                        character,
                    },
                },
                cancellationToken)
            .ConfigureAwait(false);
    }

    // The server already analyzes the document's current (possibly unsaved)
    // snapshot and its active variant, so no position or variant parameter is
    // sent here; the response always reflects what would happen if the
    // document were compiled right now.
    internal async Task<CompilationInfoModel> GetCompilationInfoAsync(
        Uri documentUri,
        CancellationToken cancellationToken)
    {
        var currentRpc = Volatile.Read(ref rpc);
        if (currentRpc == null)
        {
            await rpcAttached.WaitAsync(cancellationToken).ConfigureAwait(false);
            currentRpc = Volatile.Read(ref rpc);
            if (currentRpc == null)
            {
                throw new InvalidOperationException(
                    "The HLSL language server connection is unavailable.");
            }
        }
        return await currentRpc.InvokeWithParameterObjectAsync<CompilationInfoModel>(
                "hlsl/compilationInfo",
                new
                {
                    textDocument = new
                    {
                        uri = documentUri.AbsoluteUri,
                    },
                },
                cancellationToken)
            .ConfigureAwait(false);
    }

    internal async Task<EffectiveShaderContextModel> GetEffectiveContextAsync(
        Uri documentUri,
        CancellationToken cancellationToken)
    {
        var currentRpc = Volatile.Read(ref rpc);
        if (currentRpc == null)
        {
            await rpcAttached.WaitAsync(cancellationToken).ConfigureAwait(false);
            currentRpc = Volatile.Read(ref rpc);
            if (currentRpc == null)
            {
                throw new InvalidOperationException(
                    "The HLSL language server connection is unavailable.");
            }
        }
        return await currentRpc.InvokeWithParameterObjectAsync<EffectiveShaderContextModel>(
                "hlsl/effectiveContext",
                new
                {
                    textDocument = new
                    {
                        uri = documentUri.AbsoluteUri,
                    },
                },
                cancellationToken)
            .ConfigureAwait(false);
    }

    internal async Task<HlslDxcRuntimeModel> GetDxcRuntimeAsync(
        CancellationToken cancellationToken)
    {
        var currentRpc = Volatile.Read(ref rpc);
        if (currentRpc == null)
        {
            await rpcAttached.WaitAsync(cancellationToken).ConfigureAwait(false);
            currentRpc = Volatile.Read(ref rpc);
            if (currentRpc == null)
            {
                throw new InvalidOperationException(
                    "The HLSL language server connection is unavailable.");
            }
        }
        return await currentRpc.InvokeWithParameterObjectAsync<HlslDxcRuntimeModel>(
                "hlsl/dxcRuntime",
                new { },
                cancellationToken)
            .ConfigureAwait(false);
    }

    // Mirrors GetCompilationInfoAsync: the server analyzes the document's
    // current (possibly unsaved) snapshot and its active variant, so no
    // position or variant parameter is sent here. This is a distinct
    // protocol request (hlsl/preprocessorExplorer), not a different
    // presentation of hlsl/compilationInfo's response.
    internal async Task<PreprocessorExplorerModel> GetPreprocessorExplorerAsync(
        Uri documentUri,
        CancellationToken cancellationToken)
    {
        var currentRpc = Volatile.Read(ref rpc);
        if (currentRpc == null)
        {
            await rpcAttached.WaitAsync(cancellationToken).ConfigureAwait(false);
            currentRpc = Volatile.Read(ref rpc);
            if (currentRpc == null)
            {
                throw new InvalidOperationException(
                    "The HLSL language server connection is unavailable.");
            }
        }
        return await currentRpc.InvokeWithParameterObjectAsync<PreprocessorExplorerModel>(
                "hlsl/preprocessorExplorer",
                new
                {
                    textDocument = new
                    {
                        uri = documentUri.AbsoluteUri,
                    },
                },
                cancellationToken)
            .ConfigureAwait(false);
    }

    // Mirrors GetCompilationInfoAsync/GetPreprocessorExplorerAsync: the
    // server reuses the document's already-configured entry point and the
    // exact compiler arguments hlsl/compilationInfo already resolved, so no
    // position/entry-point/profile override is sent here (see
    // docs/call-hierarchy.md, "no client-supplied entry point or duplicate
    // compiler config"). This is a distinct protocol request
    // (hlsl/entryPointDataFlow).
    internal async Task<EntryPointDataFlowModel> GetEntryPointDataFlowAsync(
        Uri documentUri,
        CancellationToken cancellationToken)
    {
        var currentRpc = Volatile.Read(ref rpc);
        if (currentRpc == null)
        {
            await rpcAttached.WaitAsync(cancellationToken).ConfigureAwait(false);
            currentRpc = Volatile.Read(ref rpc);
            if (currentRpc == null)
            {
                throw new InvalidOperationException(
                    "The HLSL language server connection is unavailable.");
            }
        }
        return await currentRpc.InvokeWithParameterObjectAsync<EntryPointDataFlowModel>(
                "hlsl/entryPointDataFlow",
                new
                {
                    textDocument = new
                    {
                        uri = documentUri.AbsoluteUri,
                    },
                },
                cancellationToken)
            .ConfigureAwait(false);
    }

    internal async Task<ComputeVisualizationModel> GetComputeVisualizationAsync(
        Uri documentUri,
        ComputeVisualizationOptions options,
        CancellationToken cancellationToken)
    {
        var currentRpc = Volatile.Read(ref rpc);
        if (currentRpc == null)
        {
            await rpcAttached.WaitAsync(cancellationToken).ConfigureAwait(false);
            currentRpc = Volatile.Read(ref rpc);
            if (currentRpc == null)
            {
                throw new InvalidOperationException(
                    "The HLSL language server connection is unavailable.");
            }
        }
        var parameters = new Dictionary<string, object>
        {
            ["textDocument"] = new Dictionary<string, object>
            {
                ["uri"] = documentUri.AbsoluteUri,
            },
        };
        if (options?.DispatchDimensions != null)
        {
            parameters["dispatchDimensions"] = new Dictionary<string, object>
            {
                ["x"] = options.DispatchDimensions.X,
                ["y"] = options.DispatchDimensions.Y,
                ["z"] = options.DispatchDimensions.Z,
            };
        }
        if (options?.HardwareProfile != null)
        {
            parameters["hardwareProfile"] = new Dictionary<string, object>
            {
                ["name"] = options.HardwareProfile.Name,
                ["waveSize"] = options.HardwareProfile.WaveSize,
                ["maxThreadsPerGroup"] = options.HardwareProfile.MaxThreadsPerGroup,
                ["maxThreadsPerComputeUnit"] =
                    options.HardwareProfile.MaxThreadsPerComputeUnit,
                ["maxGroupsPerComputeUnit"] =
                    options.HardwareProfile.MaxGroupsPerComputeUnit,
                ["sharedMemoryBytesPerComputeUnit"] =
                    options.HardwareProfile.SharedMemoryBytesPerComputeUnit,
            };
        }
        return await currentRpc.InvokeWithParameterObjectAsync<ComputeVisualizationModel>(
                "hlsl/computeVisualization",
                parameters,
                cancellationToken)
            .ConfigureAwait(false);
    }

    // The standard LSP error code the server uses to reject a stale
    // CallHierarchyItem (see docs/call-hierarchy.md,
    // "CallHierarchyItem.data: stable identity envelope") -- the item's
    // opaque data.generation no longer matches the root's current
    // generation because the root, an #include'd dependency, or the active
    // variant changed since the item was produced. Translated into
    // CallHierarchyContentModifiedException (a plain, LSP-agnostic
    // exception type defined in the Bootstrap assembly) so the tool window
    // can detect and render this specific, expected condition without
    // itself depending on StreamJsonRpc/RemoteInvocationException, keeping
    // the Bootstrap assembly isolated from LSP wire-protocol dependencies.
    private const int CallHierarchyContentModifiedErrorCode = -32801;

    // Standard TextDocumentPositionParams; the document must already be
    // open (its unsaved content is what gets analyzed), matching every
    // other position-based request this client issues.
    internal async Task<IReadOnlyList<CallHierarchyItemModel>> PrepareCallHierarchyAsync(
        Uri documentUri,
        int line,
        int character,
        CancellationToken cancellationToken)
    {
        var currentRpc = Volatile.Read(ref rpc);
        if (currentRpc == null)
        {
            await rpcAttached.WaitAsync(cancellationToken).ConfigureAwait(false);
            currentRpc = Volatile.Read(ref rpc);
            if (currentRpc == null)
            {
                throw new InvalidOperationException(
                    "The HLSL language server connection is unavailable.");
            }
        }
        try
        {
            return await currentRpc.InvokeWithParameterObjectAsync<IReadOnlyList<CallHierarchyItemModel>>(
                    "textDocument/prepareCallHierarchy",
                    new
                    {
                        textDocument = new
                        {
                            uri = documentUri.AbsoluteUri,
                        },
                        position = new
                        {
                            line,
                            character,
                        },
                    },
                    cancellationToken)
                .ConfigureAwait(false);
        }
        catch (RemoteInvocationException error)
            when (error.ErrorCode == CallHierarchyContentModifiedErrorCode)
        {
            throw new CallHierarchyContentModifiedException(error.Message);
        }
    }

    // Accepts a CallHierarchyItemModel previously returned by
    // PrepareCallHierarchyAsync/GetIncomingCallsAsync/GetOutgoingCallsAsync
    // and round-trips its opaque `data` envelope unmodified -- ToWireCallHierarchyItem
    // never inspects or reconstructs it, only forwards the exact JToken this
    // client received. Every field is written with its literal lowercase
    // wire name (matching every other custom request in this client),
    // since a plain C# object's PascalCase property names are not
    // automatically recased by this JsonRpc connection's formatter.
    internal async Task<IReadOnlyList<CallHierarchyIncomingCallModel>> GetIncomingCallsAsync(
        CallHierarchyItemModel item,
        CancellationToken cancellationToken)
    {
        var currentRpc = Volatile.Read(ref rpc);
        if (currentRpc == null)
        {
            await rpcAttached.WaitAsync(cancellationToken).ConfigureAwait(false);
            currentRpc = Volatile.Read(ref rpc);
            if (currentRpc == null)
            {
                throw new InvalidOperationException(
                    "The HLSL language server connection is unavailable.");
            }
        }
        try
        {
            return await currentRpc.InvokeWithParameterObjectAsync<IReadOnlyList<CallHierarchyIncomingCallModel>>(
                    "callHierarchy/incomingCalls",
                    new
                    {
                        item = ToWireCallHierarchyItem(item),
                    },
                    cancellationToken)
                .ConfigureAwait(false);
        }
        catch (RemoteInvocationException error)
            when (error.ErrorCode == CallHierarchyContentModifiedErrorCode)
        {
            throw new CallHierarchyContentModifiedException(error.Message);
        }
    }

    // Mirrors GetIncomingCallsAsync exactly, for the distinct
    // callHierarchy/outgoingCalls request.
    internal async Task<IReadOnlyList<CallHierarchyOutgoingCallModel>> GetOutgoingCallsAsync(
        CallHierarchyItemModel item,
        CancellationToken cancellationToken)
    {
        var currentRpc = Volatile.Read(ref rpc);
        if (currentRpc == null)
        {
            await rpcAttached.WaitAsync(cancellationToken).ConfigureAwait(false);
            currentRpc = Volatile.Read(ref rpc);
            if (currentRpc == null)
            {
                throw new InvalidOperationException(
                    "The HLSL language server connection is unavailable.");
            }
        }
        try
        {
            return await currentRpc.InvokeWithParameterObjectAsync<IReadOnlyList<CallHierarchyOutgoingCallModel>>(
                    "callHierarchy/outgoingCalls",
                    new
                    {
                        item = ToWireCallHierarchyItem(item),
                    },
                    cancellationToken)
                .ConfigureAwait(false);
        }
        catch (RemoteInvocationException error)
            when (error.ErrorCode == CallHierarchyContentModifiedErrorCode)
        {
            throw new CallHierarchyContentModifiedException(error.Message);
        }
    }

    private static object ToWireCallHierarchyItem(CallHierarchyItemModel item) => new
    {
        name = item?.Name,
        kind = item?.Kind ?? 0,
        detail = item?.Detail,
        uri = item?.Uri,
        range = ToWireRange(item?.Range),
        selectionRange = ToWireRange(item?.SelectionRange),
        data = item?.Data,
    };

    private static object ToWireRange(CompilationSourceRangeModel range)
        => range == null
            ? null
            : new
            {
                start = new
                {
                    line = range.Start?.Line ?? 0,
                    character = range.Start?.Character ?? 0,
                },
                end = new
                {
                    line = range.End?.Line ?? 0,
                    character = range.End?.Character ?? 0,
                },
            };

    public async Task OnLoadedAsync()
    {
        await lifecycleGate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (StartAsync != null)
            {
                await StartAsync.InvokeAsync(this, EventArgs.Empty).ConfigureAwait(false);
            }
        }
        finally
        {
            lifecycleGate.Release();
        }
    }

    public Task<Connection> ActivateAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        lock (serverProcessGate)
        {
            if (stopping)
            {
                throw new InvalidOperationException(
                    "The HLSL language server is still being stopped.");
            }
            if (serverProcess != null)
            {
                if (!serverProcess.HasExited)
                {
                    throw new InvalidOperationException(
                        "The HLSL language server already has an active connection.");
                }
                serverProcess.Dispose();
                serverProcess = null;
            }
            rpcAttached.Reset();
            Volatile.Write(ref rpc, null);
            return Task.FromResult(ActivateServer());
        }
    }

    private Connection ActivateServer()
    {
        HlslStatusBridge.ReportLifecycle(HlslLifecycleState.Starting);

        try
        {
            var extensionDirectory =
                Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            var serverDirectory = Path.GetFullPath(
                Path.Combine(extensionDirectory, "..", "Server"));
            var serverPath = Path.Combine(serverDirectory, "hlsl-lsp.exe");
            if (!File.Exists(serverPath))
            {
                throw new FileNotFoundException(
                    "The bundled HLSL-LSP server was not found.",
                    serverPath);
            }

            var arguments = "--disable-semantic-tokens";
            var runtimeDirectory = Volatile.Read(ref dxcRuntimeDirectory);
            if (!string.IsNullOrWhiteSpace(runtimeDirectory))
            {
                var resolved = ResolveRuntimeDirectory(runtimeDirectory);
                arguments += $" --dxc-runtime \"{resolved}\"";
            }

            var startInfo = new ProcessStartInfo
            {
                FileName = serverPath,
                Arguments = arguments,
                WorkingDirectory = serverDirectory,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };

            var process = new Process { StartInfo = startInfo };
            process.EnableRaisingEvents = true;
            process.Exited += (_, _) =>
            {
                int exitCode;
                lock (serverProcessGate)
                {
                    if (stopping || !IsCurrentServerProcess(serverProcess, process))
                    {
                        return;
                    }
                    exitCode = process.ExitCode;
                }
                onConnectionStateChanged?.Invoke(false);
                HlslStatusBridge.ReportFailure(
                    $"The HLSL language server exited unexpectedly " +
                    $"(exit code {exitCode}).");
            };
            process.ErrorDataReceived += (_, eventArgs) =>
            {
                if (!string.IsNullOrEmpty(eventArgs.Data))
                {
                    Debug.WriteLine($"HLSL-LSP: {eventArgs.Data}");
                    HlslStatusBridge.AppendOutput(eventArgs.Data);
                }
            };
            if (!process.Start())
            {
                process.Dispose();
                throw new InvalidOperationException(
                    "Visual Studio could not start HLSL-LSP.");
            }

            Volatile.Write(ref serverProcess, process);
            process.BeginErrorReadLine();
            return new Connection(
                process.StandardOutput.BaseStream,
                process.StandardInput.BaseStream);
        }
        catch (Exception error)
        {
            HlslStatusBridge.ReportFailure(
                "The HLSL language server could not start: " + error.Message);
            throw;
        }
    }

    internal static bool IsCurrentServerProcess(
        Process current,
        Process exited)
        => ReferenceEquals(current, exited);

    public Task OnServerInitializedAsync()
    {
        onConnectionStateChanged?.Invoke(true);
        HlslStatusBridge.ReportLifecycle(HlslLifecycleState.Connected);
        return Task.CompletedTask;
    }

    public Task<InitializationFailureContext> OnServerInitializeFailedAsync(
        ILanguageClientInitializationInfo initializationState)
    {
        onConnectionStateChanged?.Invoke(false);
        var details = initializationState.InitializationException?.Message;
        HlslStatusBridge.ReportFailure(
            string.IsNullOrEmpty(details)
                ? "HLSL-LSP failed to initialize."
                : "HLSL-LSP failed to initialize: " + details);
        var context = new InitializationFailureContext
        {
            FailureMessage = string.IsNullOrEmpty(details)
                ? "HLSL-LSP failed to initialize."
                : $"HLSL-LSP failed to initialize: {details}",
        };
        return Task.FromResult(context);
    }

    public async Task StopServerAsync()
    {
        await lifecycleGate.WaitAsync().ConfigureAwait(false);
        try
        {
            await StopServerCoreAsync().ConfigureAwait(false);
        }
        catch (Exception error)
        {
            HlslStatusBridge.ReportFailure(
                "The HLSL language server could not stop: " + error.Message);
            throw;
        }
        finally
        {
            lifecycleGate.Release();
        }
    }

    private async Task StopServerCoreAsync(Action configureNextStart = null)
    {
        Process process;
        lock (serverProcessGate)
        {
            stopping = true;
            process = serverProcess;
        }
        try
        {
            // Let the host finish shutdown before closing its transport. Killing
            // first is treated as a crash and can start competing recovery.
            if (StopAsync != null)
            {
                await StopAsync.InvokeAsync(this, EventArgs.Empty).ConfigureAwait(false);
            }
            lock (serverProcessGate)
            {
                serverProcess = null;
                rpcAttached.Reset();
                Volatile.Write(ref rpc, null);
            }
            onConnectionStateChanged?.Invoke(false);
            if (process != null)
            {
                await Task.Run(() =>
                {
                    try
                    {
                        if (!process.HasExited)
                        {
                            process.Kill();
                            process.WaitForExit();
                        }
                    }
                    finally
                    {
                        process.Dispose();
                    }
                }).ConfigureAwait(false);
            }
            configureNextStart?.Invoke();
        }
        finally
        {
            lock (serverProcessGate)
            {
                stopping = false;
            }
        }
    }

    private static string ResolveRuntimeDirectory(string directory)
    {
        var resolved = Path.GetFullPath(directory);
        if (!Directory.Exists(resolved))
        {
            throw new DirectoryNotFoundException(
                $"The configured DXC runtime directory was not found: {resolved}");
        }

        var compiler = Path.Combine(resolved, "dxcompiler.dll");
        if (!File.Exists(compiler))
        {
            throw new FileNotFoundException(
                $"The DXC runtime directory does not contain dxcompiler.dll: {resolved}",
                compiler);
        }

        var dxil = Path.Combine(resolved, "dxil.dll");
        if (!File.Exists(dxil))
        {
            throw new FileNotFoundException(
                $"The DXC runtime directory does not contain dxil.dll: {resolved}",
                dxil);
        }

        return resolved;
    }

    public sealed class RuntimeRestartParams
    {
        [JsonPropertyName("directory")]
        public string Directory { get; set; }

        [JsonPropertyName("reason")]
        public string Reason { get; set; }
    }

    public sealed class ActiveVariantChangedParams
    {
        [JsonPropertyName("variant")]
        public string Variant { get; set; }
    }

    public sealed class ConfigurationChangedParams
    {
        [JsonPropertyName("uris")]
        public string[] Uris { get; set; }
    }

    private sealed class HlslCustomMessageTarget
    {
        private readonly Func<string, string, Task> onRuntimeRestartRequested;
        private readonly Func<string, Task> onActiveVariantChanged;
        private readonly Func<Task> onConfigurationChanged;

        public HlslCustomMessageTarget(
            Func<string, string, Task> runtimeRestartHandler,
            Func<string, Task> activeVariantChangedHandler,
            Func<Task> configurationChangedHandler)
        {
            onRuntimeRestartRequested = runtimeRestartHandler;
            onActiveVariantChanged = activeVariantChangedHandler;
            onConfigurationChanged = configurationChangedHandler;
        }

        [JsonRpcMethod(
            "hlsl/dxcRuntimeRestartRequired",
            UseSingleObjectParameterDeserialization = true)]
        public Task RuntimeRestartRequiredAsync(RuntimeRestartParams parameters)
        {
            if (onRuntimeRestartRequested == null)
            {
                return Task.CompletedTask;
            }
            return onRuntimeRestartRequested(
                parameters?.Directory ?? string.Empty,
                parameters?.Reason ?? string.Empty);
        }

        // Sent once after a successful hlsl-lsp.selectVariant executeCommand
        // so the client's own durable/cached active variant (and any status
        // UI showing it) converges to the server's authoritative value,
        // exactly as it would after using the existing variant picker.
        [JsonRpcMethod(
            "hlsl/activeVariantChanged",
            UseSingleObjectParameterDeserialization = true)]
        public Task ActiveVariantChangedAsync(ActiveVariantChangedParams parameters)
        {
            if (onActiveVariantChanged == null)
            {
                return Task.CompletedTask;
            }
            return onActiveVariantChanged(parameters?.Variant ?? string.Empty);
        }

        [JsonRpcMethod(
            "hlsl/configurationChanged",
            UseSingleObjectParameterDeserialization = true)]
        public Task ConfigurationChangedAsync(ConfigurationChangedParams parameters)
        {
            _ = parameters;
            return onConfigurationChanged != null
                ? onConfigurationChanged()
                : Task.CompletedTask;
        }
    }
}
