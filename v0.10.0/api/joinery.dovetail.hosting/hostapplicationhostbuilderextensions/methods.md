# HostApplicationHostBuilderExtensions Methods

- Package: [Joinery.Dovetail.Hosting](/Dovetail/v0.10.0/api/joinery.dovetail.hosting.md)
- Type: [HostApplicationHostBuilderExtensions](/Dovetail/v0.10.0/api/joinery.dovetail.hosting/hostapplicationhostbuilderextensions.md)
- Kind: `Methods`
- Members: `2`

Builder-method extensions for applying HostApplication parts to a `Dovetail.DovetailContextBuilder`.

<a id="configurehostapplication"></a>
<a id="configurehostapplication-dovetailcontextbuilder-hostapplicationjointdelegate-tbuilder-int-dovetailcategory-dovetailhosttype-string"></a>

## ConfigureHostApplication(DovetailContextBuilder, HostApplicationJointDelegate<TBuilder>, int, DovetailCategory?, DovetailHostType, string?)

- Name: `ConfigureHostApplication(DovetailContextBuilder, HostApplicationJointDelegate<TBuilder>, int, DovetailCategory?, DovetailHostType, string?)`
- Modifiers: `extension`
- Returns: `DovetailContextBuilder`
- Source: [GitHub](https://github.com/RocketSurgeonsGuild/Dovetail/blob/Branch.main.Sha.92953070e0391d9abae97d1e31e0a8b2f0b4065d/src/Joinery.Dovetail.Hosting/obj/Release/net10.0/DovetailJoint.HostApplication.g.cs)

```csharp
public static class HostApplicationHostBuilderExtensions
{
    public static DovetailContextBuilder ConfigureHostApplication<TBuilder>(
        this DovetailContextBuilder container,
        HostApplicationJointDelegate<TBuilder> @delegate,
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
- `delegate` ([HostApplicationJointDelegate<TBuilder>](/Dovetail/v0.10.0/api/joinery.dovetail.hosting/hostapplicationjointdelegate-1.md))
- `priority` (`int`) `optional`
- `category` (`DovetailCategory?`) `optional`
- `hostType` (`DovetailHostType`) `optional`
- `expression` (`string?`) `optional`

<a id="configurehostapplication-dovetailcontextbuilder-hostapplicationasyncjointdelegate-tbuilder-int-dovetailcategory-dovetailhosttype-string"></a>

## ConfigureHostApplication(DovetailContextBuilder, HostApplicationAsyncJointDelegate<TBuilder>, int, DovetailCategory?, DovetailHostType, string?)

- Name: `ConfigureHostApplication(DovetailContextBuilder, HostApplicationAsyncJointDelegate<TBuilder>, int, DovetailCategory?, DovetailHostType, string?)`
- Modifiers: `extension`
- Returns: `DovetailContextBuilder`
- Source: [GitHub](https://github.com/RocketSurgeonsGuild/Dovetail/blob/Branch.main.Sha.92953070e0391d9abae97d1e31e0a8b2f0b4065d/src/Joinery.Dovetail.Hosting/obj/Release/net10.0/DovetailJoint.HostApplication.g.cs)

```csharp
public static class HostApplicationHostBuilderExtensions
{
    public static DovetailContextBuilder ConfigureHostApplication<TBuilder>(
        this DovetailContextBuilder container,
        HostApplicationAsyncJointDelegate<TBuilder> @delegate,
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
- `delegate` ([HostApplicationAsyncJointDelegate<TBuilder>](/Dovetail/v0.10.0/api/joinery.dovetail.hosting/hostapplicationasyncjointdelegate-1.md))
- `priority` (`int`) `optional`
- `category` (`DovetailCategory?`) `optional`
- `hostType` (`DovetailHostType`) `optional`
- `expression` (`string?`) `optional`
