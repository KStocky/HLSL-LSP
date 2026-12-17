# Visual Studio client

This VSIX supplies DXC diagnostics and IntelliSense through a bundled
`hlsl-lsp.exe`.

It supports the 64-bit Community, Professional, and Enterprise editions of
Visual Studio 2022 17.14 or newer and Visual Studio 2026. Visual Studio 17.14 is
the minimum because the client compiles against and uses the 17.14 Visual
Studio SDK and language-server client.

Visual Studio's HLSL Tools extension claims the same file extensions and is not
currently compatible with HLSL-LSP. Disable or uninstall HLSL Tools before
installing this VSIX. When both language services are active, HLSL-LSP shows a
one-time warning with specific remediation and setup diagnostics.
Go-to-definition for symbols and `#include` paths is provided by the server
through LSP. Workspace symbols also integrate with Visual Studio's All-In-One
Search (`Ctrl+T`). LSP semantic tokens are disabled in Visual Studio because
its classification pipeline can hang the editor while applying them; the
language server still provides richer semantic tokens to other clients. A
separate MEF-only assembly provides immediate lexical classification for HLSL keywords,
preprocessor directives, types, functions, comments, strings, and numbers.
Each category appears as an `HLSL ...` item under **Environment > Fonts and
Colors**, using the same Visual Studio colour picker as HLSL Tools.

The VSIX deliberately does not export a remote content type or language client
through MEF. Those exports can change Visual Studio's workspace-composition graph
during startup and have caused the shell to deadlock. A lightweight text-view
listener records filenames without referencing Visual Studio's LSP APIs; the
bootstrap matches them against the configured HLSL extensions.
In CMake workspaces it waits for the CMake package's asynchronous load to finish;
it then loads an isolated package and language-client assembly through the public
broker and promotes open shaders to dynamic remote subtypes.
Before a folder or solution closes, the package demotes every shader back to its
native content type, so restored documents never begin the next startup as
LSP-backed buffers. Later HLSL documents activate automatically. No user action
is required.

Use the native **Tools > Options > HLSL-LSP > General** Unified Settings page
to set:

- **HLSL file extensions**: a semicolon-separated list such as
  `.hlsl;.hlsli;.usf`. This is also the default. Use suffixes such as `.fx`,
  not wildcard patterns such as `*.fx`. The built-in `.hlsl` and `.hlsli`
  mappings always activate the client, even when omitted from the list.
- **Default HLSL language version**: the default DXC `-HV` value. A
  `hlsl.languageVersion` value in `shadertoolsconfig.json` takes precedence.

Changes apply to open and future documents. Shutdown never waits for a failed
LSP broker operation and bounds child-process cleanup.

Custom HLSL tool windows use Visual Studio's dynamic theme resources for their
text, backgrounds, hyperlinks, controls, scrollbars, and environment font.
Open windows update with the IDE theme and remain readable in both dark and
light themes.

The editor's **HLSL** submenu is caret-aware. File-wide commands remain
available throughout an HLSL document, while **Memory Layout**, **Call
Hierarchy**, **Entry-Point Data Flow**, and **Compute Visualization** appear
only on symbols where they apply. Applicable commands identify their resolved
target in the label, such as **Call Hierarchy for helper**. Context is resolved
asynchronously, so opening the menu never blocks the Visual Studio UI; while a
new caret position is being resolved, contextual commands are temporarily
disabled rather than acting on stale data.

Place the caret on a macro invocation and choose **Expand Macro** from Quick
Info or **HLSL > Expand Macro** from the editor context menu. The command is
shown only when DXC resolves a macro expansion at that location. Its
theme-aware tool window presents the original invocation and the final
compiler-preprocessed token sequence using the current unsaved document,
includes, active variant, and effective compiler configuration. See
[macro expansion](../../docs/macro-expansion.md) for details.

Use **Tools > Create/Edit HLSL Project Configuration** or the shader editor's
**HLSL** menu to generate `shadertoolsconfig.json` beside an open solution.
Follow the [configuration authoring tutorial](../../docs/tutorials/configuration-authoring.md)
for a checked-in shader example and screenshots of the shared authoring flow.
Select DXC-validated shader entries and profiles, then edit the proposed JSON
for include paths, mappings, defines, variants, pipelines, or runtime settings.
**Validate Draft** reports field-specific production-loader errors; the final
preview requires confirmation before the configuration appears as a normal
Visual Studio document. Existing unsaved changes are included, and a changed
document version or content hash prevents a stale preview from applying. See
[configuration authoring](../../docs/configuration-authoring.md) for limits
and comment/formatting preservation.

To discover the compilations your application actually requests, choose
**Tools > Start HLSL Compilation Capture**, pass its local endpoint and private
session token to the opt-in [C++ capture SDK](../../docs/runtime-capture.md),
and run your project. Choose **Review HLSL Compilation Capture** to filter
deduplicated requests and select verified disk-backed shaders. Name distinct
variants or explicitly group graphics stages into a pipeline, then inspect
the editable draft, validation errors, and final JSON preview before confirming
the normal editor edit. A changed configuration buffer or capture session
invalidates the preview. **Stop HLSL Compilation Capture** revokes the token
and retains only a final read-only snapshot for the selected workspace; it
cannot be previewed or applied after stopping. No captured settings are
written automatically. Never share the token or capture secret compiler arguments.
For a worked shader-and-variant example with screenshots of the shared review
flow, see the [runtime capture tutorial](../../docs/tutorials/runtime-capture.md).

When a `shadertoolsconfig.json` declares named compilation variants under
`hlsl.variants`, right-click the shader and choose
**HLSL > Select Shader Variant**. The picker contains only variants applicable
to that file; on a configured entry point it narrows further to that entry
point. Changing the active variant reanalyzes open
documents and restarts the language server only if the variant selects a
different DXC runtime. See the repository's
[named compilation variants](../../docs/shadertoolsconfig.md#named-compilation-variants)
reference for details. Quick fixes offered through the native lightbulb
(`Ctrl+.`, see [code actions](../../docs/code-actions.md)) can also change the
active variant through the same underlying mechanism: the client's cached
active variant and the picker's own state stay in sync either way, because
the server reports its resulting variant back through a
`hlsl/activeVariantChanged` notification after the command completes.

Each HLSL editor shows a compact extension-owned indicator with the
server-authoritative active variant, effective entry point, and effective
target profile. Hover it for the full file and configuration-origin context;
click it to invoke **HLSL > Select Shader Variant**. The indicator updates
asynchronously, is removed with its editor view, and never overwrites Visual
Studio's shared status text or performs RPC from `BeforeQueryStatus`. The
same provenance also powers **HLSL > Open Effective Configuration**, which
opens the file-backed `shadertoolsconfig.json` origin for the active shader
when one exists and shows an explicit message otherwise. Every custom HLSL
tool window uses the same **File**, **Variant**, **Entry point**, **Target
profile**, and available **Configuration origins** header (`Default` and
`Not configured` are used consistently).

Memory Layout, Shader Compilation, Resource Bindings, Preprocessor Explorer,
Entry-Point Data Flow, Compute Visualization, and the custom Call Hierarchy
window also share a compact **Current**, **Refreshing**, **Stale**, or
**Refresh failed** header with a tracked-target **Refresh** button. Each window
opens in **Pinned** mode, preserving the shader (and, for Memory Layout and
Call Hierarchy, the selected caret target) until explicitly retargeted. Choose
**Follow active shader** in the header to refresh that existing window in
place whenever the active HLSL editor changes; this never opens another tool
window or steals focus. Switching back to **Pin this shader** stops following.
If the active view is not HLSL, the last good content remains visible and is
marked stale instead of guessing another target. Compute Visualization keeps
its last submitted workload and hardware options while following. Tracking
mode is intentionally per tool-window instance and returns to the safe
**Pinned** default if Visual Studio reconstructs the pane during session
restoration; the extension has no established per-pane settings store to
persist it safely. Last good content stays visible during refresh/failure, and
known causes are reported consistently. See
[analysis result freshness](../../docs/analysis-freshness.md).

Analysis windows put a concise result summary before secondary detail.
Long detail sections can be expanded or collapsed, and their expansion state
and scroll position survive automatic refreshes. Resource, preprocessing,
memory-layout, data-flow, and call-hierarchy collections provide a keyboard-
accessible filter; press **Enter** or choose **Apply filter**. Truncation,
compiler limitations, collisions, and unavailable analysis remain visible
near the summary rather than being hidden by filtering.

Choose **HLSL > Shader Compilation** from the editor context menu to open a tool window with the active
HLSL document's effective compiler configuration, compiler success/failure and
diagnostics, output type and size, DXC reflection (signatures, resource
bindings, and thread-group size), and include directories/resolved include
paths. The request always analyzes the document's current unsaved content and
active variant. If the window is already open, it refreshes automatically
when the active variant changes and when the shown document is saved. See the
repository's [shader compilation](../../docs/compilation-info.md) reference
for the full protocol, including DXIL vs SPIR-V reflection availability.

Right-click the active shader and choose **HLSL > Resource Bindings** to open a
dedicated tool window with its resource bindings grouped by register space then
CBV/SRV/UAV/sampler class, provable register-range collisions, the embedded
root signature's state and full details when available, and whether the
reflected resources are compatible with that root signature. It reuses the
same request, current unsaved document, and refresh triggers (active-variant
change, shown-document save) as Shader Compilation, in its own independent
tool window so opening one never disturbs the other. Resource names and
collision participants are clickable, without stealing focus during
background refresh, only when DXC's reflection supplies an unambiguous
declaration location for them; absence or ambiguity is intentionally
non-clickable rather than a guessed link. See the
repository's [resource bindings](../../docs/resource-bindings.md) reference
for the full protocol, grouping/collision semantics, root-signature states
(including the Windows-only detail-deserialization requirement and SPIR-V's
"not applicable" state), compatibility meanings, and the bindless descriptor-heap
limitation.

## Call hierarchy and entry-point data flow

Visual Studio 17.14's generic LSP client
(`Microsoft.VisualStudio.LanguageServer.Client`) does **not** route the
editor's built-in **right-click > View Call Hierarchy** command to any
language client, regardless of whether it advertises the standard
`callHierarchyProvider: true` capability -- unlike hover, signature help,
and go-to-definition, that SDK has no bespoke call-hierarchy hookup at all.
A prior version of this document assumed otherwise; this has since been
confirmed incorrect, and this client now ships a **custom** editor-context command
and tool window instead of relying on any built-in surface.

Right-click a function and choose **HLSL > Call Hierarchy** to open a
dedicated tool window. It issues `textDocument/prepareCallHierarchy` at the
caret, then `callHierarchy/incomingCalls` and `callHierarchy/outgoingCalls`
for the resolved item, and shows the selected callable plus its incoming
callers and outgoing callees (each with a call-site count). Clicking
"Explore calls" on any caller/callee re-centers the view on that item
(fetching its own incoming/outgoing calls without a new
`prepareCallHierarchy`, since its identity is already known), and **Back**
returns to the previous view without any new request. This is a one-level
(immediate callers/callees) view per step, matching the LSP spec's own
per-request shape; drilling in is how deeper traversal is reached, since
the server does not offer a whole-tree response. The window refreshes its
current item's calls (not a fresh caret resolution) after the active
variant changes or a relevant HLSL/header/`shadertoolsconfig.json` file is
saved, preserving the last successful content if the refresh fails or the
item has gone stale (the server's standard `ContentModified` response,
translated client-side into a plain, LSP-agnostic exception so the
Bootstrap assembly issuing the tool window never depends on
StreamJsonRpc/LSP wire types).

Right-click an entry point and choose **HLSL > Entry-Point Data Flow** to open a tool window that
traces every function transitively reachable from the active HLSL
document's configured entry point, alongside the globals/resources those
functions read or write and the functions/declarations unused for the
active variant. The request always analyzes the document's current unsaved
content and active variant, matching Shader Compilation/Resource Bindings;
if the window is already open, it refreshes automatically when the active
variant changes and when a relevant HLSL/header/`shadertoolsconfig.json`
file is saved (unsaved edits to `shadertoolsconfig.json` do **not** trigger
a refresh, since the server only reads that file from disk), while keeping
the last successful content on screen for a transient failure. A clearly
labelled header reports whether an entry point was found (and why not, when
absent) and whether traversal was truncated by the server's function-visit
budget, with separate sections for reachable functions (depth and
recursion labelled per entry), global/resource accesses (read/write/both
labelled per entry), unreachable functions, and unused declarations;
section-specific truncation (function-visit, definition-collection,
global-access, and unused-declaration budgets are each independent) is
called out where it applies rather than uniformly blaming the function
graph. Unreachable functions is shown as "not determined" rather than an
empty list whenever either the function-visit or definition-collection
budget was hit, since the server leaves that list empty in both cases
(an unvisited or uncollected function can't be proven dead code).

Right-click a configured compute shader and choose
**HLSL > Compute Visualization** to inspect its reflected `numthreads` size,
logical workload, derived D3D
`Dispatch()` group count, launched and inactive edge threads, system-value
mappings, group-shared memory, barriers, wave-size requirements, and optional
hardware-dependent occupancy estimate. The X/Y/Z inputs are the desired total
logical threads or elements - not `Dispatch()` group counts - and may all be
left blank to default to exactly one reflected thread group. Hardware limits
are optional and occupancy is never guessed without them. Edited values take
effect only after **Apply / Refresh**; automatic background refreshes continue
using the last successfully applied values.

Both windows navigate every compiler-supplied symbol/location via its
`selectionRange` (falling back to the wider `range` only if the
`selectionRange` is absent or malformed) -- never a location guessed from
the symbol's name -- and both report reads (`"read"`), writes (`"write"`),
or both (`"readWrite"`) conservatively: an access is only ever narrowed to
read-only or write-only when the compiler's own cursor tree proves it. See
the repository's
[call hierarchy and entry-point data flow](../../docs/call-hierarchy.md)
reference for the full protocol, the `CallHierarchyItem.data` identity
envelope, and DXC's known limitations.

## Install

Download `HlslLsp.VisualStudio.vsix` from the
[latest GitHub release](https://github.com/KStocky/HLSL-LSP/releases/latest).
Close Visual Studio, run the VSIX, and follow the installer prompts.

Release artifacts are not yet code-signed. Windows Smart App Control may block
the extension or language server unless Developer Mode is enabled.

## Build from source

Build the native server first:

```powershell
cmake --preset windows-msvc
cmake --build --preset windows-msvc-release --target hlsl-lsp
```

Then build the VSIX with Visual Studio MSBuild:

```powershell
$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$msbuild = & $vswhere -latest -products * `
  -requires Microsoft.Component.MSBuild `
  -find MSBuild\**\Bin\MSBuild.exe |
  Select-Object -First 1
$serverDir = (Resolve-Path 'out\build\windows-msvc\Release').Path

& $msbuild clients\visual-studio\HlslLsp.VisualStudio\HlslLsp.VisualStudio.csproj `
  /restore `
  /p:Configuration=Release `
  "/p:HlslLspServerDir=$serverDir"
```

The VSIX is written to
`clients\visual-studio\HlslLsp.VisualStudio\bin\Release\net472\HlslLsp.VisualStudio.vsix`.
Close Visual Studio and run that file to install the extension. Open an
`.hlsl`, `.hlsli`, or configured HLSL file; the server starts automatically
once the host workspace is ready.

Use `.vs\VSWorkspaceSettings.json` for editor overrides:

```json
{
  "hlsl.preprocessorDefinitions": {
    "EDITOR_BUILD": 1
  },
  "hlsl.additionalIncludeDirectories": [
    "Shaders/Includes"
  ]
}
```

Visual Studio LSP traces can be enabled with `"hlsl.trace.server": "Verbose"`.

## Tests

`HlslLsp.VisualStudio.Tests` covers the language client's custom-notification
wiring (`hlsl/activeVariantChanged`, `hlsl/didChangeActiveVariant`,
`hlsl/dxcRuntimeRestartRequired`, `hlsl/configurationChanged`, and explicit
configuration-file save notifications) with real `StreamJsonRpc` instances
connected over an in-memory duplex stream, driven through the same
`ILanguageClientCustomMessage2` entry points (`CustomMessageTarget`,
`AttachForCustomMessageAsync`) Visual Studio itself uses — concrete
protocol-level evidence rather than an assumption that the generic LSP SDK
client supports these notifications. It does not require Visual Studio to be
installed or running. Run it with:

```powershell
dotnet test clients\visual-studio\HlslLsp.VisualStudio.Tests\HlslLsp.VisualStudio.Tests.csproj
```

The tests also exercise complete native-settings snapshots using the real
options-page logic (without constructing the VS-hosted `DialogPage`), the SDK
settings manager/reader contracts, failed initialization and subscription
cleanup, nested navigation scopes, overload selection inside function bodies,
and transitions between extension-owned and foreign dropdown bars.

Custom protocol responses and notifications must give their properties explicit
camel-case `JsonPropertyName` mappings, including nested models. Supported VS
hosts use either Newtonsoft.Json or System.Text.Json; do not rely on the
former's case-insensitive matching or mutate the host-owned serializer options.
The protocol regressions exercise both formatters, with read-only
System.Text.Json options on the RPC connections.

### IDE validation checklist

The automated tests do not replace testing inside Visual Studio. Before
shipping changes to settings or custom-extension activation, run these checks
in both supported versions (VS 2022 17.14+ and VS 2026), including an experimental
instance and the regular instance:

1. Save a custom extension list such as `.comp;.vert;.frag` in **Tools > Options >
   HLSL-LSP > General**, restart the IDE, and open files with those suffixes.
   Also open `.hlsl` and `.hlsli` controls omitted from the saved list.
2. Verify colouring, member completion, and F12 on a user-defined function.
   Edit a file to introduce and fix an error, checking that diagnostics update.
   Repeat after closing and reopening the custom-extension file.
3. Change several settings in one apply operation, including the compiler
   backend and its runtime path. Check that the selected compiler/runtime and
   diagnostics reflect the complete final settings, without intermediate
   runtime failures or redundant restarts.
4. Exercise nested structs/namespaces and overloaded functions in the navigation
   bar. Move the caret into function bodies and navigate to each overload.
   Switch between custom-extension HLSL documents and a document with a native
   navigation bar; closing either document must not remove the other provider's
   dropdown.

Record which IDE versions/instances and checks were actually exercised in the
PR validation notes. Leave unavailable checks explicitly unverified rather
than treating unit tests or the VSIX compatibility validator as IDE proof.
