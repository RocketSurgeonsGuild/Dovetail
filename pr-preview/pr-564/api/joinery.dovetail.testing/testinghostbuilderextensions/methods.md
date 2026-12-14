# TestingHostBuilderExtensions Methods

- Package: [Joinery.Dovetail.Testing](/Dovetail/pr-preview/pr-564/api/joinery.dovetail.testing.md)
- Type: [TestingHostBuilderExtensions](/Dovetail/pr-preview/pr-564/api/joinery.dovetail.testing/testinghostbuilderextensions.md)
- Kind: `Methods`
- Members: `2`

Builder-method extensions for applying Testing parts to a `Dovetail.DovetailContextBuilder`.

<a id="configuretesting"></a>
<a id="configuretesting-dovetailcontextbuilder-testingjointdelegate-int-dovetailcategory-dovetailhosttype-string"></a>

## ConfigureTesting(DovetailContextBuilder, TestingJointDelegate, int, DovetailCategory?, DovetailHostType, string?)

- Name: `ConfigureTesting(DovetailContextBuilder, TestingJointDelegate, int, DovetailCategory?, DovetailHostType, string?)`
- Modifiers: `extension`
- Returns: `DovetailContextBuilder`
- Source: [GitHub](https://github.com/RocketSurgeonsGuild/Dovetail/blob/Branch.pull-564-merge.Sha.4cfaa5ae2bc885642262ab73a3c3bf6eb60ebefd/src/Joinery.Dovetail.Testing/obj/Release/net10.0/DovetailJoint.Testing.g.cs)

```csharp
public static class TestingHostBuilderExtensions
{
    public static DovetailContextBuilder ConfigureTesting(
        this DovetailContextBuilder container,
        TestingJointDelegate @delegate,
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
- `delegate` ([TestingJointDelegate](/Dovetail/pr-preview/pr-564/api/joinery.dovetail.testing/testingjointdelegate.md))
- `priority` (`int`) `optional`
- `category` (`DovetailCategory?`) `optional`
- `hostType` (`DovetailHostType`) `optional`
- `expression` (`string?`) `optional`

<a id="configuretesting-dovetailcontextbuilder-testingasyncjointdelegate-int-dovetailcategory-dovetailhosttype-string"></a>

## ConfigureTesting(DovetailContextBuilder, TestingAsyncJointDelegate, int, DovetailCategory?, DovetailHostType, string?)

- Name: `ConfigureTesting(DovetailContextBuilder, TestingAsyncJointDelegate, int, DovetailCategory?, DovetailHostType, string?)`
- Modifiers: `extension`
- Returns: `DovetailContextBuilder`
- Source: [GitHub](https://github.com/RocketSurgeonsGuild/Dovetail/blob/Branch.pull-564-merge.Sha.4cfaa5ae2bc885642262ab73a3c3bf6eb60ebefd/src/Joinery.Dovetail.Testing/obj/Release/net10.0/DovetailJoint.Testing.g.cs)

```csharp
public static class TestingHostBuilderExtensions
{
    public static DovetailContextBuilder ConfigureTesting(
        this DovetailContextBuilder container,
        TestingAsyncJointDelegate @delegate,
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
- `delegate` ([TestingAsyncJointDelegate](/Dovetail/pr-preview/pr-564/api/joinery.dovetail.testing/testingasyncjointdelegate.md))
- `priority` (`int`) `optional`
- `category` (`DovetailCategory?`) `optional`
- `hostType` (`DovetailHostType`) `optional`
- `expression` (`string?`) `optional`
