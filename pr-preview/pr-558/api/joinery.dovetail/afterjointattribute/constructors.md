# AfterJointAttribute Constructors

- Package: [Joinery.Dovetail](/Dovetail/pr-preview/pr-558/api/joinery.dovetail.md)
- Type: [AfterJointAttribute](/Dovetail/pr-preview/pr-558/api/joinery.dovetail/afterjointattribute.md)
- Kind: `Constructors`
- Members: `1`

An attribute that ensures the convention runs after the given [IDovetailJoint](/Dovetail/pr-preview/pr-558/api/joinery.dovetail/idovetailjoint.md)

<a id="constructor"></a>
<a id="constructor-type"></a>

## AfterJointAttribute(Type)

- Name: `Constructor(Type)`
- Source: [GitHub](https://github.com/RocketSurgeonsGuild/Dovetail/blob/Branch.pull-558-merge.Sha.bb4a5540de9a62c0b2783dd1ec9d5263de2fea89/src/Joinery.Dovetail/Attributes/AfterJointAttribute.cs#L15-L21)

An attribute that ensures the convention runs after the given [IDovetailJoint](/Dovetail/pr-preview/pr-558/api/joinery.dovetail/idovetailjoint.md)

```csharp
public sealed class AfterJointAttribute
{
    public AfterJointAttribute(
        Type type)
    {
        // ...
    }
}
```

## Parameters

- `type` (`Type`)
  The type.

## Exceptions

- `NotSupportedException` -- Type must inherit from [IDovetailJoint](/Dovetail/pr-preview/pr-558/api/joinery.dovetail/idovetailjoint.md)

## Remarks

The type to be used with the convention type
