using Avalonia.Input;

namespace Vipl.BookProof.App.Commands;

/// <summary>The emphasis every placed control of a command shares.</summary>
internal enum CommandTone
{
    Neutral, Accent, Success, Danger
}

/// <summary>
/// A command's identity, presentation and optional shortcut. A localized missing-handler reason allows the command
/// to be declared by an edition even when the appropriate feature module is absent. A content feature may also
/// declare the source capabilities its handlers must cover.
/// </summary>
internal sealed record CommandDefinition( string Id, string Title, string Category, CommandShortcut? Shortcut = null,
    CommandTone Tone = CommandTone.Neutral, string? Icon = null, string? MissingHandlerReason = null, ContentCommandScope? RequiredContentScope = null );

internal enum ShortcutScope
{
    Workspace, Source, Explorer
}

[ Flags ]
internal enum ShortcutKeys
{
    None = 0,
    Command = 1,
    Shift = 2,
    Alt = 4
}

internal sealed record CommandShortcut( Key Key, ShortcutKeys Modifiers = ShortcutKeys.None, ShortcutScope Scope = ShortcutScope.Workspace )
{
    internal bool Matches( KeyEventArgs key )
    {
        if ( key.Key != Key )
            return false;
        var modifiers = key.KeyModifiers;
        var command = ShortcutConvention.Current.IsCommand( modifiers );
        return command == Modifiers.HasFlag( ShortcutKeys.Command )
            && modifiers.HasFlag( KeyModifiers.Shift ) == Modifiers.HasFlag( ShortcutKeys.Shift )
            && modifiers.HasFlag( KeyModifiers.Alt ) == Modifiers.HasFlag( ShortcutKeys.Alt )
            && ( Modifiers != ShortcutKeys.None || modifiers == KeyModifiers.None );
    }

    public override string ToString() => ShortcutConvention.Current.Describe( Key, Modifiers ) + ( Scope == ShortcutScope.Explorer ? UiText.ShortcutInBookSuffix : "" );
}

internal sealed class CommandRouter
{
    private const int MaximumResults = 60;

    private sealed record Binding( Func<string, Task> Execute, Func<string, string?>? Unavailable );

    private readonly Func<string?> _unavailable;
    private readonly Func<IReadOnlyList<CommandDefinition>> _definitions;
    private readonly HashSet<string> _catalogIds;
    private readonly HashSet<string> _optional;
    private readonly Dictionary<string, Binding> _handlers = new( StringComparer.Ordinal );
    private readonly List<( string Prefix, Binding Binding )> _prefixes = [];

    internal bool IsExecuting { get; private set; }
    internal string? CurrentId { get; private set; }
    internal Task LastExecution { get; private set; } = Task.CompletedTask;

    internal CommandRouter( Func<string?> unavailable, Func<IReadOnlyList<CommandDefinition>>? definitions = null )
    {
        _unavailable = unavailable;
        _definitions = definitions ?? ( () => StudioCommandCatalog.Definitions );
        var catalog = _definitions();
        _catalogIds = catalog.Select( definition => definition.Id ).ToHashSet( StringComparer.Ordinal );
        _optional = catalog.Where( definition => definition.MissingHandlerReason is not null )
            .Select( definition => definition.Id )
            .ToHashSet( StringComparer.Ordinal );
    }

    internal void Register( string id, Action action, Func<string?>? availability = null ) =>
        Register( [ id ], _ => action(), ForEveryId( availability ) );

    internal void Register( string id, Func<Task> action, Func<string?>? availability = null ) =>
        Register( [ id ], _ => action(), ForEveryId( availability ) );

    internal void Register( string[] ids, Action<string> action, Func<string, string?>? availability = null ) => Register( ids, id =>
    {
        action( id );
        return Task.CompletedTask;
    }, availability );

    internal void Register( string[] ids, Func<string, Task> action, Func<string, string?>? availability = null )
    {
        var seen = new HashSet<string>( StringComparer.Ordinal );
        foreach ( var id in ids )
        {
            if ( _handlers.ContainsKey( id ) || !seen.Add( id ) )
            {
                throw new InvalidOperationException( UiText.Format( UiText.DuplicateCommand, id ) );
            }
        }

        var binding = new Binding( action, availability );
        foreach ( var id in ids )
        {
            _handlers.Add( id, binding );
        }
    }

    internal void RegisterPrefix( string prefix, Func<string, Task> action, Func<string?>? availability = null ) =>
        _prefixes.Add( ( prefix, new( action, ForEveryId( availability ) ) ) );

    private static Func<string, string?>? ForEveryId( Func<string?>? availability ) => availability is null ? null : _ => availability();

    private Binding? Resolve( string id ) => _handlers.GetValueOrDefault( id ) ??
        ( _catalogIds.Contains( id ) ? null : _prefixes.FirstOrDefault( item => id.StartsWith( item.Prefix, StringComparison.Ordinal ) ).Binding );

    internal bool HasHandler( string id ) => Resolve( id ) is not null;

    /// <summary>
    /// Fails fast when two definitions share an ID or a scoped shortcut, when a catalog entry lacks a handler registered
    /// under its own ID or a placed command control names an ID without a handler. An explicitly optional command may
    /// be present without its handler. Verification also fails when a pending placement already
    /// has a handler or is no longer placed.
    /// </summary>
    internal void VerifyCatalog( IReadOnlyCollection<string> placements )
    {
        var definitions = _definitions();
        VerifyDefinitions( definitions );

        // A catalog command needs a handler registered under its own identifier: a prefix binding would also answer for a
        // misspelled or removed identifier (TD-79, proposed in #527). Placements may name run-time prefix identifiers.
        var pending = StudioCommandCatalog.PendingPlacements;
        var missing = definitions
            .Select( definition => definition.Id )
            .Where( id => !_optional.Contains( id ) && !_handlers.ContainsKey( id ) )
            .Concat( placements.Except( pending ).Where( id => !_optional.Contains( id ) && !HasHandler( id ) ) )
            .Distinct( StringComparer.Ordinal )
            .ToArray();
        if ( missing.Length > 0 )
        {
            throw new InvalidOperationException( UiText.Format( UiText.CommandsLackHandlers, string.Join( ", ", missing ) ) );
        }

        var stale = pending.Where( id => HasHandler( id ) || !placements.Contains( id ) ).ToArray();
        if ( stale.Length > 0 )
        {
            throw new InvalidOperationException( UiText.Format( UiText.PendingCommandPlacementsAreStale, string.Join( ", ", stale ) ) );
        }
    }

    /// <summary>Rejects ambiguous identities and shortcuts before looking up any command presentation or handler.</summary>
    internal static void VerifyDefinitions( IReadOnlyList<CommandDefinition> definitions )
    {
        var repeated = Repeated( definitions.Select( definition => definition.Id ) )
            .Concat( Repeated( definitions.Select( definition => definition.Shortcut ).OfType<CommandShortcut>() ) )
            .ToArray();
        if ( repeated.Length > 0 )
        {
            throw new InvalidOperationException( UiText.Format( UiText.CommandDefinitionsRepeatAnIdOrShortcut, string.Join( ", ", repeated ) ) );
        }
    }

    /// <summary>Keys that occur more than once; shortcuts compare by key, modifiers and scope.</summary>
    private static IEnumerable<string> Repeated<TKey>( IEnumerable<TKey> keys ) where TKey : notnull => keys
        .GroupBy( key => key )
        .Where( group => group.Count() > 1 )
        .Select( group => $"{group.Key}" );

    internal string? Unavailable( string id ) => Unavailable( id, Resolve( id ) );

    private string? Unavailable( string id, Binding? binding )
    {
        if ( _unavailable() is { } reason )
            return reason;
        if ( binding is not null )
            return binding.Unavailable?.Invoke( id );
        return _optional.Contains( id ) ? _definitions().First( definition => definition.Id == id ).MissingHandlerReason : null;
    }

    internal Task<string?> ExecuteAsync( string id )
    {
        if ( IsExecuting )
            return Task.FromResult<string?>( null );
        var task = RunAsync( id );
        LastExecution = task;
        return task;
    }

    private async Task<string?> RunAsync( string id )
    {
        var binding = Resolve( id );
        if ( Unavailable( id, binding ) is { } reason )
            return reason;
        if ( binding is null )
            return null;
        IsExecuting = true;
        CurrentId = id;
        try
        {
            await binding.Execute( id );
            return null;
        }
        finally
        {
            IsExecuting = false;
            CurrentId = null;
        }
    }

    internal IReadOnlyList<CommandMatch> Search( string query, IEnumerable<CommandDefinition> extra )
    {
        var terms = query.Split( ' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries );
        return _definitions()
            .Concat( extra )
            .Where( definition => terms.All( term => ( definition.Title + " " + definition.Category + " " + definition.Id ).Contains( term, StringComparison.OrdinalIgnoreCase ) || Compact( definition.Title + definition.Id ).Contains( Compact( term ), StringComparison.OrdinalIgnoreCase ) ) )
            .OrderByDescending( definition => definition.Title.StartsWith( query, StringComparison.OrdinalIgnoreCase ) )
            .ThenBy( definition => definition.Category, StringComparer.Ordinal )
            .ThenBy( definition => definition.Title, StringComparer.Ordinal )
            .Take( MaximumResults )
            .Select( definition => new CommandMatch( definition.Id, definition.Title, definition.Category, definition.Shortcut?.ToString(), Unavailable( definition.Id ), definition.Icon ) )
            .ToArray();
        static string Compact( string value ) => new( value.Where( char.IsLetterOrDigit ).ToArray() );
    }

    internal static string? Shortcut( KeyEventArgs key, bool source = false )
    {
        var command = ShortcutConvention.Current.IsCommand( key.KeyModifiers );
        if ( command && !key.KeyModifiers.HasFlag( KeyModifiers.Alt ) && !source )
        {
            switch ( key )
            {
                case { Key: Key.Y }:
                    return "redo";
                case { Key: Key.K } when key.KeyModifiers == ShortcutConvention.Current.CommandKey:
                case { Key: Key.Q } when !ShortcutConvention.Current.MacOS:
                case { Key: Key.P } when key.KeyModifiers.HasFlag( KeyModifiers.Shift ):
                    return "command-search";
            }
        }
        var scope = source ? ShortcutScope.Source : ShortcutScope.Workspace;
        return StudioCommandCatalog.Definitions.FirstOrDefault( definition =>
            definition.Shortcut is { } shortcut && shortcut.Scope == scope && shortcut.Matches( key ) )?.Id;
    }
}
