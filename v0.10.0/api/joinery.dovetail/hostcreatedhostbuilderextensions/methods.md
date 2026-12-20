# HostCreatedHostBuilderExtensions Methods

- Package: [Joinery.Dovetail](/Dovetail/v0.10.0/api/joinery.dovetail.md)
- Type: [HostCreatedHostBuilderExtensions](/Dovetail/v0.10.0/api/joinery.dovetail/hostcreatedhostbuilderextensions.md)
- Kind: `Methods`
- Members: `2`

Builder-method extensions for applying HostCreated parts to a [DovetailContextBuilder](/Dovetail/v0.10.0/api/joinery.dovetail/dovetailcontextbuilder.md).

<a id="configurehostcreated"></a>
<a id="configurehostcreated-dovetailcontextbuilder-hostcreatedjointdelegate-thost-int-dovetailcategory-dovetailhosttype-string"></a>

## ConfigureHostCreated(DovetailContextBuilder, HostCreatedJointDelegate<THost>, int, DovetailCategory?, DovetailHostType, string?)

- Name: `ConfigureHostCreated(DovetailContextBuilder, HostCreatedJointDelegate<THost>, int, DovetailCategory?, DovetailHostType, string?)`
- Modifiers: `extension`
- Returns: [DovetailContextBuilder](/Dovetail/v0.10.0/api/joinery.dovetail/dovetailcontextbuilder.md)
- Source: [GitHub](https://github.com/RocketSurgeonsGuild/Dovetail/blob/Branch.main.Sha.92953070e0391d9abae97d1e31e0a8b2f0b4065d/src/Joinery.Dovetail/obj/Release/net10.0/DovetailJoint.HostCreated.g.cs)

```csharp
public static class HostCreatedHostBuilderExtensions
{
    public static DovetailContextBuilder ConfigureHostCreated<THost>(
        this DovetailContextBuilder container,
        HostCreatedJointDelegate<THost> @delegate,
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

- `container` ([DovetailContextBuilder](/Dovetail/v0.10.0/api/joinery.dovetail/dovetailcontextbuilder.md))
- `delegate` ([HostCreatedJointDelegate<THost>](/Dovetail/v0.10.0/api/joinery.dovetail/hostcreatedjointdelegate-1.md))
- `priority` (`int`) `optional`
- `category` ([DovetailCategory?](/Dovetail/v0.10.0/api/joinery.dovetail/dovetailcategory.md)) `optional`
- `hostType` ([DovetailHostType](/Dovetail/v0.10.0/api/joinery.dovetail/dovetailhosttype.md)) `optional`
- `expression` (`string?`) `optional`

<a id="configurehostcreated-dovetailcontextbuilder-hostcreatedasyncjointdelegate-thost-int-dovetailcategory-dovetailhosttype-string"></a>

## ConfigureHostCreated(DovetailContextBuilder, HostCreatedAsyncJointDelegate<THost>, int, DovetailCategory?, DovetailHostType, string?)

- Name: `ConfigureHostCreated(DovetailContextBuilder, HostCreatedAsyncJointDelegate<THost>, int, DovetailCategory?, DovetailHostType, string?)`
- Modifiers: `extension`
- Returns: [DovetailContextBuilder](/Dovetail/v0.10.0/api/joinery.dovetail/dovetailcontextbuilder.md)
- Source: [GitHub](https://github.com/RocketSurgeonsGuild/Dovetail/blob/Branch.main.Sha.92953070e0391d9abae97d1e31e0a8b2f0b4065d/src/Joinery.Dovetail/obj/Release/net10.0/DovetailJoint.HostCreated.g.cs)

```csharp
public static class HostCreatedHostBuilderExtensions
{
    public static DovetailContextBuilder ConfigureHostCreated<THost>(
        this DovetailContextBuilder container,
        HostCreatedAsyncJointDelegate<THost> @delegate,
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

- `container` ([DovetailContextBuilder](/Dovetail/v0.10.0/api/joinery.dovetail/dovetailcontextbuilder.md))
- `delegate` ([HostCreatedAsyncJointDelegate<THost>](/Dovetail/v0.10.0/api/joinery.dovetail/hostcreatedasyncjointdelegate-1.md))
- `priority` (`int`) `optional`
- `category` ([DovetailCategory?](/Dovetail/v0.10.0/api/joinery.dovetail/dovetailcategory.md)) `optional`
- `hostType` ([DovetailHostType](/Dovetail/v0.10.0/api/joinery.dovetail/dovetailhosttype.md)) `optional`
- `expression` (`string?`) `optional`
