using Avalonia.Input;

namespace BookProof.App.Commands;

internal sealed record CommandDefinition( string Id, string Title, string Category, CommandShortcut? Shortcut = null );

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

internal sealed class CommandRouter( Func<string, string?> unavailable )
{
    private const int MaximumResults = 60;

    private readonly Dictionary<string, Func<string, Task>> _handlers = new( StringComparer.Ordinal );
    private readonly List<( string Prefix, Func<string, Task> Handler )> _prefixes = [];

    internal bool IsExecuting { get; private set; }
    internal string? CurrentId { get; private set; }
    internal Task LastExecution { get; private set; } = Task.CompletedTask;

    internal void Register( string id, Action action ) => Register( [ id ], _ => action() );

    internal void Register( string id, Func<Task> action ) => Register( [ id ], _ => action() );

    internal void Register( string[] ids, Action<string> action ) => Register( ids, id =>
    {
        action( id );
        return Task.CompletedTask;
    } );

    internal void Register( string[] ids, Func<string, Task> action )
    {
        foreach ( var id in ids )
        {
            if ( !_handlers.TryAdd( id, action ) )
            {
                throw new InvalidOperationException( UiText.Format( UiText.DuplicateCommand, id ) );
            }
        }
    }

    internal void RegisterPrefix( string prefix, Func<string, Task> action ) => _prefixes.Add( ( prefix, action ) );

    internal bool HasHandler( string id ) => _handlers.ContainsKey( id ) || _prefixes.Any( item => id.StartsWith( item.Prefix, StringComparison.Ordinal ) );

    internal void VerifyCatalog()
    {
        var missing = StudioCommandCatalog.Definitions.Where( definition => !HasHandler( definition.Id ) ).Select( definition => definition.Id ).ToArray();
        if ( missing.Length > 0 )
        {
            throw new InvalidOperationException( UiText.Format( UiText.CommandsLackHandlers, string.Join( ", ", missing ) ) );
        }
    }

    internal string? Unavailable( string id ) => unavailable( id );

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
        if ( Unavailable( id ) is { } reason )
            return reason;
        var handler = _handlers.GetValueOrDefault( id ) ?? _prefixes.FirstOrDefault( item => id.StartsWith( item.Prefix, StringComparison.Ordinal ) ).Handler;
        if ( handler is null )
            return null;
        IsExecuting = true;
        CurrentId = id;
        try
        {
            await handler( id );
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
            .Select( definition => new CommandMatch( definition.Id, definition.Title, definition.Category, definition.Shortcut?.ToString(), Unavailable( definition.Id ) ) )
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
