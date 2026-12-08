---
name: csharp-coding-style
description: Apply the user's C# formatting and modern .NET conventions when writing, reviewing, or refactoring C# or configuring its toolchain. Covers C# 15, exact spacing and braces, nullable analysis, warnings as errors, async/await, dependency injection, and configuration.
---

# C# coding style

Apply the general coding style where available. Read `.editorconfig`, `global.json`, and shared build properties before editing. Use C# 15 and earlier language features where they make the code clearer and the pinned compiler supports them. Preserve the repository's target frameworks.

## Formatting

- Use Allman braces for declarations and multiline blocks. Give control-flow bodies braces except a single simple `return`, `break`, or `continue`. Keep `else if` chains flat.
- Put a space inside nonempty `()` and `[]` pairs. Keep empty pairs compact, including `new()`, `[]`, and empty parameter lists. Attach an indexer's opening bracket to the preceding expression.
- Space binary and assignment operators, both separators in `condition ? whenTrue : whenFalse`, and `=>` arrows. Keep `.`, `?.`, pointer `->`, and alias `::` attached. Attach unary `!` and postfix null-forgiving `!` to their operand. Format other colons by their C# role, as in `name: value` and `class Document : BaseDocument`.
- Keep automatic properties on one line. Put custom accessors on separate lines. Keep short collection initializers inline and use a target-typed collection expression when the type is clear. Break a long LINQ chain into one operation per line with one continuation indent.
- Leave blank lines between logical phases and nontrivial members. Use descriptive local names and conventional .NET casing.

```csharp
namespace Example;

public sealed class ReadingQueue
{
    public List<int> Positions { get; } = [ 0 ];

    public int SelectPosition( bool preferLast )
    {
        if ( Positions.Count == 0 )
            return 0;

        return preferLast ? Positions[ Positions.Count - 1 ] : Positions[ 0 ];
    }

    public static bool HasPositions( IReadOnlyList<int>? positions ) =>
        positions is not null && positions.Count > 0;
}
```

## Language and runtime

- Enable nullable analysis and treat warnings as errors centrally in `Directory.Build.props`, including repository-owned tests and tools. Fix warnings at their cause. Use `is null` and `is not null` when the intended check is nullness, after checking overloaded equality or dynamic behavior at existing call sites.
- Use collection expressions, property patterns, switch expressions, records, primary constructors, file-scoped namespaces, and `using` declarations where they make ownership or intent clearer. Use `field` for an ordinary property's backing storage when an accessor needs logic. Preserve framework property storage where its behavior is part of the contract.
- Use target-typed `new()` wherever the declaration, parameter, return type or collection element states the created type; name the type only where nothing states it.
- Put local functions after the last statement of the enclosing method, behind an explicit `return` or `continue`. Before moving one below its use, check for a variable assigned between the old and the new position.
- Use interpolated strings for readable text with values. Keep translatable templates in resources and preserve required culture, format specifiers, and protocol representations.
- Use `async` and `await` for real asynchronous work. Await I/O and forward `CancellationToken` to APIs that support it. Avoid `.Result`, `.Wait()`, and `async void` outside event handlers. Keep shared mutable objects on their owning thread or take a snapshot before background work.
- Use .NET configuration and typed options for adjustable application defaults. Use `.resx` for translatable text and named constants for fixed contracts.
- Register services with `Microsoft.Extensions.DependencyInjection` at startup, bind and validate options there, and inject dependencies through constructors or primary constructors. Validate the provider on build and validate scopes. Choose singleton, scoped or transient by the state each service owns, and use a scope for one workspace or window instead of static fields.
- Depend on narrow interfaces at external effects such as dialogs, pickers, file writers and clocks. Register test doubles in place of production implementations instead of adding override delegates. Use `IEnumerable<T>` or keyed services for a family of handlers that share one contract.
- Keep enforceable conventions in the shared `.editorconfig` for Rider and Visual Studio. Use the repository formatter or style check for rules that the IDE cannot express exactly. Follow the repository's established verification cadence.
