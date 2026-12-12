# StashboxOptions

- Kind: `class`
- Package: [Joinery.Dovetail.Stashbox](/Dovetail/pr-preview/pr-550/api/joinery.dovetail.stashbox.md)
- Version: `0.9.1-pr.43`
- Namespace: `Joinery.Dovetail.Stashbox`
- Target framework: `net10.0`
- Source: [GitHub](https://github.com/RocketSurgeonsGuild/Dovetail/blob/Branch.pull-550-merge.Sha.8daf8888614754b68ab1aab3791bd5aa434bbac7/src/Joinery.Dovetail.Stashbox/StashboxOptions.cs)

Options for building the Stashbox Container

## Definition

```csharp
namespace Joinery.Dovetail.Stashbox;

public class StashboxOptions
{
    // ...
}
```

## Constructors

- [StashboxOptions](/Dovetail/pr-preview/pr-550/api/joinery.dovetail.stashbox/stashboxoptions/constructors.md#constructor)

## Properties

- [ConfigureContainer](/Dovetail/pr-preview/pr-550/api/joinery.dovetail.stashbox/stashboxoptions/properties.md#configurecontainer) : `Action<ContainerConfigurator>` `get; set` -- Configures the container (registration behavior, disposable transient tracking, etc.). Applied when the container is created and again once the service collection has been registered, so these settings win over the defaults set by the Microsoft.Extensions.DependencyInjection adapter.
- [ValidateLifetimesInDevelopment](/Dovetail/pr-preview/pr-550/api/joinery.dovetail.stashbox/stashboxoptions/properties.md#validatelifetimesindevelopment) : `bool` `get; set` -- Enables lifetime validation when the environment is Development (defaults to true)
- [ValidateOnBuild](/Dovetail/pr-preview/pr-550/api/joinery.dovetail.stashbox/stashboxoptions/properties.md#validateonbuild) : `bool` `get; set` -- Validates the whole container once the service provider has been built (defaults to false)
