using Avalonia.Input;

namespace BookProof.App.Commands;

internal sealed record CommandDefinition( string Id, string Title, string Category, string? Shortcut = null );

internal sealed class CommandRouter( Func<string, string?> unavailable )
{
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
        return StudioCommandCatalog.Definitions.Concat( extra )
            .Where( definition => terms.All( term => ( definition.Title + " " + definition.Category + " " + definition.Id ).Contains( term, StringComparison.OrdinalIgnoreCase ) || Compact( definition.Title + definition.Id ).Contains( Compact( term ), StringComparison.OrdinalIgnoreCase ) ) )
            .OrderByDescending( definition => definition.Title.StartsWith( query, StringComparison.OrdinalIgnoreCase ) ).ThenBy( definition => definition.Category, StringComparer.Ordinal ).ThenBy( definition => definition.Title, StringComparer.Ordinal )
            .Take( 60 ).Select( definition => new CommandMatch( definition.Id, definition.Title, definition.Category, definition.Shortcut, Unavailable( definition.Id ) ) ).ToArray();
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
        foreach ( var definition in StudioCommandCatalog.Definitions.Where( definition => definition.Shortcut is not null && definition.Id.StartsWith( "source-", StringComparison.Ordinal ) == source ) )
        {
            var chord = definition.Shortcut!;
            if ( chord.Contains( " in ", StringComparison.Ordinal ) )
                continue;
            var modifier = chord.Contains( "Ctrl/Cmd", StringComparison.Ordinal ) ? command : chord.Contains( "Alt+", StringComparison.Ordinal ) ? key.KeyModifiers.HasFlag( KeyModifiers.Alt ) : key.KeyModifiers == KeyModifiers.None;
            if ( !modifier || chord.Contains( "Shift+", StringComparison.Ordinal ) != key.KeyModifiers.HasFlag( KeyModifiers.Shift ) )
                continue;
            if ( command && key.KeyModifiers.HasFlag( KeyModifiers.Alt ) )
                continue;
            if ( Enum.TryParse<Key>( chord.Split( '+' )[ ^ 1 ], true, out var expected ) && key.Key == expected )
                return definition.Id;
        }
        return null;
    }
}
