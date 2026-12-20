using System.Collections.Immutable;
using System.Resources;
using Microsoft.Extensions.DependencyInjection;

namespace Vipl.BookProof.Modules;

public readonly record struct ModuleId( string Value );

public readonly record struct ModuleCapability( string Value );

/// <summary>Describes a module independently of the platform's host or packaging mode.</summary>
public sealed record ModuleDescriptor( ModuleId Id, ImmutableArray<ModuleId> Required = default,
    ImmutableArray<ModuleId> Optional = default, ImmutableArray<ModuleCapability> Capabilities = default );

/// <summary>A module contributes services to one workspace before its container is built.</summary>
public interface IBookProofModule
{
    ModuleDescriptor Descriptor { get; }

    void Register( IServiceCollection services );
}

/// <summary>
/// A module that owns interface text exposes its catalog. The host resolves an entry that a command table or a
/// placement in another module names by key, so the text stays with the feature that owns it. Entry names are
/// unique across the catalogs of one composition.
/// </summary>
public interface ILocalizedModule
{
    ResourceManager Texts { get; }
}

/// <summary>An optional DI-owned service that starts after composition and is disposed with its workspace.</summary>
public interface IModuleStartup : IDisposable
{
    void Start();
}

/// <summary>Commands whose availability follows the active editor, independently of changes to the book.</summary>
public interface IEditorCommandSource
{
    IEnumerable<string> EditorContextCommands { get; }
}
