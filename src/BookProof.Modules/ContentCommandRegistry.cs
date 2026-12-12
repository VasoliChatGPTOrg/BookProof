using System.Collections.Immutable;
using Vipl.BookProof.Modules.Localization;

namespace Vipl.BookProof.Modules;

/// <summary>The XHTML sources a content handler supports.</summary>
[ Flags ]
public enum ContentCommandScope
{
    ReadOnly = 1,
    Writable = 2,
    All = ReadOnly | Writable
}

/// <summary>A provider of one or both source capabilities for a catalog command.</summary>
public interface IContentCommandHandler
{
    string Id { get; }

    ContentCommandScope Scope { get; }
}

/// <summary>Resolves one semantic command to at most one handler for each XHTML capability.</summary>
public sealed class ContentCommandRegistry<THandler> where THandler : class, IContentCommandHandler
{
    private readonly Dictionary<( string Id, ContentCommandScope Scope ), THandler> _bindings = [];

    public ContentCommandRegistry( IEnumerable<THandler> handlers, IReadOnlyList<ICommandDeclaration> definitions )
    {
        var knownIds = definitions.Select( definition => CommandCatalog.RequireId( definition.Id ) ).ToHashSet( StringComparer.Ordinal );
        Handlers = [ .. handlers ];
        foreach ( var handler in Handlers )
        {
            if ( string.IsNullOrWhiteSpace( handler.Id ) )
            {
                throw new InvalidOperationException( ModuleText.ContentCommandIdRequired );
            }
            if ( handler.Scope is not ( ContentCommandScope.ReadOnly or ContentCommandScope.Writable or ContentCommandScope.All ) )
            {
                throw ModuleText.Invalid( ModuleText.ContentCommandScopeInvalid, handler.Id );
            }
            if ( !knownIds.Contains( handler.Id ) )
            {
                throw ModuleText.Invalid( ModuleText.ContentCommandDefinitionRequired, handler.Id );
            }
            Register( handler, ContentCommandScope.ReadOnly );
            Register( handler, ContentCommandScope.Writable );
        }
        Ids = [ .. _bindings.Keys.Select( key => key.Id ).Distinct( StringComparer.Ordinal ) ];
        foreach ( var definition in definitions )
        {
            if ( definition.RequiredContentScope is { } scope )
            {
                VerifyRequiredScope( definition, scope );
            }
        }
    }

    public ImmutableArray<THandler> Handlers { get; }

    public ImmutableArray<string> Ids { get; }

    public THandler? Resolve( string id, ContentCommandScope scope ) => _bindings.GetValueOrDefault( ( id, scope ) );

    private void VerifyRequiredScope( ICommandDeclaration definition, ContentCommandScope scope )
    {
        if ( scope is not ( ContentCommandScope.ReadOnly or ContentCommandScope.Writable or ContentCommandScope.All ) )
        {
            throw ModuleText.Invalid( ModuleText.ContentCommandScopeInvalid, definition.Id );
        }
        var readable = Resolve( definition.Id, ContentCommandScope.ReadOnly );
        var writable = Resolve( definition.Id, ContentCommandScope.Writable );
        if ( definition.MissingHandlerReason is not null && readable is null && writable is null )
            return;
        if ( scope.HasFlag( ContentCommandScope.ReadOnly ) && readable is null ||
             scope.HasFlag( ContentCommandScope.Writable ) && writable is null )
        {
            throw ModuleText.Invalid( ModuleText.ContentCommandRequiredHandlerMissing, definition.Id );
        }
    }

    private void Register( THandler handler, ContentCommandScope scope )
    {
        if ( handler.Scope.HasFlag( scope ) && !_bindings.TryAdd( ( handler.Id, scope ), handler ) )
        {
            throw ModuleText.Invalid( ModuleText.DuplicateCommand, handler.Id );
        }
    }
}
