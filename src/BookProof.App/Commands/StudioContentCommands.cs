using Avalonia.Platform.Storage;

namespace Vipl.BookProof.App.Commands;

/// <summary>Localized command metadata contributed by a module to the product catalog.</summary>
internal interface IStudioCommandModule
{
    IEnumerable<CommandDefinition> Definitions { get; }

    IEnumerable<( StudioCommandSurface Surface, string Id )> Placements { get; }
}

/// <summary>Places in the studio that can display a feature module's command.</summary>
internal enum StudioCommandSurface
{
    ReadingDictionaries, ProofingDictionaries, DesignText
}

/// <summary>The XHTML sources a content handler supports.</summary>
[ Flags ]
internal enum ContentCommandScope
{
    ReadOnly = 1,
    Writable = 2,
    All = ReadOnly | Writable
}

/// <summary>A workspace service that acts on the content selection captured at invocation.</summary>
internal interface IStudioContentCommand
{
    string Id { get; }

    ContentCommandScope Scope { get; }

    Task ExecuteAsync( ContentCommandInvocation invocation );
}

/// <summary>Resolves one semantic command to at most one handler for each XHTML capability.</summary>
internal sealed class StudioContentCommandRegistry
{
    private readonly Dictionary<( string Id, ContentCommandScope Scope ), IStudioContentCommand> _bindings = [];

    internal StudioContentCommandRegistry( IEnumerable<IStudioContentCommand> handlers, IReadOnlyList<CommandDefinition> definitions )
    {
        var knownIds = definitions.Select( definition => definition.Id ).ToHashSet( StringComparer.Ordinal );
        Handlers = [ .. handlers ];
        foreach ( var handler in Handlers )
        {
            if ( string.IsNullOrWhiteSpace( handler.Id ) )
            {
                throw new InvalidOperationException( UiText.ContentCommandIdRequired );
            }
            if ( handler.Scope is not ( ContentCommandScope.ReadOnly or ContentCommandScope.Writable or ContentCommandScope.All ) )
            {
                throw new InvalidOperationException( UiText.Format( UiText.ContentCommandScopeInvalid, handler.Id ) );
            }
            if ( !knownIds.Contains( handler.Id ) )
            {
                throw new InvalidOperationException( UiText.Format( UiText.ContentCommandDefinitionRequired, handler.Id ) );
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

    internal ImmutableArray<IStudioContentCommand> Handlers { get; }

    internal ImmutableArray<string> Ids { get; }

    internal IStudioContentCommand? Resolve( string id, ContentCommandScope scope ) => _bindings.GetValueOrDefault( ( id, scope ) );

    private void VerifyRequiredScope( CommandDefinition definition, ContentCommandScope scope )
    {
        if ( scope is not ( ContentCommandScope.ReadOnly or ContentCommandScope.Writable or ContentCommandScope.All ) )
        {
            throw new InvalidOperationException( UiText.Format( UiText.ContentCommandScopeInvalid, definition.Id ) );
        }
        var readable = Resolve( definition.Id, ContentCommandScope.ReadOnly );
        var writable = Resolve( definition.Id, ContentCommandScope.Writable );
        if ( definition.MissingHandlerReason is not null && readable is null && writable is null )
            return;
        if ( scope.HasFlag( ContentCommandScope.ReadOnly ) && readable is null ||
             scope.HasFlag( ContentCommandScope.Writable ) && writable is null )
        {
            throw new InvalidOperationException( UiText.Format( UiText.ContentCommandRequiredHandlerMissing, definition.Id ) );
        }
    }

    private void Register( IStudioContentCommand handler, ContentCommandScope scope )
    {
        if ( handler.Scope.HasFlag( scope ) && !_bindings.TryAdd( ( handler.Id, scope ), handler ) )
        {
            throw new InvalidOperationException( UiText.Format( UiText.DuplicateCommand, handler.Id ) );
        }
    }
}

/// <summary>The source snapshot and dialog lifetime the shell hands to a content command.</summary>
internal sealed record ContentCommandInvocation( Window Owner, string Source, int Anchor, int Active, LatestOperation.Ticket Work,
    Func<bool> SourceIsCurrent, Func<IStorageProvider> GetStorageProvider, Action<string> PublishStatus );
