# DistributedApplicationHostBuilderExtensions Methods

- Package: [Joinery.Dovetail.Aspire](/Dovetail/pr-preview/pr-588/api/joinery.dovetail.aspire.md)
- Type: [DistributedApplicationHostBuilderExtensions](/Dovetail/pr-preview/pr-588/api/joinery.dovetail.aspire/distributedapplicationhostbuilderextensions.md)
- Kind: `Methods`
- Members: `2`

Builder-method extensions for applying DistributedApplication parts to a `Dovetail.DovetailContextBuilder`.

<a id="configuredistributedapplication"></a>
<a id="configuredistributedapplication-dovetailcontextbuilder-distributedapplicationjointdelegate-int-dovetailcategory-dovetailhosttype-string"></a>

## ConfigureDistributedApplication(DovetailContextBuilder, DistributedApplicationJointDelegate, int, DovetailCategory?, DovetailHostType, string?)

- Name: `ConfigureDistributedApplication(DovetailContextBuilder, DistributedApplicationJointDelegate, int, DovetailCategory?, DovetailHostType, string?)`
- Modifiers: `extension`
- Returns: `DovetailContextBuilder`
- Source: [GitHub](https://github.com/RocketSurgeonsGuild/Dovetail/blob/Branch.pull-588-merge.Sha.68c9a165a7eb1d72bbb98e7cf83f4e57761826e1/src/Joinery.Dovetail.Aspire/obj/Release/net10.0/DovetailJoint.DistributedApplication.g.cs)

```csharp
public static class DistributedApplicationHostBuilderExtensions
{
    public static DovetailContextBuilder ConfigureDistributedApplication(
        this DovetailContextBuilder container,
        DistributedApplicationJointDelegate @delegate,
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
- `delegate` ([DistributedApplicationJointDelegate](/Dovetail/pr-preview/pr-588/api/joinery.dovetail.aspire/distributedapplicationjointdelegate.md))
- `priority` (`int`) `optional`
- `category` (`DovetailCategory?`) `optional`
- `hostType` (`DovetailHostType`) `optional`
- `expression` (`string?`) `optional`

<a id="configuredistributedapplication-dovetailcontextbuilder-distributedapplicationasyncjointdelegate-int-dovetailcategory-dovetailhosttype-string"></a>

## ConfigureDistributedApplication(DovetailContextBuilder, DistributedApplicationAsyncJointDelegate, int, DovetailCategory?, DovetailHostType, string?)

- Name: `ConfigureDistributedApplication(DovetailContextBuilder, DistributedApplicationAsyncJointDelegate, int, DovetailCategory?, DovetailHostType, string?)`
- Modifiers: `extension`
- Returns: `DovetailContextBuilder`
- Source: [GitHub](https://github.com/RocketSurgeonsGuild/Dovetail/blob/Branch.pull-588-merge.Sha.68c9a165a7eb1d72bbb98e7cf83f4e57761826e1/src/Joinery.Dovetail.Aspire/obj/Release/net10.0/DovetailJoint.DistributedApplication.g.cs)

```csharp
public static class DistributedApplicationHostBuilderExtensions
{
    public static DovetailContextBuilder ConfigureDistributedApplication(
        this DovetailContextBuilder container,
        DistributedApplicationAsyncJointDelegate @delegate,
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
- `delegate` ([DistributedApplicationAsyncJointDelegate](/Dovetail/pr-preview/pr-588/api/joinery.dovetail.aspire/distributedapplicationasyncjointdelegate.md))
- `priority` (`int`) `optional`
- `category` (`DovetailCategory?`) `optional`
- `hostType` (`DovetailHostType`) `optional`
- `expression` (`string?`) `optional`
