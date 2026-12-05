# SerilogJointExtensions

- Kind: `class`
- Package: [Joinery.Dovetail.Serilog](/Dovetail/pr-preview/pr-525/api/joinery.dovetail.serilog.md)
- Version: `0.9.1-pr.22`
- Namespace: `Joinery.Dovetail.Joints`
- Target framework: `net10.0`
- Source: [GitHub](https://github.com/RocketSurgeonsGuild/Dovetail/blob/Branch.pull-525-merge.Sha.edd4338d7066302a443278bf76a7893193725c55/src/Joinery.Dovetail.Serilog/obj/Release/net10.0/DovetailJoint.Serilog.g.cs)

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

- [ApplySerilog(LoggerConfiguration, IDovetailContext, IServiceCollection, CancellationToken)](/Dovetail/pr-preview/pr-525/api/joinery.dovetail.serilog/serilogjointextensions/methods.md#applyserilog-loggerconfiguration-idovetailcontext-iservicecollection-cancellationtoken) : `ValueTask` `extension` -- Applies the registered Serilog parts.
