# Joinery.Dovetail.Sdk sample

Consumes Dovetail purely as an MSBuild SDK from packed NuGet packages, the way an external project
would. No project here references Dovetail directly or imports anything from `src/`. The only
wiring is one line in each project, next to the SDK the project already names:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <Sdk Name="Joinery.Dovetail.Sdk" Version="0.0.0-sample" />
</Project>
```

`SdkSample.Console` shows the project SDK syntax instead: Joinery.Dovetail.Sdk is the project's only SDK, named with its
version, and brings `Microsoft.NET.Sdk` itself:

```xml
<Project Sdk="Joinery.Dovetail.Sdk/0.0.0-sample">
```

The SDK could equally be applied once for every project, in a `Directory.Build.props`
(`<Project Sdk="Joinery.Dovetail.Sdk">`, with its version under `msbuild-sdks` in `global.json`).

## What it exercises

| Project                   | Shape                   | The SDK should...                                                                                                                                               |
| ------------------------- | ----------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `SdkSample.Greetings`     | plain class library     | inject `Joinery.Dovetail`, export its `[DovetailExport]` joints, rename `appsettings.yaml` to `SdkSample.Greetings.yaml` and generate a YAML configuration joint for it |
| `SdkSample.Notifications` | plain class library     | the same, for a section with every common member type (see below)                                                                                               |
| `SdkSample.Storage`       | plain class library     | the same, for immutable options that Dovetail creates through generated code (see below)                                                                        |
| `SdkSample.Diagnostics`   | plain class library     | the same, for options of types the library doesn't own (see below)                                                                                              |
| `SdkSample.Worker`        | `OutputType=Exe`        | detect a `HostApplicationBuilder` host, inject `Joinery.Dovetail.Hosting`, generate `ConfigureDovetail()`                                                               |
| `SdkSample.Console`       | `Sdk="Joinery.Dovetail.Sdk/…"` | bring `Microsoft.NET.Sdk` itself, then the same as `SdkSample.Worker` (it references `SdkSample.Greetings` only) |
| `SdkSample.Web`           | `Microsoft.NET.Sdk.Web` | detect a `WebApplicationBuilder` host, inject `Joinery.Dovetail.Hosting`, generate `ConfigureDovetail()`                                                                |
| `SdkSample.ServiceDefaults` | class library referencing OpenTelemetry | inject `Joinery.Dovetail.OpenTelemetry`, so its joints can configure OpenTelemetry (see [Running it under Aspire](#running-it-under-aspire)) |
| `SdkSample.AppHost`       | references `Aspire.Hosting.AppHost` | detect an Aspire AppHost, inject `Joinery.Dovetail.Aspire`, generate `ConfigureDovetail()` on `IDistributedApplicationBuilder`                                  |

`DovetailEnableConfiguration=true` (set in `Directory.Build.props`) additionally injects
`Joinery.Dovetail.Configuration.Yaml` into every project. YAML is the default format; setting
`DovetailEnableJsonConfiguration` or `DovetailEnableTomlConfiguration` instead opts into that format.

## What each library shows

Every library is a plain class library in the style of `SdkSample.Greetings`: options declared with
[Optionary](https://github.com/RocketSurgeonsGuild/Optionary)'s `[Optionary]` (each library references the `Optionary` package), XML
docs on every member, defaults in its own `appsettings.yaml` (renamed to `<Project>.yaml`), and an exported joint that registers a
small service reading those options through `IOptions<T>`. Optionary's generated binder fills the options, Dovetail's generated
joint registers them, and another generated joint loads the YAML file, so the joints never register the options themselves.

| Library                   | Section(s)                       | Shows                                                                                                                                                                                                                                                                                                               |
| ------------------------- | -------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `SdkSample.Greetings`     | `Greetings`, `Farewell`          | the basics: a class with `[Description]` and `[Range]`, and a positional record with a `<param>` description. `IGreeter`                                                                                                                                                                                            |
| `SdkSample.Notifications` | `Notifications`                  | a plain enum and a `[Flags]` enum, `TimeSpan`, `Uri`, `List<string>`, a `Dictionary<string, ChannelOptions>` of documented nested objects with `[Range]`, `[Description]`, `[EmailAddress]` and an `[Obsolete("Use Sender instead.")]` property. `INotifier`                                                        |
| `SdkSample.Storage`       | `Storage`, `Archive`             | the generated factory path: a positional record with constructor defaults, and a class with a `required` member and `init`-only properties. `[RegularExpression]`, a `string[]`, dash-case (`Storage`) and underscore-case (`Archive`) keys through `KeyStyle`, and `[ConfigurationKeyName("keep_days")]`. `IStore` |
| `SdkSample.Diagnostics`   | `Diagnostics`, `Host`, `Console` | types the library doesn't own, through `[assembly: Optionary<HostOptions>("Host")]` and `[assembly: Optionary<ConsoleLifetimeOptions>("Console")]`, whose descriptions in the schema come from the XML docs shipped in `Microsoft.Extensions.Hosting`. `IDiagnosticsReport`                 |

`SdkSample.Storage` shows two key styles. `StorageOptions` declares `KeyStyle = ConfigurationKeyStyle.Dash`, so its section
is `storage` and its keys `root`, `max-file-size-mb` and `compress`. `ArchiveOptions` declares
`KeyStyle = ConfigurationKeyStyle.Underscore`: section `archive`, keys `name`, `allowed_extensions` and `keep_days`. The
binder reads those keys and the schema suggests them. The explicit `[ConfigurationKeyName("keep_days")]` wins over the
`retention_days` the style would give. The other libraries keep the declared PascalCase keys.

Both hosts reference all four libraries. Each host's merged `obj/appsettings.schema.json`, which Optionary writes, combines the sections of
every one of them (plus SchemaStore's `Logging`, `Kestrel` and the rest of the stock settings).
[`.vscode/settings.json`](.vscode/settings.json) maps those schemas to the `appsettings*` files for JSON, YAML and
TOML.

### Layered configuration

Each library ships its defaults in its own file. A host's own `appsettings.yaml` (renamed by the SDK to
`SdkSample.Worker.yaml` and `SdkSample.Web.yaml`) is loaded after them, so it overrides what it sets and leaves
the rest alone:

| Host               | Overrides                                                                                                           |
| ------------------ | ------------------------------------------------------------------------------------------------------------------- |
| `SdkSample.Worker` | `Greetings:Repeat: 2`, `Notifications:MinimumLevel: Info`, `Notifications:Sender`, `Host:ShutdownTimeout: 00:00:05` |
| `SdkSample.Web`    | `Farewell:Exclamations: 3`, `storage:max-file-size-mb: 128`, `Console:SuppressStatusMessages: true`                 |

## Running it

From this directory:

```sh
dotnet msbuild build/pack.proj   # pack src/** as 0.0.0-sample into artifacts/nuget-sample
dotnet run --project SdkSample.Worker
dotnet run --project SdkSample.Console  # the project SDK syntax: a greeting and a farewell
dotnet run --project SdkSample.Web    # then GET / and GET /config
```

or from anywhere in the repo: `mise run sample:sdk`.

Expected worker output, one line (the greeting is said twice here) or two per library:

```text
Hello from SdkSample.Greetings.yaml, SdkSample.Worker! Hello from SdkSample.Greetings.yaml, SdkSample.Worker!
Goodbye from SdkSample.Greetings.yaml, SdkSample.Worker!
Sent 'Worker started' as Info from worker@example.com via Email (60/min) + Push (30/min) to ops@example.com (timeout 20s).
Store 'sdk-sample' in ./data: files up to 64 MB, kept 30 days, accepts .txt .json .csv.
Diagnostics 'sdk-sample': level Information, sampling 100%, host shutdown timeout 5s, console status messages on.
```

The Web app answers `GET /` with the greeting and `GET /config` with the resolved options of every library as JSON
(enums as names). With the Worker's overrides absent and the Web ones applied you see, among other things:

```json
{
    "farewell": { "message": "Goodbye from SdkSample.Greetings.yaml", "exclamations": 3 },
    "notifications": { "minimumLevel": "Warning", "defaultChannels": "Email, Push", "timeout": "00:00:20" },
    "storage": { "root": "./data", "maxFileSizeMb": 128, "compress": false },
    "host": { "shutdownTimeout": "00:00:15" },
    "console": { "suppressStatusMessages": true }
}
```

In the Development environment, which its launch profile sets, the Web app also serves the merged schema at
`/.well-known/dovetail/configuration-schema`:

```sh
dotnet run --project SdkSample.Web
curl http://localhost:5198/config
curl http://localhost:5198/.well-known/dovetail/configuration-schema
```

## Running it under Aspire

`SdkSample.AppHost` is an [Aspire](https://aspire.dev) AppHost that runs the web app and the worker, with the dashboard. It needs the
[Aspire CLI](https://aspire.dev/get-started/install-cli/) (17.0 or later); `dotnet run` on an AppHost hands over to it.

```sh
dotnet msbuild build/pack.proj
dotnet run --project SdkSample.AppHost   # or: aspire run (aspire.config.json names the AppHost)
```

or from anywhere in the repo: `mise run sample:aspire`.

Its `Program.cs` adds no resources. It calls `DistributedApplication.CreateBuilder(args).ConfigureDovetail()`, and the joints add them:

- `WebResourceJoint` adds `SdkSample.Web` as `web`, by path (`AddDotnetProject`), healthy once `/health` answers, and leaves the
  resource in the Dovetail context.
- `WorkerResourceJoint` runs after it (`[DependsOnJoint<WebResourceJoint>]`), takes `web` from the context, and adds `SdkSample.Worker`
  as `worker`, referencing `web` and waiting for it.

Both are `IDistributedApplicationBuilderJoint`s, the joint `Joinery.Dovetail.Aspire` declares, so they could as well come from a library
the AppHost references.

The web app and the worker reference `SdkSample.ServiceDefaults`, Aspire's "service defaults" as Dovetail joints. Nothing calls it:

- `TelemetryJoint` (an `IOpenTelemetryJoint`) adds ASP.NET Core, `HttpClient` and runtime instrumentation, and the OTLP exporter when
  `OTEL_EXPORTER_OTLP_ENDPOINT` is set, as the AppHost sets it for its resources.
- `ServiceDiscoveryJoint` (an `IServiceJoint`) adds service discovery to every `HttpClient`, and health checks, which the web app maps
  at `/health`.

Under the AppHost the worker prints its usual output, then calls `https+http://web/`, which service discovery resolves from the
endpoints Aspire passes it (`services:web:...`):

```text
web says: Hello from SdkSample.Greetings.yaml, SdkSample.Web!
```

The dashboard shows that call and the request it made to `web` as one trace, and both applications' logs and metrics. Run on their
own, the applications export nothing and the worker skips the call.

## Try the schema

1. Build a host once so the schema exists: `dotnet build SdkSample.Worker` writes
   `SdkSample.Worker/obj/appsettings.schema.json` (`SdkSample.Web/obj/...` for the web app).
2. Open `SdkSample.Notifications/appsettings.yaml` in VS Code with the Red Hat YAML extension. The settings in
   [`.vscode/settings.json`](.vscode/settings.json) attach the Worker's schema to it. Every library's file, and
   each host's, gets completion for all sections.
3. Try some edits:
    - Misspell a key under `Notifications`, for example `Recipent:`. The strict schema flags it as an unknown key and
      lists the known ones. Keys are case-insensitive, so `recipients:` is fine.
    - Write `Timeout: soon` or `Enabled: maybe`. A wrong type or format is flagged.
    - Set `RateLimitPerMinute: 0` under a channel, or `storage: max-file-size-mb: 5000`. Both are outside their `[Range]`.
    - Add `From: ops@example.com` under `Notifications`. The obsolete property is marked deprecated, with the
      message "Use Sender instead."
    - In `archive`, set `name: Not Valid`. It doesn't match the `[RegularExpression]`.
    - Write `MaxFileSizeMb` under `storage`, or `AllowedExtensions` under `archive`. `Storage` is declared in dash case and
      `Archive` in underscore case, so only `max-file-size-mb` and `allowed_extensions` are known; the PascalCase spellings
      are flagged as unknown keys (they would not bind either). The other libraries keep their declared PascalCase keys.
    - Hover over `Host:ShutdownTimeout` or `Console:SuppressStatusMessages`. The text is Microsoft's own XML documentation
      for `HostOptions` and `ConsoleLifetimeOptions`, not something written in this sample.
4. The same schema covers `appsettings*.json` and `appsettings*.toml` files placed in a host project.

Rerun the pack step after changing anything under `src/`. It also clears the Dovetail entries from
this sample's own package cache (`.nuget/`, see [`NuGet.config`](NuGet.config)), since the version
never changes. After changing the SDK itself, also run `dotnet build-server shutdown`: MSBuild nodes
that are still running keep the SDK files they read before.

## Why the extra files

- `global.json` pins the .NET SDK. `Joinery.Dovetail.Sdk`'s version is in each project's `<Sdk>` element:
  MSBuild SDKs resolved from NuGet need an explicit version.
- `NuGet.config` clears the repository's feeds and maps `Joinery.Dovetail*` to the local feed.
- `Directory.Packages.props` (empty) and `Directory.Build.targets` stop MSBuild here instead of picking up the repository's central
  package management and build targets. Without central package management, the SDK's implicit references (`ConsoleAppFramework` and
  `Microsoft.Extensions.Hosting` for a console application, for one) carry the versions the SDK pins, and
  `DovetailEnableCentralPackageVersions` changes nothing here. In a repository that manages its versions centrally, that flag has
  restore write those versions to a committed `Dovetail.Packages.props` beside the root `Directory.Packages.props`, for Renovate to
  update (extend `github>RocketSurgeonsGuild/Dovetail:dovetail-packages`); see
  [Central package versions](https://rocketsurgeonsguild.github.io/Dovetail/guides/microsoft-sdks/#central-package-versions).
- `SdkSample.Web/Properties/launchSettings.json` gives the web app its endpoint (`http://localhost:5198`, in Development), which the
  AppHost reads to expose it.
- `.gitignore` ignores `appsettings.local.*`. With configuration enabled, the SDK warns when no
  `.gitignore` at or above a project ignores those developer-only overrides.
