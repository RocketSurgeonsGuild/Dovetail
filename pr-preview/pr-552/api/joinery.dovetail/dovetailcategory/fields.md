# DovetailCategory Fields

- Package: [Joinery.Dovetail](/Dovetail/pr-preview/pr-552/api/joinery.dovetail.md)
- Type: [DovetailCategory](/Dovetail/pr-preview/pr-552/api/joinery.dovetail/dovetailcategory.md)
- Kind: `Fields`
- Members: `2`

The category of a given convention

<a id="application"></a>

## Application

- Name: `Application`
- Modifiers: `static` `const`
- Returns: `string`
- Source: [GitHub](https://github.com/RocketSurgeonsGuild/Dovetail/blob/Branch.pull-552-merge.Sha.befa3b5bddb1fb2d629495265a29163e1f110a03/src/Joinery.Dovetail/DovetailCategory.cs)

This convention is loaded for any application that might be starting

```csharp
public const static string Application
```

## Remarks

Application is the default category for a convention

<a id="core"></a>

## Core

- Name: `Core`
- Modifiers: `static` `const`
- Returns: `string`
- Source: [GitHub](https://github.com/RocketSurgeonsGuild/Dovetail/blob/Branch.pull-552-merge.Sha.befa3b5bddb1fb2d629495265a29163e1f110a03/src/Joinery.Dovetail/DovetailCategory.cs)

This convention is to load for any infrastructure bits (serializer, logging, etc)

```csharp
public const static string Core
```
