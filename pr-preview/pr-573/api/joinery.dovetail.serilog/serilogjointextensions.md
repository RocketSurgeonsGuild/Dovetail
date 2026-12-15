# SerilogJointExtensions

- Kind: `class`
- Package: [Joinery.Dovetail.Serilog](/Dovetail/pr-preview/pr-573/api/joinery.dovetail.serilog.md)
- Version: `0.9.2-pr.10`
- Namespace: `Joinery.Dovetail.Joints`
- Target framework: `net10.0`
- Source: [GitHub](https://github.com/RocketSurgeonsGuild/Dovetail/blob/Branch.pull-573-merge.Sha.6600ffee567290e6c45f7393cd308c951dc34184/src/Joinery.Dovetail.Serilog/obj/Release/net10.0/DovetailJoint.Serilog.g.cs)

Extension methods for applying Serilog parts.

## Definition

```csharp
namespace Joinery.Dovetail.Joints;

public static class SerilogJointExtensions
{
    // ...
}
```

## Methods

- [ApplySerilog(LoggerConfiguration, IDovetailContext, IServiceCollection, CancellationToken)](/Dovetail/pr-preview/pr-573/api/joinery.dovetail.serilog/serilogjointextensions/methods.md#applyserilog-loggerconfiguration-idovetailcontext-iservicecollection-cancellationtoken) : `ValueTask` `extension` -- Applies the registered Serilog parts.
