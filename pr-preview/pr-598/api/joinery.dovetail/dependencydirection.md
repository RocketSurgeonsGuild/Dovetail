# DependencyDirection

- Kind: `enum`
- Package: [Joinery.Dovetail](/Dovetail/pr-preview/pr-598/api/joinery.dovetail.md)
- Version: `0.9.3-pr.13`
- Namespace: `Joinery.Dovetail.Infrastructure`
- Target framework: `net10.0`
- Source: [GitHub](https://github.com/RocketSurgeonsGuild/Dovetail/blob/Branch.pull-598-merge.Sha.57adefb0a15f3a56767bf9935518785b4cbd277d/src/Joinery.Dovetail/Infrastructure/DependencyDirection.cs)

Defines the dependency direction of the given type

## Definition

```csharp
namespace Joinery.Dovetail.Infrastructure;

public enum DependencyDirection
```

## Enum Members

| Name | Value | Description |
| --- | --- | --- |
| DependsOn | 0 | Order the convention to be run before this one. |
| DependentOf | 1 | Order the convention to be run after this one. |
