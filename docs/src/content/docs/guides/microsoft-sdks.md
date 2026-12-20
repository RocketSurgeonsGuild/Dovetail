---
title: Dovetail SDKs for each Microsoft SDK
description: Swap a project's Microsoft SDK for its Dovetail counterpart, such as Microsoft.NET.Sdk.Web for Joinery.Dovetail.Sdk.Web, and the project gets Dovetail with nothing else to change.
---

# Dovetail SDKs for each Microsoft SDK

Each Microsoft project SDK has a Dovetail SDK of the same name. To give a project Dovetail, change its SDK name and nothing else:

```xml
<!-- before -->
<Project Sdk="Microsoft.NET.Sdk.Web">

<!-- after -->
<Project Sdk="Joinery.Dovetail.Sdk.Web">
```

Pin the version in `global.json` under `msbuild-sdks`, or put it in the attribute (`Sdk="Joinery.Dovetail.Sdk.Web/1.2.3"`):

```json
{
    "msbuild-sdks": {
        "Joinery.Dovetail.Sdk.Web": "1.2.3"
    }
}
```

| Microsoft SDK                         | Dovetail SDK                             | What it is for                                        |
| ------------------------------------- | ---------------------------------------- | ----------------------------------------------------- |
| `Microsoft.NET.Sdk`                   | `Joinery.Dovetail.Sdk`                   | Console apps, libraries and test projects             |
| `Microsoft.NET.Sdk.Web`               | `Joinery.Dovetail.Sdk.Web`               | ASP.NET Core applications                             |
| `Microsoft.NET.Sdk.Worker`            | `Joinery.Dovetail.Sdk.Worker`            | Worker services                                       |
| `Microsoft.NET.Sdk.Razor`             | `Joinery.Dovetail.Sdk.Razor`             | Razor class libraries                                 |
| `Microsoft.NET.Sdk.BlazorWebAssembly` | `Joinery.Dovetail.Sdk.BlazorWebAssembly` | Blazor WebAssembly applications                       |
| `Microsoft.NET.Sdk.WebAssembly`       | `Joinery.Dovetail.Sdk.WebAssembly`       | WebAssembly applications (the `wasmbrowser` template) |
| `Microsoft.NET.Sdk.WindowsDesktop`    | `Joinery.Dovetail.Sdk.WindowsDesktop`    | Windows Forms and WPF projects that still name it     |
| `Azure.Functions.Sdk`                 | `Joinery.Dovetail.Sdk.Azure.Functions`   | Azure Functions isolated worker applications          |

`Joinery.Dovetail.Sdk.Console` is not a mirror: it is `Joinery.Dovetail.Sdk` plus a generated `Program.cs` for
[console applications](../../guides/console-apps/). Nor is `Joinery.Dovetail.Sdk.ModularPipelines`: it is `Joinery.Dovetail.Sdk` plus
ModularPipelines, for [build pipelines](../../guides/modular-pipelines/) (`#:sdk Joinery.Dovetail.Sdk.ModularPipelines`).

## What a Dovetail SDK does

`Joinery.Dovetail.Sdk.Web` imports `Microsoft.NET.Sdk.Web`, then chains `Joinery.Dovetail.Sdk`. That is the same thing as naming
both yourself:

```xml
<Project Sdk="Microsoft.NET.Sdk.Web">
  <Sdk Name="Joinery.Dovetail.Sdk" Version="1.2.3" />
</Project>
```

So the project builds exactly as it did with the Microsoft SDK. On top of that, `Joinery.Dovetail.Sdk` detects the host from what the
Microsoft SDK set (see [DovetailHost](../../reference/dovetail-host/)), adds the Dovetail packages the project needs, and emits the
bootstrapping.

The others work the same way. `Microsoft.NET.Sdk.WindowsDesktop` has been unnecessary since .NET 5 (the SDK warns `NETSDK1137`):
`Microsoft.NET.Sdk` with `UseWPF` or `UseWindowsForms` is enough, and so is `Joinery.Dovetail.Sdk`. Its mirror is for projects that
have not moved off it yet.

## Aspire AppHosts

There is no Aspire SDK to mirror any more. Since Aspire 17 a C# AppHost is `Microsoft.NET.Sdk` with the `Aspire.Hosting.AppHost`
and `Aspire.Hosting.Dotnet` packages, and `Aspire.AppHost.Sdk` is obsolete (`ASPIRE012`). So an AppHost swaps `Microsoft.NET.Sdk` for
`Joinery.Dovetail.Sdk`, like any other project, and keeps its Aspire packages:

```xml
<Project Sdk="Joinery.Dovetail.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Aspire.Hosting.AppHost" Version="17.0.0" />
    <PackageReference Include="Aspire.Hosting.Dotnet" Version="17.0.0" />
  </ItemGroup>
</Project>
```

`Aspire.Hosting.AppHost` sets `IsAspireHost` itself. Add .NET projects as resources with `AddDotnetProject`: without
`Aspire.AppHost.Sdk`, a project reference no longer generates `Projects.*` metadata. Builds resolve the Aspire CLI (`ASPIRE009` when
they can't), so install it alongside, at the same version as the packages.

An AppHost is detected as such: a project that references `Aspire.Hosting.AppHost` gets `Joinery.Dovetail.Aspire` and the
`DistributedApplication` host in place of the generic host, so `ConfigureDovetail` extends `IDistributedApplicationBuilder`. It applies
the `IDistributedApplicationBuilderJoint` joints of the AppHost and of the assemblies it references, in dependency order, then builds the
application, so the resources can come from joints instead of `Program.cs`:

```c#
await using var app = await DistributedApplication.CreateBuilder(args).ConfigureDovetail();
await app.RunAsync();
```

```c#
// sample/SdkSample/SdkSample.AppHost/WebResourceJoint.cs
[DovetailExport]
public sealed class WebResourceJoint : IDistributedApplicationBuilderJoint
{
    /// <inheritdoc />
    public void Register(IDovetailContext context, IDistributedApplicationBuilder builder)
    {
        var web = builder
                 .AddDotnetProject("web", "../SdkSample.Web/SdkSample.Web.csproj")
                 .WithExternalHttpEndpoints()
                 .WithHttpHealthCheck("/health");
        context.Set(new WebResource(web));
    }
}
```

A joint that needs another's resource runs after it, and finds the resource in the context:

```c#
// sample/SdkSample/SdkSample.AppHost/WorkerResourceJoint.cs
[DovetailExport]
[DependsOnJoint<WebResourceJoint>]
public sealed class WorkerResourceJoint : IDistributedApplicationBuilderJoint
{
    /// <inheritdoc />
    public void Register(IDovetailContext context, IDistributedApplicationBuilder builder)
    {
        var web = context.Get<WebResource>()
                  ?? throw new InvalidOperationException($"{nameof(WebResourceJoint)} has not added the web resource.");
        builder
           .AddDotnetProject("worker", "../SdkSample.Worker/SdkSample.Worker.csproj")
           .WithReference(web.Builder)
           .WaitFor(web.Builder);
    }
}
```

The joint is in `Joinery.Dovetail.Aspire`, which any project that references `Aspire.Hosting` gets, so a library can ship resources
to every AppHost that references it. The AppHost's helper applies only these joints and the `DistributedApplication` host-created ones:
an AppHost has no services or configuration of its own for joints to add to. `DovetailEnableAspire=false` leaves Aspire out (the
AppHost is a generic host again), `DovetailAspireHost=false` only the host.

The services an AppHost runs are ordinary Dovetail applications. Aspire's "service defaults" fit in a library of joints that each
service references, with nothing to call: `sample/SdkSample/SdkSample.ServiceDefaults` turns on OpenTelemetry with the OTLP exporter
(an `IOpenTelemetryJoint`) and service discovery with health checks (an `IServiceJoint`). The whole sample, an AppHost that runs
`SdkSample.Web` and `SdkSample.Worker`, is in `sample/SdkSample` (`mise run sample:aspire`).

`Joinery.Dovetail.Sdk.Aspire.AppHost`, the mirror of `Aspire.AppHost.Sdk`, is no longer published. A project that used it switches to
`Joinery.Dovetail.Sdk` as above.

## Azure Functions

`Azure.Functions.Sdk` is the MSBuild SDK for Azure Functions isolated worker applications, and it comes from NuGet.
`Joinery.Dovetail.Sdk.Azure.Functions` imports it at the version it was built against, unless `DovetailAzureFunctionsSdkVersion` says
otherwise. The Functions SDK is imported before any of the project's files, so set that property where MSBuild sees it first, as an
environment variable or on the command line:

```bash
dotnet build -p:DovetailAzureFunctionsSdkVersion=1.2.0
```

`Azure.Functions.Sdk` leaves `Microsoft.Azure.Functions.Worker`, the isolated worker every Functions application needs, to the
application. `Joinery.Dovetail.Sdk.Azure.Functions` adds it for you, as an implicit package reference at the version it was built
against (`DovetailAzureFunctionsWorkerVersion` picks another), so a project only references its trigger and binding extensions:

```xml
<Project Sdk="Joinery.Dovetail.Sdk.Azure.Functions">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Microsoft.Azure.Functions.Worker.Extensions.Http.AspNetCore" Version="2.1.1" />
  </ItemGroup>
</Project>
```

A project that references `Microsoft.Azure.Functions.Worker` itself keeps its own reference and version, and the SDK adds nothing. Do
that when an extension needs a newer worker than the SDK's, since NuGet reports a package downgrade (`NU1605`) for the implicit one. With
central package management, a `PackageVersion` for the worker in `Directory.Packages.props` sets the version of the implicit reference;
with `DovetailEnableCentralPackageVersions` on (the default), restore writes that `PackageVersion` to `Dovetail.Packages.props` for you (see
[Central package versions](#central-package-versions)).

`Azure.Functions.Sdk` brings `Microsoft.NET.Sdk.Worker`, so the application is a generic host (`HostApplication`). It also gets the
`FunctionsApplication` host, whose `ConfigureDovetail` extends the `FunctionsApplicationBuilder` that `FunctionsApplication.CreateBuilder`
returns:

```csharp
using Microsoft.Azure.Functions.Worker.Builder;

var host = await FunctionsApplication.CreateBuilder(args).ConfigureDovetail();
await host.RunAsync();
```

`FunctionsApplicationBuilder` is both an `IHostApplicationBuilder` and an `IFunctionsWorkerApplicationBuilder`, so the host application
joints for either run on it. A library that adds worker middleware declares a joint for the worker builder, and the context carries the
builder under that type too (`context.Get<IFunctionsWorkerApplicationBuilder>()`):

```csharp
using System.Threading.Tasks;
using Joinery.Dovetail;
using Joinery.Dovetail.Attributes;
using Joinery.Dovetail.Joints;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Middleware;
using Microsoft.Extensions.Hosting;

[DovetailExport]
public class CorrelationJoint : IHostApplicationJoint<IFunctionsWorkerApplicationBuilder>
{
    public void Register(IDovetailContext context, IFunctionsWorkerApplicationBuilder builder) =>
        builder.UseMiddleware<CorrelationMiddleware>();
}

public class CorrelationMiddleware : IFunctionsWorkerMiddleware
{
    public Task Invoke(FunctionContext context, FunctionExecutionDelegate next) => next(context);
}
```

A project on the older `Microsoft.Azure.Functions.Worker.Sdk` package (`Microsoft.NET.Sdk` with an `Exe` and a reference to
`Microsoft.Azure.Functions.Worker`) gets the `FunctionsApplication` host from `Joinery.Dovetail.Sdk` the same way.

## Choosing the version of Joinery.Dovetail.Sdk

A Dovetail SDK chains the `Joinery.Dovetail.Sdk` of its own version: every Dovetail package ships at one version. To chain another, set
`DovetailSdkVersion` in a `Directory.Build.props`. The Microsoft SDK imports that file before the Dovetail SDK reads the property.

## With Joinery.Dovetail.Sdk in a Directory.Build.props

A repository that applies `Joinery.Dovetail.Sdk` to every project from a `Directory.Build.props` can still switch a project to a
Dovetail SDK. The Dovetail SDK sees that `Joinery.Dovetail.Sdk` is already there and does not apply it a second time.

## Central package versions

Some Dovetail SDKs add third-party packages to a project, as implicit package references:

| Package                            | Added by                                                                                      | Version property without the flag               |
| ---------------------------------- | --------------------------------------------------------------------------------------------- | ----------------------------------------------- |
| `ConsoleAppFramework`              | `Joinery.Dovetail.Sdk.Console`                                                                | `DovetailConsoleAppFrameworkVersion`            |
| `Microsoft.Extensions.Hosting`     | `Joinery.Dovetail.Sdk.Console`, and a file-based app on the generic host                      | `DovetailMicrosoftExtensionsHostingVersion`     |
| `OpenTelemetry.Extensions.Hosting` | a file-based app on the generic host                                                          | `DovetailOpenTelemetryExtensionsHostingVersion` |
| `ModularPipelines`                 | `Joinery.Dovetail.Sdk.ModularPipelines` ([ModularPipelines](../../guides/modular-pipelines/)) | `DovetailModularPipelinesVersion`               |
| `Microsoft.Azure.Functions.Worker` | `Joinery.Dovetail.Sdk.Azure.Functions` ([Azure Functions](#azure-functions))                  | `DovetailAzureFunctionsWorkerVersion`           |

Each comes at the version the SDK was built with, and its property picks another. So the versions only move when the SDK's version
does, or when someone edits a property. In a repository that manages its package versions centrally (`ManagePackageVersionsCentrally` in a
`Directory.Packages.props`), the SDKs write them to a file of its own instead, where Renovate, or anyone, updates them like any other
`PackageVersion`. That is on by default. Turn it off in `Directory.Build.props`:

```xml
<Project>
  <PropertyGroup>
    <DovetailEnableCentralPackageVersions>false</DovetailEnableCentralPackageVersions>
  </PropertyGroup>
</Project>
```

An environment variable or a global property works too. The SDK looks for the file before it reads the project, so the project file is
too late to turn it back on once it was off (the build warns `DT0022`). Without central package management, or with the flag off,
nothing changes: the SDKs add their packages at the version properties above.

A repository on central package management that moves to this version of the SDK gets the file on its next restore, and has to commit
it: a continuous integration build never writes the file, and fails with `DT0020` while an entry is missing. It is a feature of the Dovetail SDKs; a project that
references the Dovetail packages without one doesn't get it.

The `Joinery.Dovetail.*` packages are not in the file. They move with the SDK, at its own version.

### Dovetail.Packages.props

The file is `Dovetail.Packages.props`, beside the repository's root `Directory.Packages.props`: the topmost one between the project and
the root of its git repository. The SDKs import it just before `Directory.Packages.props`, except when `Joinery.Dovetail.Sdk` is added
as an `<Sdk Name="…" />` element next to another SDK: Dovetail is then only reached after `Directory.Packages.props`, so it imports the
file just after it. `DovetailPackagesPropsPath` names another
place: give it an absolute path, such as `$(MSBuildThisFileDirectory)build/Dovetail.Packages.props` in `Directory.Build.props`, since
a relative one is resolved against each project. Commit the file.

It holds a `PackageVersion` for each of the packages above that a project in the repository gets, and only those. A package the SDK pins
at one version for `net10.0` and earlier and another for `net11.0` and later (today, `Microsoft.Extensions.Hosting`: 10.x and 11.x) has
one entry for each of the two the projects use, under a `TargetFramework` condition. A repository with a console application on
`net10.0` and another that targets `net10.0` and `net11.0` gets:

```xml
<Project>
  <!--
    Written by Joinery.Dovetail.Sdk (DovetailEnableCentralPackageVersions): the versions of the packages the Dovetail SDKs
    add to the projects of this repository. Commit this file. Restore adds the packages a project needs, raises a version
    below the one the SDK pins and, on a restore of a solution, removes the packages no project needs any more.
    Change a version here (or let Renovate do it); pin a package in Directory.Packages.props to take it over.
  -->
  <ItemGroup>
    <PackageVersion Include="ConsoleAppFramework" Version="5.8.1" />
  </ItemGroup>
  <ItemGroup Condition="!$([MSBuild]::IsTargetFrameworkCompatible('$(TargetFramework)', 'net11.0'))">
    <PackageVersion Include="Microsoft.Extensions.Hosting" Version="10.0.16" />
  </ItemGroup>
  <ItemGroup Condition="$([MSBuild]::IsTargetFrameworkCompatible('$(TargetFramework)', 'net11.0'))">
    <PackageVersion Include="Microsoft.Extensions.Hosting" Version="11.0.1" />
  </ItemGroup>
</Project>
```

Change a version in it by hand, or let Renovate do it. The SDK edits the file in place, and only when its contents change: a comment,
a `Label` or a group of the repository's own stays where it is. An entry under any other condition is the repository's too: the SDK
keeps it as it is, never raises or removes it, and a project whose target framework that condition leaves out gets Dovetail's entry
beside it. Two entries for the same package that both apply make NuGet warn `NU1506`, so pin a package that needs a condition of its
own in `Directory.Packages.props` instead (see below).

### What restore does with it

Restore keeps the file up to date. It updates the file once, after every project of the restore has said what it needs, and under a
lock that other restores and builds wait for, so projects restored in parallel can't corrupt it.

- **The first restore.** The file doesn't exist yet. Restore resolves each package at the version the SDK pins, writes the file and
  logs what it added (`Dovetail: …: added ConsoleAppFramework 5.8.1; …`). From the next evaluation on, the versions come from the file.
- **A project needs a package the file lacks.** Restore adds its entry, at the version the SDK pins.
- **An entry is below the version the SDK pins.** After an update of the SDK, say: restore raises the entry to the SDK's version. It never
  lowers one, and it leaves a range (`[5.8.0]`) or a floating version alone.
- **The repository pins the package itself**, with a `PackageVersion` in `Directory.Packages.props`. Its version wins, and Dovetail's entry
  is ignored, so NuGet sees one version (no `NU1506`); the next restore of a solution removes Dovetail's entry from the file (a restore
  of a single project leaves it there, ignored). A `<PackageVersion Update="…" Version="…" />` in `Directory.Packages.props` that
  changes Dovetail's entry wins too, and is never raised; not with `<Sdk Name="Joinery.Dovetail.Sdk" />` next to another SDK, though,
  where the file comes after `Directory.Packages.props` and the `Update` finds nothing to change: pin the package with `Include` there.
- **No project needs a package any more.** The last console application was removed, say. A restore of a solution (`dotnet restore`
  or `dotnet build` of a `.sln` or `.slnx`) removes its entry. A restore of a single project only adds and raises, never removes.
  Before removing an entry, the restore also evaluates the projects under the file's folder that the solution leaves out, and reads
  the file-based apps there (`#:sdk Joinery.Dovetail.Sdk…`); an entry one of them needs stays. If one of those projects can't be
  evaluated (a separate `dotnet msbuild` evaluates them, so one that is broken can't fail the restore), nothing is removed. A restore of
  a traversal project (`dirs.proj`) doesn't count as one of a solution: the projects it restores can't tell how they were reached.
  Pass `-p:DovetailPruneCentralPackageVersions=true` to remove entries on such a restore; `false` never removes them.
- **A `Dovetail*Version` property is set.** With the flag on, the file decides the version, so a property from the table above is ignored;
  set to anything but the SDK's version, the build warns `DT0021`. Change the version in `Dovetail.Packages.props`, or pin the package
  in `Directory.Packages.props`.

A restore that runs no MSBuild targets (Visual Studio's, Rider's, a static graph restore with `RestoreUseStaticGraphEvaluation`) can't
update the file. The build then does: it writes what is missing, raises what is below the SDK's version and logs
`Dovetail: added … which restore did not update`. That build uses the SDK's version, and the next one the file's. The build never removes
an entry, so with such a restore the entries no project needs, and the ones the repository pins itself, stay in the file until a restore
of the solution that runs targets: `dotnet restore App.slnx -p:RestoreUseStaticGraphEvaluation=false`.

Adding or raising an entry changes what a project resolves, so with `RestoreLockedMode` restore the projects locally to regenerate
`packages.lock.json` as well.

### On continuous integration

A build with `ContinuousIntegrationBuild=true` never writes the file:

- An entry a project needs is missing: the build fails with `DT0020`, naming the package (`Microsoft.Extensions.Hosting (net11.0)` for
  an entry per target framework). Restore locally and commit `Dovetail.Packages.props`.
- An entry is below the version the SDK pins: the build uses the SDK's version, and leaves the file as it is.

Set `ContinuousIntegrationBuild` in `Directory.Build.props`, as an environment variable or as a global property. Restore doesn't import
the props of packages, so when it comes from a package (`DotNet.ReproducibleBuilds`, for one), restore still writes the file, and the
build after it fails with `DT0020` for what restore added.

### Renovate

Renovate's NuGet manager reads every `.props` file, `Dovetail.Packages.props` among them, unless the repository's `ignorePaths` or
`includePaths` leave it out (a preset can't override those). The Dovetail repository ships a preset,
[`dovetail-packages.json`](https://github.com/RocketSurgeonsGuild/Dovetail/blob/main/dovetail-packages.json), that enables the
NuGet manager for that file:

```json
{
    "extends": ["github>RocketSurgeonsGuild/Dovetail:dovetail-packages"]
}
```

It turns the NuGet manager on, adds `Dovetail.Packages.props` to the manager's file patterns, and enables updates for the packages in
that file with a `packageRules` entry matched on the file name. Grouping, automerge, labels, schedules and version limits are the
repository's own configuration. A rule in the repository's own `packageRules` that disables NuGet updates comes after the preset's
and still wins, so give such a rule `"matchFileNames": ["!**/Dovetail.Packages.props"]` to leave the file out of it. The manager
itself can't be turned on for one file only, and an `enabledManagers` list without `nuget` still turns it off. To update only this file, list `nuget` and disable
it for the rest (`npm` stands for the managers the repository already lists):

```json
{
    "extends": ["github>RocketSurgeonsGuild/Dovetail:dovetail-packages"],
    "enabledManagers": ["npm", "nuget"],
    "packageRules": [
        {
            "matchManagers": ["nuget"],
            "matchFileNames": ["!**/Dovetail.Packages.props"],
            "enabled": false
        }
    ]
}
```

Renovate updates each `PackageVersion` on its own, conditions or not, so without a limit it offers the `net10.0` entry of
`Microsoft.Extensions.Hosting` the 11.x release too, which doesn't support `net10.0`. A repository that targets both keeps the `net10.0`
entry on 10.x with a rule of its own, as Dovetail's own Renovate configuration does:

```json
{
    "packageRules": [
        {
            "description": "Dovetail.Packages.props: the net10.0 entry stays on 10.x",
            "matchFileNames": ["**/Dovetail.Packages.props"],
            "matchPackageNames": ["Microsoft.Extensions.Hosting"],
            "matchCurrentVersion": "/^10\\./",
            "allowedVersions": "<11.0.0"
        }
    ]
}
```

Add `OpenTelemetry.Extensions.Hosting`, with its own version boundary, if the SDK ever pins it per target framework too; today it has one
version, and one entry. The `Directory.Packages.props` entries of a repository that already holds `Microsoft.Extensions.*` this way need no
second rule: leave out `matchFileNames` and the one rule covers both files.

### Packages from other libraries

Dovetail's SDKs are not the only ones that add packages. Anything evaluated before the Dovetail SDK's targets (another MSBuild SDK's
props or targets, a `Directory.Build.props`) can declare a package for `Dovetail.Packages.props` with a `DovetailCentralPackageVersion`
item:

```xml
<ItemGroup>
    <DovetailCentralPackageVersion Include="Some.Package" Version="1.2.3" />
    <!-- A package with a version per target framework: a base one, then one from each target framework on, lowest first -->
    <DovetailCentralPackageVersion Include="Other.Package" Version="10.0.1" />
    <DovetailCentralPackageVersion Include="Other.Package" Version="11.0.1" TargetFramework="net11.0" />
    <DovetailCentralPackageVersion Include="Other.Package" Version="12.0.0" TargetFramework="net12.0" />
</ItemGroup>
```

A package with a version per target framework gets an entry for each range its pins cut out, each under its own condition (here:
before `net11.0`, `net11.0` up to `net12.0`, and `net12.0` and later), and only for the ranges the repository's projects are in. No
target framework is built in: a pin for a later one is one more item, and when a package gains one, restore moves its entries to the
new ranges.

`Version` is the contributor's pin, and the entry follows the same rules as Dovetail's own: restore writes it when a project needs
the package, raises a version below the pin, and a restore of the solution removes it once no project needs it. A project needs the
package when it gets it as a `DovetailSdkImplicitPackageReference`, or references it itself without a version
(`<PackageReference Include="Some.Package" />`, in the project, a `Directory.Build.props` or a `Directory.Build.targets`); until the
file has the entry, the package restores at the pin. A package that a `Directory.Build.props` or `Directory.Build.targets` anywhere
in the repository references keeps its entry on a restore of the solution, even when no project of the solution gets that reference. A package Dovetail
manages itself stays Dovetail's, and one the repository pins in `Directory.Packages.props` stays the repository's.

Restore doesn't import the `build` assets of NuGet packages, so an item declared there is only seen by the build: the entry is then
written by the first build instead of the first restore, and is never removed. Declare it from an MSBuild SDK or the repository's own
files to have restore manage it. The items do nothing with `DovetailEnableCentralPackageVersions` off.

### Diagnostics

| Id       | Severity | Meaning                                                                                                                                                                  |
| -------- | -------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| `DT0020` | Error    | On a continuous integration build, `Dovetail.Packages.props` has no entry for a package a project needs, or restore had to add one. Restore locally and commit the file. |
| `DT0021` | Warning  | A `Dovetail*Version` property is set to a version other than the SDK's while the flag is on, so it is ignored.                                                           |
| `DT0022` | Warning  | `DovetailEnableCentralPackageVersions` is set after `Directory.Build.props`, so `Dovetail.Packages.props` is not used.                                                   |
| `DT0023` | Warning  | The file could not be updated (another build held the lock for a minute, or the file could not be written). The build uses the SDK's versions.                           |
