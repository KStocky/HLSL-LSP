using System;
using System.Threading;
using System.Threading.Tasks;
using HlslLsp.VisualStudio.Bootstrap;
using Nerdbank.Streams;
using Newtonsoft.Json;
using StreamJsonRpc;
using Xunit;

namespace HlslLsp.VisualStudio.Tests;

public sealed class ProtocolSerializationTests
{
    private static readonly Uri DocumentUri = new("file:///C:/shader.hlsl");

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MacroCommand_PreservesAvailabilityAndExpansion(bool systemTextJson)
    {
        await WithClientAsync(systemTextJson, async (client, token) =>
        {
            var context = await client.GetCommandContextAsync(DocumentUri, 79, 14, token);

            Assert.True(context.MacroExpansionAvailable);
            Assert.Equal("TUP_BIND", context.MacroName);
            var presentation = HlslCommandPresentation.Evaluate(
                HlslCommandKind.MacroExpansion, true, true, context);
            Assert.True(presentation.Visible);
            Assert.True(presentation.Enabled);

            var expansion = await client.GetMacroExpansionAsync(DocumentUri, 79, 14, token);

            Assert.Equal("TUP_BIND", expansion.Name);
            Assert.Equal("TUP_BIND(value, p)", expansion.Invocation);
            Assert.Equal("const auto p = value;", expansion.Expansion);
            Assert.Equal("TupleTest", expansion.Context.EntryPoint);
            Assert.Equal("cs_6_6", expansion.Context.TargetProfile);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Status_PreservesRuntimeAndNestedConfiguration(bool systemTextJson)
    {
        await WithClientAsync(systemTextJson, async (client, token) =>
        {
            var runtime = await client.GetDxcRuntimeAsync(token);

            Assert.Equal("bundled", runtime.Source);
            Assert.Equal("1.11.1", runtime.Version);
            Assert.False(runtime.RequiresRestart);
            Assert.Null(runtime.Error);

            var context = await client.GetEffectiveContextAsync(DocumentUri, token);

            Assert.Equal(DocumentUri.AbsoluteUri, context.DocumentUri);
            Assert.Equal("shader.hlsl", context.File);
            Assert.Equal("dxc", context.CompilerBackend);
            Assert.Equal("TupleTest", context.EntryPoint);
            Assert.Equal("cs_6_6", context.TargetProfile);
            Assert.Equal("file:///C:/shadertoolsconfig.json", context.ConfigurationUri);
            Assert.Equal("file group", context.Origins.EntryPoint.Label);
            Assert.Equal("hlsl.entryPoint", context.Origins.EntryPoint.Setting);
            Assert.Equal(context.ConfigurationUri, context.Origins.EntryPoint.Uri);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void InspectionResponses_PreserveNestedCompilerData(bool systemTextJson)
    {
        var layout = Deserialize<MemoryLayoutModel>(@"{
            'name': 'Constants', 'allocationSize': 32,
            'members': [{
                'name': 'values', 'arrayStride': 16, 'arrayDimensions': [2],
                'members': [{ 'name': '[1]', 'offset': 16, 'matrixStride': null }]
            }]
        }", systemTextJson);
        Assert.Equal("Constants", layout.Name);
        Assert.Equal(32, layout.AllocationSize);
        var member = Assert.Single(layout.Members);
        Assert.Equal(16, member.ArrayStride);
        Assert.Equal(2, Assert.Single(member.ArrayDimensions));
        Assert.Equal(16, Assert.Single(member.Members).Offset);
        Assert.Null(member.Members[0].MatrixStride);

        var compilation = Deserialize<CompilationInfoModel>(@"{
            'success': true, 'compilerBackend': 'fxc', 'targetProfile': 'cs_5_0',
            'compilerArguments': ['-O3'],
            'diagnostics': [{ 'severity': 'warning', 'message': 'example', 'line': 7 }],
            'reflection': { 'threadGroupSize': { 'x': 8, 'y': 4, 'z': 1 } },
            'disassembly': { 'available': false, 'unavailableReason': 'not supported' }
        }", systemTextJson);
        Assert.True(compilation.Success);
        Assert.Equal("fxc", compilation.CompilerBackend);
        Assert.Equal("cs_5_0", compilation.TargetProfile);
        Assert.Equal("-O3", Assert.Single(compilation.CompilerArguments));
        Assert.Equal(7, Assert.Single(compilation.Diagnostics).Line);
        Assert.Equal(8, compilation.Reflection.ThreadGroupSize.X);
        Assert.Equal("not supported", compilation.Disassembly.UnavailableReason);

        var preprocessor = Deserialize<PreprocessorExplorerModel>(@"{
            'rootUri': 'file:///C:/shader.hlsl',
            'files': [{
                'uri': 'file:///C:/shader.hlsl',
                'includes': [{ 'path': 'common.hlsli', 'resolvedUri': 'file:///C:/common.hlsli' }]
            }],
            'compilerAnalysis': { 'compilerMacros': { 'available': false, 'reason': 'unsupported' } }
        }", systemTextJson);
        Assert.Equal(DocumentUri.AbsoluteUri, preprocessor.RootUri);
        Assert.Equal("file:///C:/common.hlsli",
            Assert.Single(Assert.Single(preprocessor.Files).Includes).ResolvedUri);
        Assert.False(preprocessor.CompilerAnalysis.CompilerMacros.Available);
        Assert.Equal("unsupported", preprocessor.CompilerAnalysis.CompilerMacros.Reason);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FlowAndComputeResponses_PreserveRangesAndAvailability(bool systemTextJson)
    {
        var flow = Deserialize<EntryPointDataFlowModel>(@"{
            'found': true, 'functionsVisited': 2, 'definitionsTruncated': true,
            'reachableFunctions': [{
                'depth': 1, 'recursive': true,
                'function': {
                    'name': 'helper', 'uri': 'file:///C:/shader.hlsl',
                    'selectionRange': {
                        'start': { 'line': 7, 'character': 3 },
                        'end': { 'line': 7, 'character': 9 }
                    }
                }
            }]
        }", systemTextJson);
        Assert.True(flow.Found);
        Assert.Equal(2, flow.FunctionsVisited);
        Assert.True(flow.DefinitionsTruncated);
        var reachable = Assert.Single(flow.ReachableFunctions);
        Assert.True(reachable.Recursive);
        Assert.Equal("helper", reachable.Function.Name);
        Assert.Equal(3, reachable.Function.SelectionRange.Start.Character);

        var incoming = Deserialize<CallHierarchyIncomingCallModel>(@"{
            'from': { 'name': 'caller' },
            'fromRanges': [{ 'start': { 'line': 12, 'character': 5 } }]
        }", systemTextJson);
        Assert.Equal("caller", incoming.From.Name);
        Assert.Equal(12, Assert.Single(incoming.FromRanges).Start.Line);
        var outgoing = Deserialize<CallHierarchyOutgoingCallModel>(@"{
            'to': { 'name': 'callee' },
            'fromRanges': [{ 'end': { 'line': 12, 'character': 11 } }]
        }", systemTextJson);
        Assert.Equal("callee", outgoing.To.Name);
        Assert.Equal(11, Assert.Single(outgoing.FromRanges).End.Character);

        var compute = Deserialize<ComputeVisualizationModel>(@"{
            'applicable': true, 'threadGroupSize': { 'x': 8, 'y': 4, 'z': 1 },
            'waveSize': { 'known': true, 'min': 32, 'preferred': null },
            'barriers': { 'available': true, 'instructionCount': 3 },
            'occupancy': { 'estimatedResidentGroups': 4, 'limitingFactors': ['threads'] }
        }", systemTextJson);
        Assert.True(compute.Applicable);
        Assert.Equal(8u, compute.ThreadGroupSize.X);
        Assert.True(compute.WaveSize.Known);
        Assert.Equal(32u, compute.WaveSize.Min);
        Assert.Null(compute.WaveSize.Preferred);
        Assert.Equal(3ul, compute.Barriers.InstructionCount);
        Assert.Equal(4ul, compute.Occupancy.EstimatedResidentGroups);
        Assert.Equal("threads", Assert.Single(compute.Occupancy.LimitingFactors));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ConfigurationResponses_PreserveVariantsAndInheritedCaptureFields(bool systemTextJson)
    {
        var variants = Deserialize<VariantListModel>(@"{
            'activeVariant': 'debug',
            'variants': [{ 'name': 'debug', 'applicable': true, 'entryPoint': 'Main' }]
        }", systemTextJson);
        Assert.Equal("debug", variants.ActiveVariant);
        Assert.True(Assert.Single(variants.Variants).Applicable);
        Assert.Equal("Main", variants.Variants[0].EntryPoint);

        var configuration = Deserialize<ConfigurationAuthoringResultModel>(@"{
            'protocolVersion': 1,
            'configuration': { 'exists': true, 'expectedContentVersion': 5 },
            'discovery': { 'files': [{
                'relativePath': 'shader.hlsl', 'entryPoints': [{
                    'name': 'Main', 'targetProfiles': ['cs_6_6'],
                    'location': { 'line': 9, 'character': 4 }
                }]
            }] },
            'preview': { 'valid': false, 'errors': [{
                'code': 'invalidTargetProfile', 'field': 'targetProfile', 'message': 'invalid'
            }] }
        }", systemTextJson);
        Assert.Equal(1, configuration.ProtocolVersion);
        Assert.True(configuration.Configuration.Exists);
        Assert.Equal(5, configuration.Configuration.ExpectedContentVersion);
        var entryPoint = Assert.Single(Assert.Single(configuration.Discovery.Files).EntryPoints);
        Assert.Equal("Main", entryPoint.Name);
        Assert.Equal(9, entryPoint.Location.Line);
        Assert.Equal("cs_6_6", Assert.Single(entryPoint.TargetProfiles));
        Assert.Equal("invalidTargetProfile", Assert.Single(configuration.Preview.Errors).Code);

        var capture = Deserialize<RuntimeCaptureSnapshotModel>(@"{
            'protocolVersion': 1, 'sessionId': 'session', 'active': true, 'accepted': 2,
            'entries': [{
                'id': 'entry', 'count': 2,
                'invocation': { 'entryPoint': 'Main', 'defines': [['DEBUG', '1']] },
                'review': { 'eligible': true, 'selection': { 'relativePath': 'shader.hlsl' } }
            }]
        }", systemTextJson);
        Assert.Equal("session", capture.SessionId);
        Assert.True(capture.Active);
        Assert.Equal(2, capture.Accepted);
        var captured = Assert.Single(capture.Entries);
        Assert.Equal("Main", captured.Invocation.EntryPoint);
        Assert.Equal("1", Assert.Single(captured.Invocation.Defines)[1]);
        Assert.True(captured.Review.Eligible);
        Assert.Equal("shader.hlsl", captured.Review.Selection.RelativePath);
        var preview = Deserialize<RuntimeCapturePreviewModel>(@"{
            'protocolVersion': 1, 'sessionId': 'session', 'selectedEntryIds': ['entry'],
            'preview': { 'valid': true, 'contentHash': 'hash' }
        }", systemTextJson);
        Assert.Equal(1, preview.ProtocolVersion);
        Assert.Equal("entry", Assert.Single(preview.SelectedEntryIds));
        Assert.True(preview.Preview.Valid);
        Assert.Equal("hash", preview.Preview.ContentHash);
        var started = Deserialize<RuntimeCaptureStartModel>(@"{
            'protocolVersion': 1, 'sessionId': 'session', 'endpoint': 'pipe', 'token': 'test-token'
        }", systemTextJson);
        Assert.Equal("pipe", started.Endpoint);
        Assert.Equal("test-token", started.Token);
    }

    private static T Deserialize<T>(string json, bool systemTextJson)
    {
        var wireJson = Newtonsoft.Json.Linq.JToken.Parse(json).ToString(Formatting.None);
        return systemTextJson
            ? System.Text.Json.JsonSerializer.Deserialize<T>(wireJson)
            : JsonConvert.DeserializeObject<T>(wireJson);
    }

    private static async Task WithClientAsync(
        bool systemTextJson,
        Func<HlslLanguageClient, CancellationToken, Task> test)
    {
        var (serverStream, clientStream) = FullDuplexStream.CreatePair();
        using (serverStream)
        using (clientStream)
        using (var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10)))
        using (var serverRpc = new JsonRpc(serverStream, serverStream, new ProtocolTarget()))
        {
            IJsonRpcMessageFormatter formatter = systemTextJson
                ? new SystemTextJsonFormatter()
                : new JsonMessageFormatter();
            using var clientRpc = new JsonRpc(
                new HeaderDelimitedMessageHandler(clientStream, clientStream, formatter));
            if (formatter is SystemTextJsonFormatter systemFormatter)
            {
                systemFormatter.JsonSerializerOptions.MakeReadOnly(populateMissingResolver: true);
            }
            var client = new HlslLanguageClient(
                "2021", string.Empty, string.Empty,
                (_, _) => Task.CompletedTask, _ => Task.CompletedTask);
            serverRpc.StartListening();
            clientRpc.StartListening();
            await client.AttachForCustomMessageAsync(clientRpc);
            await test(client, cancellation.Token);
        }
    }

    private sealed class ProtocolTarget
    {
        [JsonRpcMethod("hlsl/commandContext", UseSingleObjectParameterDeserialization = true)]
        public object CommandContext(object parameters) => new
        {
            macroExpansionAvailable = true,
            macroName = "TUP_BIND",
        };

        [JsonRpcMethod("hlsl/macroExpansion", UseSingleObjectParameterDeserialization = true)]
        public object MacroExpansion(object parameters) => new
        {
            name = "TUP_BIND",
            invocation = "TUP_BIND(value, p)",
            expansion = "const auto p = value;",
            context = EffectiveContext(parameters),
        };

        [JsonRpcMethod("hlsl/dxcRuntime", UseSingleObjectParameterDeserialization = true)]
        public object DxcRuntime(object parameters) => new
        {
            source = "bundled",
            version = "1.11.1",
            requiresRestart = false,
            error = (string)null,
        };

        [JsonRpcMethod("hlsl/effectiveContext", UseSingleObjectParameterDeserialization = true)]
        public object EffectiveContext(object parameters) => new
        {
            compilerBackend = "dxc",
            documentUri = DocumentUri.AbsoluteUri,
            file = "shader.hlsl",
            configurationUri = "file:///C:/shadertoolsconfig.json",
            entryPoint = "TupleTest",
            targetProfile = "cs_6_6",
            origins = new
            {
                entryPoint = new
                {
                    label = "file group",
                    setting = "hlsl.entryPoint",
                    uri = "file:///C:/shadertoolsconfig.json",
                },
            },
        };
    }
}
