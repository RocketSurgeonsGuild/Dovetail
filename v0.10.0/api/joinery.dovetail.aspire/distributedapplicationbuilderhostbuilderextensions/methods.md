# DistributedApplicationBuilderHostBuilderExtensions Methods

- Package: [Joinery.Dovetail.Aspire](/Dovetail/v0.10.0/api/joinery.dovetail.aspire.md)
- Type: [DistributedApplicationBuilderHostBuilderExtensions](/Dovetail/v0.10.0/api/joinery.dovetail.aspire/distributedapplicationbuilderhostbuilderextensions.md)
- Kind: `Methods`
- Members: `2`

Builder-method extensions for applying DistributedApplicationBuilder parts to a `Dovetail.DovetailContextBuilder`.

<a id="configuredistributedapplicationbuilder"></a>
<a id="configuredistributedapplicationbuilder-dovetailcontextbuilder-distributedapplicationbuilderjointdelegate-int-dovetailcategory-dovetailhosttype-string"></a>

## ConfigureDistributedApplicationBuilder(DovetailContextBuilder, DistributedApplicationBuilderJointDelegate, int, DovetailCategory?, DovetailHostType, string?)

- Name: `ConfigureDistributedApplicationBuilder(DovetailContextBuilder, DistributedApplicationBuilderJointDelegate, int, DovetailCategory?, DovetailHostType, string?)`
- Modifiers: `extension`
- Returns: `DovetailContextBuilder`
- Source: [GitHub](https://github.com/RocketSurgeonsGuild/Dovetail/blob/Branch.main.Sha.92953070e0391d9abae97d1e31e0a8b2f0b4065d/src/Joinery.Dovetail.Aspire/obj/Release/net10.0/DovetailJoint.DistributedApplicationBuilder.g.cs)

```csharp
public static class DistributedApplicationBuilderHostBuilderExtensions
{
    public static DovetailContextBuilder ConfigureDistributedApplicationBuilder(
        this DovetailContextBuilder container,
        DistributedApplicationBuilderJointDelegate @delegate,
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
- `delegate` ([DistributedApplicationBuilderJointDelegate](/Dovetail/v0.10.0/api/joinery.dovetail.aspire/distributedapplicationbuilderjointdelegate.md))
- `priority` (`int`) `optional`
- `category` (`DovetailCategory?`) `optional`
- `hostType` (`DovetailHostType`) `optional`
- `expression` (`string?`) `optional`

<a id="configuredistributedapplicationbuilder-dovetailcontextbuilder-distributedapplicationbuilderasyncjointdelegate-int-dovetailcategory-dovetailhosttype-string"></a>

## ConfigureDistributedApplicationBuilder(DovetailContextBuilder, DistributedApplicationBuilderAsyncJointDelegate, int, DovetailCategory?, DovetailHostType, string?)

- Name: `ConfigureDistributedApplicationBuilder(DovetailContextBuilder, DistributedApplicationBuilderAsyncJointDelegate, int, DovetailCategory?, DovetailHostType, string?)`
- Modifiers: `extension`
- Returns: `DovetailContextBuilder`
- Source: [GitHub](https://github.com/RocketSurgeonsGuild/Dovetail/blob/Branch.main.Sha.92953070e0391d9abae97d1e31e0a8b2f0b4065d/src/Joinery.Dovetail.Aspire/obj/Release/net10.0/DovetailJoint.DistributedApplicationBuilder.g.cs)

```csharp
public static class DistributedApplicationBuilderHostBuilderExtensions
{
    public static DovetailContextBuilder ConfigureDistributedApplicationBuilder(
        this DovetailContextBuilder container,
        DistributedApplicationBuilderAsyncJointDelegate @delegate,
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
- `delegate` ([DistributedApplicationBuilderAsyncJointDelegate](/Dovetail/v0.10.0/api/joinery.dovetail.aspire/distributedapplicationbuilderasyncjointdelegate.md))
- `priority` (`int`) `optional`
- `category` (`DovetailCategory?`) `optional`
- `hostType` (`DovetailHostType`) `optional`
- `expression` (`string?`) `optional`
