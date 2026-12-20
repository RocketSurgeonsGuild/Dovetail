# StashboxHostBuilderExtensions Methods

- Package: [Joinery.Dovetail.Stashbox](/Dovetail/v0.10.0/api/joinery.dovetail.stashbox.md)
- Type: [StashboxHostBuilderExtensions](/Dovetail/v0.10.0/api/joinery.dovetail.stashbox/stashboxhostbuilderextensions.md)
- Kind: `Methods`
- Members: `2`

Builder-method extensions for applying Stashbox parts to a `Dovetail.DovetailContextBuilder`.

<a id="configurestashbox"></a>
<a id="configurestashbox-dovetailcontextbuilder-stashboxjointdelegate-int-dovetailcategory-dovetailhosttype-string"></a>

## ConfigureStashbox(DovetailContextBuilder, StashboxJointDelegate, int, DovetailCategory?, DovetailHostType, string?)

- Name: `ConfigureStashbox(DovetailContextBuilder, StashboxJointDelegate, int, DovetailCategory?, DovetailHostType, string?)`
- Modifiers: `extension`
- Returns: `DovetailContextBuilder`
- Source: [GitHub](https://github.com/RocketSurgeonsGuild/Dovetail/blob/Branch.main.Sha.92953070e0391d9abae97d1e31e0a8b2f0b4065d/src/Joinery.Dovetail.Stashbox/obj/Release/net10.0/DovetailJoint.Stashbox.g.cs)

```csharp
public static class StashboxHostBuilderExtensions
{
    public static DovetailContextBuilder ConfigureStashbox(
        this DovetailContextBuilder container,
        StashboxJointDelegate @delegate,
        int priority = 0,
        DovetailCategory? category = null,
        DovetailHostType hostType = DovetailHostType.Undefined,
        string? expression = null)
    {
        // ...
    }
}
```

## Parameters

- `container` (`DovetailContextBuilder`)
- `delegate` ([StashboxJointDelegate](/Dovetail/v0.10.0/api/joinery.dovetail.stashbox/stashboxjointdelegate.md))
- `priority` (`int`) `optional`
- `category` (`DovetailCategory?`) `optional`
- `hostType` (`DovetailHostType`) `optional`
- `expression` (`string?`) `optional`

<a id="configurestashbox-dovetailcontextbuilder-stashboxasyncjointdelegate-int-dovetailcategory-dovetailhosttype-string"></a>

## ConfigureStashbox(DovetailContextBuilder, StashboxAsyncJointDelegate, int, DovetailCategory?, DovetailHostType, string?)

- Name: `ConfigureStashbox(DovetailContextBuilder, StashboxAsyncJointDelegate, int, DovetailCategory?, DovetailHostType, string?)`
- Modifiers: `extension`
- Returns: `DovetailContextBuilder`
- Source: [GitHub](https://github.com/RocketSurgeonsGuild/Dovetail/blob/Branch.main.Sha.92953070e0391d9abae97d1e31e0a8b2f0b4065d/src/Joinery.Dovetail.Stashbox/obj/Release/net10.0/DovetailJoint.Stashbox.g.cs)

```csharp
public static class StashboxHostBuilderExtensions
{
    public static DovetailContextBuilder ConfigureStashbox(
        this DovetailContextBuilder container,
        StashboxAsyncJointDelegate @delegate,
        int priority = 0,
        DovetailCategory? category = null,
        DovetailHostType hostType = DovetailHostType.Undefined,
        string? expression = null)
    {
        // ...
    }
}
```

## Parameters

- `container` (`DovetailContextBuilder`)
- `delegate` ([StashboxAsyncJointDelegate](/Dovetail/v0.10.0/api/joinery.dovetail.stashbox/stashboxasyncjointdelegate.md))
- `priority` (`int`) `optional`
- `category` (`DovetailCategory?`) `optional`
- `hostType` (`DovetailHostType`) `optional`
- `expression` (`string?`) `optional`
