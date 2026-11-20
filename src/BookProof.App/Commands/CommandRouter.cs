using Avalonia.Input;

namespace BookProof.App.Commands;

/// <summary>The emphasis every placed control of a command shares.</summary>
internal enum CommandTone
{
    Neutral, Accent, Success, Danger
}

/// <summary>A command's identity, catalog text, optional shortcut, emphasis and the icon geometry that represents it.</summary>
internal sealed record CommandDefinition( string Id, string Title, string Category, CommandShortcut? Shortcut = null, CommandTone Tone = CommandTone.Neutral, string? Icon = null );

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
        var command = modifiers.HasFlag( KeyModifiers.Control ) || modifiers.HasFlag( KeyModifiers.Meta );
        return command == Modifiers.HasFlag( ShortcutKeys.Command )
            && modifiers.HasFlag( KeyModifiers.Shift ) == Modifiers.HasFlag( ShortcutKeys.Shift )
            && modifiers.HasFlag( KeyModifiers.Alt ) == Modifiers.HasFlag( ShortcutKeys.Alt )
            && ( Modifiers != ShortcutKeys.None || modifiers == KeyModifiers.None );
    }

    public override string ToString() =>
        ( Modifiers.HasFlag( ShortcutKeys.Command ) ? UiText.ShortcutCommandPrefix : "" ) +
        ( Modifiers.HasFlag( ShortcutKeys.Alt ) ? UiText.ShortcutAltPrefix : "" ) +
        ( Modifiers.HasFlag( ShortcutKeys.Shift ) ? UiText.ShortcutShiftPrefix : "" ) +
        Key + ( Scope == ShortcutScope.Explorer ? UiText.ShortcutInBookSuffix : "" );
}

internal sealed class CommandRouter( Func<string?> unavailable )
{
    private const int MaximumResults = 60;

    private sealed record Binding( Func<string, Task> Execute, Func<string, string?>? Unavailable );

    private readonly Dictionary<string, Binding> _handlers = new( StringComparer.Ordinal );
    private readonly List<( string Prefix, Binding Binding )> _prefixes = [];

    internal bool IsExecuting { get; private set; }
    internal string? CurrentId { get; private set; }
    internal Task LastExecution { get; private set; } = Task.CompletedTask;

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
        var binding = new Binding( action, availability );
        foreach ( var id in ids )
        {
            if ( !_handlers.TryAdd( id, binding ) )
            {
                throw new InvalidOperationException( UiText.Format( UiText.DuplicateCommand, id ) );
            }
        }
    }

    internal void RegisterPrefix( string prefix, Func<string, Task> action, Func<string?>? availability = null ) =>
        _prefixes.Add( ( prefix, new( action, ForEveryId( availability ) ) ) );

    private static Func<string, string?>? ForEveryId( Func<string?>? availability ) => availability is null ? null : _ => availability();

    private Binding? Resolve( string id ) => _handlers.GetValueOrDefault( id ) ??
        _prefixes.FirstOrDefault( item => id.StartsWith( item.Prefix, StringComparison.Ordinal ) ).Binding;

    internal bool HasHandler( string id ) => Resolve( id ) is not null;

    /// <summary>
    /// Fails fast when two definitions share an ID or a scoped shortcut, when a catalog entry or a placed command control
    /// names an ID without a handler, and when a pending placement already has a handler or is no longer placed.
    /// </summary>
    internal void VerifyCatalog( IReadOnlyCollection<string> placements )
    {
        var definitions = StudioCommandCatalog.Definitions;
        var repeated = Repeated( definitions.Select( definition => definition.Id ) )
            .Concat( Repeated( definitions.Select( definition => definition.Shortcut ).OfType<CommandShortcut>() ) )
            .ToArray();
        if ( repeated.Length > 0 )
        {
            throw new InvalidOperationException( UiText.Format( UiText.CommandDefinitionsRepeatAnIdOrShortcut, string.Join( ", ", repeated ) ) );
        }

        var pending = StudioCommandCatalog.PendingPlacements;
        var missing = StudioCommandCatalog.Definitions
            .Select( definition => definition.Id )
            .Concat( placements.Except( pending ) )
            .Where( id => !HasHandler( id ) )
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

    /// <summary>Keys that occur more than once; shortcuts compare by key, modifiers and scope.</summary>
    private static IEnumerable<string> Repeated<TKey>( IEnumerable<TKey> keys ) where TKey : notnull => keys
        .GroupBy( key => key )
        .Where( group => group.Count() > 1 )
        .Select( group => $"{group.Key}" );

    internal string? Unavailable( string id ) => unavailable() ?? Resolve( id )?.Unavailable?.Invoke( id );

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
        if ( ( unavailable() ?? binding?.Unavailable?.Invoke( id ) ) is { } reason )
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
        static string Compact( string value ) => new( value.Where( char.IsLetterOrDigit ).ToArray() );
        return StudioCommandCatalog.Definitions
            .Concat( extra )
            .Where( definition => terms.All( term => ( definition.Title + " " + definition.Category + " " + definition.Id ).Contains( term, StringComparison.OrdinalIgnoreCase ) || Compact( definition.Title + definition.Id ).Contains( Compact( term ), StringComparison.OrdinalIgnoreCase ) ) )
            .OrderByDescending( definition => definition.Title.StartsWith( query, StringComparison.OrdinalIgnoreCase ) )
            .ThenBy( definition => definition.Category, StringComparer.Ordinal )
            .ThenBy( definition => definition.Title, StringComparer.Ordinal )
            .Take( MaximumResults )
            .Select( definition => new CommandMatch( definition.Id, definition.Title, definition.Category, definition.Shortcut?.ToString(), Unavailable( definition.Id ), definition.Icon ) )
            .ToArray();
    }

    internal static string? Shortcut( KeyEventArgs key, bool source = false )
    {
        var command = key.KeyModifiers.HasFlag( KeyModifiers.Control ) || key.KeyModifiers.HasFlag( KeyModifiers.Meta );
        if ( command && !key.KeyModifiers.HasFlag( KeyModifiers.Alt ) && !source )
        {
            if ( key.Key == Key.Y )
                return "redo";
            if ( key.Key == Key.Q && !OperatingSystem.IsMacOS() || key.Key == Key.P && key.KeyModifiers.HasFlag( KeyModifiers.Shift ) )
                return "command-search";
        }
        var scope = source ? ShortcutScope.Source : ShortcutScope.Workspace;
        return StudioCommandCatalog.Definitions.FirstOrDefault( definition =>
            definition.Shortcut is { } shortcut && shortcut.Scope == scope && shortcut.Matches( key ) )?.Id;
    }
}
