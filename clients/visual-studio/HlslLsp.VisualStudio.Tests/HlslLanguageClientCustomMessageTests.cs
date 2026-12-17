using System;
using System.Threading;
using System.Threading.Tasks;
using Nerdbank.Streams;
using Newtonsoft.Json.Linq;
using StreamJsonRpc;
using Xunit;

namespace HlslLsp.VisualStudio.Tests;

// Exercises the real StreamJsonRpc wiring HlslLanguageClient relies on for
// server-owned custom notifications (hlsl/activeVariantChanged,
// hlsl/dxcRuntimeRestartRequired) and for the client-to-server
// hlsl/didChangeActiveVariant notification it sends. These run two JsonRpc
// instances over an in-memory duplex stream and drive them through the exact
// production entry points (CustomMessageTarget, AttachForCustomMessageAsync,
// UpdateActiveVariantAsync) that Visual Studio's generic LSP client uses, so
// this is concrete protocol-level evidence of correct custom-notification
// dispatch rather than an assertion that "the SDK generically supports it".
public sealed class HlslLanguageClientCustomMessageTests : IDisposable
{
    private readonly System.IO.Stream serverStream;
    private readonly System.IO.Stream clientStream;

    public HlslLanguageClientCustomMessageTests()
    {
        (serverStream, clientStream) = FullDuplexStream.CreatePair();
    }

    public void Dispose()
    {
        serverStream.Dispose();
        clientStream.Dispose();
    }

    private static async Task<bool> WaitOrTimeoutAsync(Task signal)
    {
        var completed = await Task.WhenAny(signal, Task.Delay(TimeSpan.FromSeconds(5)))
            .ConfigureAwait(false);
        return completed == signal;
    }

    private JsonRpc CreateClientRpc(object target, bool systemTextJson)
    {
        IJsonRpcMessageFormatter formatter = systemTextJson
            ? new SystemTextJsonFormatter()
            : new JsonMessageFormatter();
        var clientRpc = new JsonRpc(
            new HeaderDelimitedMessageHandler(clientStream, clientStream, formatter),
            target);
        if (formatter is SystemTextJsonFormatter systemFormatter)
        {
            systemFormatter.JsonSerializerOptions.MakeReadOnly(populateMissingResolver: true);
        }
        return clientRpc;
    }

    [Fact]
    public async Task ClientDocumentSymbolsRequestPreservesHierarchy()
    {
        var client = new HlslLanguageClient(
            "2021", string.Empty, string.Empty,
            (_, _) => Task.CompletedTask, _ => Task.CompletedTask);
        using var serverRpc = new JsonRpc(serverStream, serverStream, new DocumentSymbolTarget());
        using var clientRpc = new JsonRpc(clientStream);
        serverRpc.StartListening();
        clientRpc.StartListening();
        await client.AttachForCustomMessageAsync(clientRpc);

        var symbols = await client.GetDocumentSymbolsAsync(
            new Uri("file:///C:/shader.comp"),
            CancellationToken.None);

        Assert.Equal("Outer", (string)symbols[0]["name"]);
        Assert.Equal("member", (string)symbols[0]["children"][0]["name"]);
        Assert.Null(symbols[0]["location"]);
    }

    [Fact]
    public void InitializationOptions_IncludeEveryInlayHintCategory()
    {
        var hints = new HlslLsp.VisualStudio.Bootstrap.InlayHintOptionsSnapshot(
            true, false, true, false, true, false, true);
        var client = new HlslLanguageClient(
            "2021",
            string.Empty,
            string.Empty,
            hints,
            (_, _) => Task.CompletedTask,
            _ => Task.CompletedTask);

        var options = JObject.FromObject(client.InitializationOptions);
        var actual = options["hlsl"]?["inlayHints"];

        Assert.NotNull(actual);
        Assert.True(actual.Value<bool>("types"));
        Assert.False(actual.Value<bool>("parameters"));
        Assert.True(actual.Value<bool>("matrixOrientation"));
        Assert.False(actual.Value<bool>("registers"));
        Assert.True(actual.Value<bool>("packedOffsets"));
        Assert.False(actual.Value<bool>("arrayStrides"));
        Assert.True(actual.Value<bool>("activeVariant"));
    }

    [Fact]
    public async Task CompilerSettings_FollowProjectByDefaultAndSurviveInlayChanges()
    {
        var client = new HlslLanguageClient(
            "2021", string.Empty, string.Empty,
            (_, _) => Task.CompletedTask, _ => Task.CompletedTask);
        var initial = JObject.FromObject(client.InitializationOptions);
        Assert.Null(initial["hlsl"]?["compilerBackend"]);
        Assert.Null(initial["hlsl"]?["fxcRuntimePath"]);

        await client.UpdateCompilerSettingsAsync("fxc", @"C:\compiler.dll");
        await client.UpdateInlayHintsAsync(
            new HlslLsp.VisualStudio.Bootstrap.InlayHintOptionsSnapshot(
                true, false, false, false, false, false, true));
        var updated = JObject.FromObject(client.InitializationOptions);
        Assert.Equal("fxc", updated["hlsl"]?.Value<string>("compilerBackend"));
        Assert.Equal(@"C:\compiler.dll", updated["hlsl"]?.Value<string>("fxcRuntimePath"));
        await client.UpdateCompilerSettingsAsync("", "");
        var cleared = JObject.FromObject(client.InitializationOptions);
        Assert.Null(cleared["hlsl"]?["compilerBackend"]);
        Assert.Null(cleared["hlsl"]?["fxcRuntimePath"]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ServerActiveVariantChangedNotification_UpdatesClientStateAndInvokesCallback(
        bool systemTextJson)
    {
        string observedVariant = null;
        var callbackInvoked = new TaskCompletionSource<bool>();
        var client = new HlslLanguageClient(
            "2021",
            string.Empty,
            string.Empty,
            (_, _) => Task.CompletedTask,
            variant =>
            {
                observedVariant = variant;
                callbackInvoked.TrySetResult(true);
                return Task.CompletedTask;
            });

        using var serverRpc = new JsonRpc(serverStream);
        using var clientRpc = CreateClientRpc(client.CustomMessageTarget, systemTextJson);
        serverRpc.StartListening();
        clientRpc.StartListening();
        await client.AttachForCustomMessageAsync(clientRpc);

        await serverRpc.NotifyWithParameterObjectAsync(
            "hlsl/activeVariantChanged",
            new { variant = "Alpha" });

        Assert.True(await WaitOrTimeoutAsync(callbackInvoked.Task));
        Assert.Equal("Alpha", observedVariant);
        Assert.Equal("Alpha", client.ActiveVariant);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ServerActiveVariantChangedNotification_NullVariantClearsClientState(
        bool systemTextJson)
    {
        string observedVariant = "not-called";
        var callbackInvoked = new TaskCompletionSource<bool>();
        var client = new HlslLanguageClient(
            "2021",
            string.Empty,
            "Alpha",
            (_, _) => Task.CompletedTask,
            variant =>
            {
                observedVariant = variant;
                callbackInvoked.TrySetResult(true);
                return Task.CompletedTask;
            });

        using var serverRpc = new JsonRpc(serverStream);
        using var clientRpc = CreateClientRpc(client.CustomMessageTarget, systemTextJson);
        serverRpc.StartListening();
        clientRpc.StartListening();
        await client.AttachForCustomMessageAsync(clientRpc);

        await serverRpc.NotifyWithParameterObjectAsync(
            "hlsl/activeVariantChanged",
            new { variant = (string)null });

        Assert.True(await WaitOrTimeoutAsync(callbackInvoked.Task));
        Assert.Equal(string.Empty, observedVariant);
        Assert.Equal(string.Empty, client.ActiveVariant);
    }

    [Fact]
    public async Task ClientUpdateActiveVariantAsync_SendsDidChangeActiveVariantNotificationToServer()
    {
        var client = new HlslLanguageClient(
            "2021",
            string.Empty,
            string.Empty,
            (_, _) => Task.CompletedTask,
            _ => Task.CompletedTask);

        var received = new TaskCompletionSource<string>();
        var captureTarget = new DidChangeActiveVariantCaptureTarget(received);
        using var serverRpc = new JsonRpc(serverStream, serverStream, captureTarget);
        using var clientRpc = new JsonRpc(clientStream);
        serverRpc.StartListening();
        clientRpc.StartListening();
        await client.AttachForCustomMessageAsync(clientRpc);

        await client.UpdateActiveVariantAsync("Beta");

        var completed = await Task.WhenAny(received.Task, Task.Delay(TimeSpan.FromSeconds(5)));
        Assert.Same(received.Task, completed);
        Assert.Equal("Beta", await received.Task);
    }

    [Fact]
    public async Task ClientConfigurationFileSave_SendsWatchedFileNotificationToServer()
    {
        var client = new HlslLanguageClient(
            "2021",
            string.Empty,
            string.Empty,
            (_, _) => Task.CompletedTask,
            _ => Task.CompletedTask);

        var received = new TaskCompletionSource<string>();
        var captureTarget = new WatchedFileCaptureTarget(received);
        using var serverRpc = new JsonRpc(serverStream, serverStream, captureTarget);
        using var clientRpc = new JsonRpc(clientStream);
        serverRpc.StartListening();
        clientRpc.StartListening();
        await client.AttachForCustomMessageAsync(clientRpc);

        var uri = new Uri("file:///workspace/shadertoolsconfig.json");
        await client.NotifyConfigurationFileChangedAsync(uri);

        Assert.True(await WaitOrTimeoutAsync(received.Task));
        Assert.Equal(uri.AbsoluteUri, await received.Task);
    }

    [Fact]
    public async Task ClientCommandContextRequest_SendsDocumentAndCaretPosition()
    {
        var client = new HlslLanguageClient(
            "2021",
            string.Empty,
            string.Empty,
            (_, _) => Task.CompletedTask,
            _ => Task.CompletedTask);
        var received = new TaskCompletionSource<CommandContextParams>();
        var captureTarget = new CommandContextCaptureTarget(received);
        using var serverRpc = new JsonRpc(serverStream, serverStream, captureTarget);
        using var clientRpc = new JsonRpc(clientStream);
        serverRpc.StartListening();
        clientRpc.StartListening();
        await client.AttachForCustomMessageAsync(clientRpc);

        var uri = new Uri("file:///workspace/shader.hlsl");
        var result = await client.GetCommandContextAsync(
            uri,
            7,
            11,
            CancellationToken.None);

        Assert.True(await WaitOrTimeoutAsync(received.Task));
        var parameters = await received.Task;
        Assert.Equal(uri.AbsoluteUri, parameters.TextDocument.Uri);
        Assert.Equal(7, parameters.Position.Line);
        Assert.Equal(11, parameters.Position.Character);
        Assert.True(result.CallHierarchyAvailable);
        Assert.Equal("helper", result.CallableName);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ServerDxcRuntimeRestartRequiredNotification_InvokesCallback(
        bool systemTextJson)
    {
        // Regression coverage for the pre-existing notification that
        // hlsl/activeVariantChanged now reuses the same dispatch pattern from.
        string observedDirectory = null;
        string observedReason = null;
        var callbackInvoked = new TaskCompletionSource<bool>();
        var client = new HlslLanguageClient(
            "2021",
            string.Empty,
            string.Empty,
            (directory, reason) =>
            {
                observedDirectory = directory;
                observedReason = reason;
                callbackInvoked.TrySetResult(true);
                return Task.CompletedTask;
            },
            _ => Task.CompletedTask);

        using var serverRpc = new JsonRpc(serverStream);
        using var clientRpc = CreateClientRpc(client.CustomMessageTarget, systemTextJson);
        serverRpc.StartListening();
        clientRpc.StartListening();
        await client.AttachForCustomMessageAsync(clientRpc);

        await serverRpc.NotifyWithParameterObjectAsync(
            "hlsl/dxcRuntimeRestartRequired",
            new { directory = @"C:\runtime", reason = "configuration changed" });

        Assert.True(await WaitOrTimeoutAsync(callbackInvoked.Task));
        Assert.Equal(@"C:\runtime", observedDirectory);
        Assert.Equal("configuration changed", observedReason);
    }

    [Fact]
    public async Task ServerConfigurationChangedNotification_InvokesCallback()
    {
        var callbackInvoked = new TaskCompletionSource<bool>();
        var client = new HlslLanguageClient(
            "2021",
            string.Empty,
            string.Empty,
            (_, _) => Task.CompletedTask,
            _ => Task.CompletedTask,
            () =>
            {
                callbackInvoked.TrySetResult(true);
                return Task.CompletedTask;
            });

        using var serverRpc = new JsonRpc(serverStream);
        using var clientRpc = new JsonRpc(clientStream, clientStream, client.CustomMessageTarget);
        serverRpc.StartListening();
        clientRpc.StartListening();
        await client.AttachForCustomMessageAsync(clientRpc);

        await serverRpc.NotifyWithParameterObjectAsync(
            "hlsl/configurationChanged",
            new { uris = new[] { "file:///workspace/shadertoolsconfig.json" } });

        Assert.True(await WaitOrTimeoutAsync(callbackInvoked.Task));
    }

    [Fact]
    public async Task ClientDxcRuntimeRequest_DeserializesRuntimeIdentity()
    {
        var client = new HlslLanguageClient(
            "2021",
            string.Empty,
            string.Empty,
            (_, _) => Task.CompletedTask,
            _ => Task.CompletedTask);
        using var serverRpc = new JsonRpc(
            serverStream,
            serverStream,
            new DxcRuntimeTarget());
        using var clientRpc = new JsonRpc(clientStream);
        serverRpc.StartListening();
        clientRpc.StartListening();
        await client.AttachForCustomMessageAsync(clientRpc);

        var runtime = await client.GetDxcRuntimeAsync(CancellationToken.None);

        Assert.Equal("bundled", runtime.Source);
        Assert.Equal("1.9.2607.13", runtime.Version);
        Assert.False(runtime.RequiresRestart);
    }

    [Fact]
    public async Task RuntimeRestart_FailedHostStopKeepsExistingRpcUsable()
    {
        var client = new HlslLanguageClient(
            "2021", string.Empty, string.Empty,
            (_, _) => Task.CompletedTask, _ => Task.CompletedTask);
        using var serverRpc = new JsonRpc(serverStream, serverStream, new DxcRuntimeTarget());
        using var clientRpc = new JsonRpc(clientStream);
        serverRpc.StartListening();
        clientRpc.StartListening();
        await client.AttachForCustomMessageAsync(clientRpc);
        client.StopAsync += (_, _) =>
            Task.FromException(new InvalidOperationException("Host stop failed"));

        await Assert.ThrowsAsync<AggregateException>(
            () => client.RestartWithRuntimeAsync("202x", @"C:\runtime"));

        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var runtime = await client.GetDxcRuntimeAsync(cancellation.Token);
        Assert.Equal("bundled", runtime.Source);
        Assert.Equal("1.9.2607.13", runtime.Version);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LanguageVersionUpdate_DuringRuntimeRestartReachesReplacementConnection(
        bool updateDuringHostStop)
    {
        var client = new HlslLanguageClient(
            "2021", string.Empty, string.Empty,
            (_, _) => Task.CompletedTask, _ => Task.CompletedTask);
        using var oldServerRpc = new JsonRpc(serverStream);
        using var oldClientRpc = new JsonRpc(clientStream);
        oldServerRpc.StartListening();
        oldClientRpc.StartListening();
        await client.AttachForCustomMessageAsync(oldClientRpc);

        var (replacementServerStream, replacementClientStream) = FullDuplexStream.CreatePair();
        using var serverTransport = replacementServerStream;
        using var clientTransport = replacementClientStream;
        var received = new TaskCompletionSource<string>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        using var replacementServerRpc = new JsonRpc(
            serverTransport, serverTransport, new LanguageVersionCaptureTarget(received));
        using var replacementClientRpc = new JsonRpc(clientTransport);
        replacementServerRpc.StartListening();
        replacementClientRpc.StartListening();
        var finishHostPhase = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        client.StopAsync += (_, _) =>
            updateDuringHostStop ? finishHostPhase.Task : Task.CompletedTask;
        client.StartAsync += async (_, _) =>
        {
            if (!updateDuringHostStop)
            {
                await finishHostPhase.Task;
            }
            await client.AttachForCustomMessageAsync(replacementClientRpc);
        };

        var restart = client.RestartWithRuntimeAsync("2021", @"C:\runtime");
        var update = client.UpdateLanguageVersionAsync("202x");
        finishHostPhase.TrySetResult(true);
        await Task.WhenAll(restart, update);

        var options = JObject.FromObject(client.InitializationOptions);
        Assert.Equal("202x", options["hlsl"]?.Value<string>("languageVersion"));
        Assert.True(await WaitOrTimeoutAsync(received.Task));
        Assert.Equal("202x", await received.Task);
    }

    private sealed class LanguageVersionCaptureTarget
    {
        private readonly TaskCompletionSource<string> received;

        public LanguageVersionCaptureTarget(TaskCompletionSource<string> received)
        {
            this.received = received;
        }

        [JsonRpcMethod(
            "hlsl/didChangeClientDefaults",
            UseSingleObjectParameterDeserialization = true)]
        public void DidChangeClientDefaults(JObject parameters)
        {
            received.TrySetResult(parameters["hlsl"]?.Value<string>("languageVersion"));
        }
    }

    private sealed class DidChangeActiveVariantCaptureTarget
    {
        private readonly TaskCompletionSource<string> received;

        public DidChangeActiveVariantCaptureTarget(TaskCompletionSource<string> received)
        {
            this.received = received;
        }

        [JsonRpcMethod(
            "hlsl/didChangeActiveVariant",
            UseSingleObjectParameterDeserialization = true)]
        public void DidChangeActiveVariant(DidChangeActiveVariantParams parameters)
        {
            received.TrySetResult(parameters?.Variant ?? string.Empty);
        }
    }

    private sealed class DocumentSymbolTarget
    {
        [JsonRpcMethod(
            "textDocument/documentSymbol",
            UseSingleObjectParameterDeserialization = true)]
        public JArray DocumentSymbols(object parameters) => JArray.Parse(@"[
            {
                'name': 'Outer', 'kind': 23,
                'range': { 'start': { 'line': 0, 'character': 0 }, 'end': { 'line': 2, 'character': 1 } },
                'selectionRange': { 'start': { 'line': 0, 'character': 7 }, 'end': { 'line': 0, 'character': 12 } },
                'children': [{
                    'name': 'member', 'kind': 8,
                    'range': { 'start': { 'line': 1, 'character': 0 }, 'end': { 'line': 1, 'character': 12 } },
                    'selectionRange': { 'start': { 'line': 1, 'character': 6 }, 'end': { 'line': 1, 'character': 12 } }
                }]
            }
        ]");
    }

    private sealed class DxcRuntimeTarget
    {
        [JsonRpcMethod(
            "hlsl/dxcRuntime",
            UseSingleObjectParameterDeserialization = true)]
        public HlslLsp.VisualStudio.Bootstrap.HlslDxcRuntimeModel DxcRuntime(
            object parameters)
            => new()
            {
                Source = "bundled",
                Version = "1.9.2607.13",
            };
    }

    private sealed class WatchedFileCaptureTarget
    {
        private readonly TaskCompletionSource<string> received;

        public WatchedFileCaptureTarget(TaskCompletionSource<string> received)
        {
            this.received = received;
        }

        [JsonRpcMethod(
            "workspace/didChangeWatchedFiles",
            UseSingleObjectParameterDeserialization = true)]
        public void DidChangeWatchedFiles(DidChangeWatchedFilesParams parameters)
        {
            received.TrySetResult(parameters?.Changes?[0]?.Uri);
        }
    }

    private sealed class CommandContextCaptureTarget
    {
        private readonly TaskCompletionSource<CommandContextParams> received;

        public CommandContextCaptureTarget(
            TaskCompletionSource<CommandContextParams> received)
        {
            this.received = received;
        }

        [JsonRpcMethod(
            "hlsl/commandContext",
            UseSingleObjectParameterDeserialization = true)]
        public HlslLsp.VisualStudio.Bootstrap.HlslCommandContextModel CommandContext(
            CommandContextParams parameters)
        {
            received.TrySetResult(parameters);
            return new HlslLsp.VisualStudio.Bootstrap.HlslCommandContextModel
            {
                CallHierarchyAvailable = true,
                CallableName = "helper",
            };
        }
    }

    private sealed class DidChangeActiveVariantParams
    {
        public string Variant { get; set; }
    }

    private sealed class DidChangeWatchedFilesParams
    {
        public FileEvent[] Changes { get; set; }
    }

    private sealed class FileEvent
    {
        public string Uri { get; set; }

        public int Type { get; set; }
    }

    private sealed class CommandContextParams
    {
        public TextDocumentParams TextDocument { get; set; }

        public PositionParams Position { get; set; }
    }

    private sealed class TextDocumentParams
    {
        public string Uri { get; set; }
    }

    private sealed class PositionParams
    {
        public int Line { get; set; }

        public int Character { get; set; }
    }
}
