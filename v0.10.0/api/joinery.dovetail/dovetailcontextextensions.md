# DovetailContextExtensions

- Kind: `class`
- Package: [Joinery.Dovetail](/Dovetail/v0.10.0/api/joinery.dovetail.md)
- Version: `0.10.0`
- Namespace: `Joinery.Dovetail`
- Target framework: `net10.0`
- Source: [GitHub](https://github.com/RocketSurgeonsGuild/Dovetail/blob/Branch.main.Sha.92953070e0391d9abae97d1e31e0a8b2f0b4065d/src/Joinery.Dovetail/DovetailContextExtensions.cs)

Base convention extensions

## Definition

```csharp
namespace Joinery.Dovetail;

public static class DovetailContextExtensions
{
    // ...
}
```

## Methods

- [AddIfMissing(IDovetailContext, T)](/Dovetail/v0.10.0/api/joinery.dovetail/dovetailcontextextensions/methods.md#addifmissing-idovetailcontext-t) : [IDovetailContext](/Dovetail/v0.10.0/api/joinery.dovetail/idovetailcontext.md) `extension` -- Set key to the value if the type is missing
- [AddIfMissing(IDovetailContext, Type, object)](/Dovetail/v0.10.0/api/joinery.dovetail/dovetailcontextextensions/methods.md#addifmissing-idovetailcontext-type-object) : [IDovetailContext](/Dovetail/v0.10.0/api/joinery.dovetail/idovetailcontext.md) `extension` -- Set key to the value if the key is missing
- [AddIfMissing(IDovetailContext, string, T)](/Dovetail/v0.10.0/api/joinery.dovetail/dovetailcontextextensions/methods.md#addifmissing-idovetailcontext-string-t) : [IDovetailContext](/Dovetail/v0.10.0/api/joinery.dovetail/idovetailcontext.md) `extension` -- Set key to the value if the key is missing
- [Get(IDovetailContext)](/Dovetail/v0.10.0/api/joinery.dovetail/dovetailcontextextensions/methods.md#get-idovetailcontext) : `T?` `extension` -- Get a value by type from the context
- [Get(IDovetailContext, string)](/Dovetail/v0.10.0/api/joinery.dovetail/dovetailcontextextensions/methods.md#get-idovetailcontext-string) : `T?` `extension` -- Get a value by key from the context
- [GetHostType(IDovetailContext)](/Dovetail/v0.10.0/api/joinery.dovetail/dovetailcontextextensions/methods.md#gethosttype-idovetailcontext) : [DovetailHostType](/Dovetail/v0.10.0/api/joinery.dovetail/dovetailhosttype.md) `extension` -- Get the host type the context is currently running under
- [GetOrAdd(IDovetailContext, Func<T>)](/Dovetail/v0.10.0/api/joinery.dovetail/dovetailcontextextensions/methods.md#getoradd-idovetailcontext-func-t) : `T` `extension` -- Get a value by key from the context
- [GetOrAdd(IDovetailContext, string, Func<T>)](/Dovetail/v0.10.0/api/joinery.dovetail/dovetailcontextextensions/methods.md#getoradd-idovetailcontext-string-func-t) : `T` `extension` -- Get a value by key from the context
- [IsUnitTestHost(IDovetailContext)](/Dovetail/v0.10.0/api/joinery.dovetail/dovetailcontextextensions/methods.md#isunittesthost-idovetailcontext) : `bool` `extension` -- Check if this is a test host (to allow conventions to behave differently during unit tests)
- [RegisterJoints(IDovetailContext, Action<DovetailExecutor>)](/Dovetail/v0.10.0/api/joinery.dovetail/dovetailcontextextensions/methods.md#registerjoints-idovetailcontext-action-dovetailexecutor) `extension` -- Register a set of conventions
- [RegisterJointsAsync(IDovetailContext, Action<DovetailExecutor>, CancellationToken)](/Dovetail/v0.10.0/api/joinery.dovetail/dovetailcontextextensions/methods.md#registerjointsasync-idovetailcontext-action-dovetailexecutor-cancellationtoken) : `ValueTask` `extension` -- Register a set of conventions
- [RegisterJointsWithContext(IDovetailContext, Action<DovetailExecutor>)](/Dovetail/v0.10.0/api/joinery.dovetail/dovetailcontextextensions/methods.md#registerjointswithcontext-idovetailcontext-action-dovetailexecutor) : [IDovetailContext](/Dovetail/v0.10.0/api/joinery.dovetail/idovetailcontext.md) `extension` -- Register a set of conventions
- [RegisterJointsWithContextAsync(IDovetailContext, Action<DovetailExecutor>, CancellationToken)](/Dovetail/v0.10.0/api/joinery.dovetail/dovetailcontextextensions/methods.md#registerjointswithcontextasync-idovetailcontext-action-dovetailexecutor-cancellationtoken) : `ValueTask<IDovetailContext>` `extension` -- Register a set of conventions
- [Require(IDovetailContext)](/Dovetail/v0.10.0/api/joinery.dovetail/dovetailcontextextensions/methods.md#require-idovetailcontext) : `T` `extension` -- Get a value by type from the context or throw
- [Require(IDovetailContext, string)](/Dovetail/v0.10.0/api/joinery.dovetail/dovetailcontextextensions/methods.md#require-idovetailcontext-string) : `T` `extension` -- Get a value by type from the context or throw
- [Set(IDovetailContext, T)](/Dovetail/v0.10.0/api/joinery.dovetail/dovetailcontextextensions/methods.md#set-idovetailcontext-t) : [IDovetailContext](/Dovetail/v0.10.0/api/joinery.dovetail/idovetailcontext.md) `extension` -- Get a value by type from the context
- [Set(IDovetailContext, Type, object)](/Dovetail/v0.10.0/api/joinery.dovetail/dovetailcontextextensions/methods.md#set-idovetailcontext-type-object) : [IDovetailContext](/Dovetail/v0.10.0/api/joinery.dovetail/idovetailcontext.md) `extension` -- Get a value by type from the context
- [Set(IDovetailContext, string, T)](/Dovetail/v0.10.0/api/joinery.dovetail/dovetailcontextextensions/methods.md#set-idovetailcontext-string-t) : [IDovetailContext](/Dovetail/v0.10.0/api/joinery.dovetail/idovetailcontext.md) `extension` -- Get a value by type from the context
