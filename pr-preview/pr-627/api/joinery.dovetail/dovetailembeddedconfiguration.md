# DovetailEmbeddedConfiguration

- Kind: `class`
- Package: [Joinery.Dovetail](/Dovetail/pr-preview/pr-627/api/joinery.dovetail.md)
- Version: `0.10.1-pr.14`
- Namespace: `Joinery.Dovetail`
- Target framework: `net10.0`
- Source: [GitHub](https://github.com/RocketSurgeonsGuild/Dovetail/blob/Branch.pull-627-merge.Sha.f40284c3db5799c8d1a5fc950a1edcd70290c111/src/Joinery.Dovetail/DovetailEmbeddedConfiguration.cs)

Loads configuration files that the Dovetail SDK embedded into an assembly as manifest resources, for hosts that have no file system to read them from (mobile and other app-package hosts).

## Definition

```csharp
namespace Joinery.Dovetail;

public static class DovetailEmbeddedConfiguration
{
    // ...
}
```

## Remarks

A host turns this on by setting [DovetailEmbeddedConfiguration.AssemblyKey](/Dovetail/pr-preview/pr-627/api/joinery.dovetail/dovetailembeddedconfiguration/fields.md#assemblykey) on the context to the assembly that carries the application's configuration. The configuration joints then read the embedded copies instead of files on disk.

## Methods

- [get_EmbeddedConfigurationAssembly(IDovetailContext)](/Dovetail/pr-preview/pr-627/api/joinery.dovetail/dovetailembeddedconfiguration/methods.md#get-embeddedconfigurationassembly-idovetailcontext) : `Assembly?` `static`
- [GetConventionalFileNames(IDovetailContext, ReadOnlySpan<string>)](/Dovetail/pr-preview/pr-627/api/joinery.dovetail/dovetailembeddedconfiguration/methods.md#getconventionalfilenames-idovetailcontext-readonlyspan-string) : `IReadOnlyList<string>` `static` -- Gets the conventional configuration file names, lowest precedence first: `appsettings`, the application name, each of those qualified by the environment name, and each of those qualified by `local`.
- [OpenResource(Assembly, ReadOnlySpan<string>)](/Dovetail/pr-preview/pr-627/api/joinery.dovetail/dovetailembeddedconfiguration/methods.md#openresource-assembly-readonlyspan-string) : `Stream?` `static` -- Opens the first embedded resource that matches one of `fileNames`, in order. A resource matches when its name is the file name itself (the Dovetail SDK's naming) or ends with `.{fileName}` (the default manifest naming of other tools).

## Fields

- [AssemblyKey](/Dovetail/pr-preview/pr-627/api/joinery.dovetail/dovetailembeddedconfiguration/fields.md#assemblykey) : `string` `static` -- The context key that holds the `Reflection.Assembly` the application's configuration files are embedded in.
