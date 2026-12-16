using Avalonia.Automation;
using Avalonia.Input;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Shell.Routing;

/// <summary>The emphasis every placed control of a command shares.</summary>
public enum CommandTone
{
    Neutral, Accent, Success, Danger
}

/// <summary>
/// A command's identity, presentation and optional shortcut. A localized missing-handler reason allows the command
/// to be declared by an edition even when the appropriate feature module is absent. A content feature may also
/// declare the source capabilities its handlers must cover. Commands opt into a fresh availability check when
/// the current book, draft or selection changes, independently of the number of controls that display them.
/// </summary>
public sealed record CommandDefinition( string Id,
    string Title,
    string Category,
    CommandShortcut? Shortcut = null,
    CommandTone Tone = CommandTone.Neutral,
    string? Icon = null,
    string? MissingHandlerReason = null,
    ContentCommandScope? RequiredContentScope = null,
    bool RefreshOnContentChange = false ) : ICommandDeclaration, ISearchableCommand;

public enum ShortcutScope
{
    Workspace, Source, Explorer
}

[ Flags ]
public enum ShortcutKeys
{
    None = 0,
    Command = 1,
    Shift = 2,
    Alt = 4
}

public sealed record CommandShortcut( Key Key, ShortcutKeys Modifiers = ShortcutKeys.None, ShortcutScope Scope = ShortcutScope.Workspace )
{
    public bool Matches( KeyEventArgs key )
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

    public override string ToString() => ShortcutConvention.Current.Describe( Key, Modifiers ) + ( Scope == ShortcutScope.Explorer ? ShellText.ShortcutInBookSuffix : "" );
}

public sealed class CommandRouter( Func<string?> unavailable, Func<IReadOnlyList<CommandDefinition>> definitions )
    : CommandRegistry<CommandDefinition>( unavailable, definitions )
{
    /// <summary>Nested actions, keyboard shortcuts and placements share the same write and document gates.</summary>
    public async Task<string?> DispatchAsync( string id, FileWriteState writes, InputGate inputs, Func<string?> blockingIssue, Func<string, Task> reveal )
    {
        if ( writes.InProgress )
            return ShellText.AFileWriteIsInProgressNewEditsRemain;
        if ( inputs.IsLocked )
            return ShellText.WaitForTheDocumentChangeToFinish;
        if ( id is not ( ProjectFileCommands.Save or ProjectFileCommands.Export ) )
            return await ExecuteAsync( id );
        var refusal = IsExecuting ? Unavailable( id ) : await ExecuteAsync( id );
        if ( refusal is null || blockingIssue() is null )
            return refusal;
        await reveal( refusal );
        return null;
    }

    public void VerifyCatalog( IReadOnlyCollection<string> placements, IReadOnlyCollection<string>? pending = null )
    {
        VerifyDefinitions( Definitions );
        VerifyHandlers( placements, pending ?? [] );
    }

    /// <summary>Rejects ambiguous identities and shortcuts before looking up any command presentation or handler.</summary>
    public static void VerifyDefinitions( IReadOnlyList<CommandDefinition> definitions ) =>
        CommandCatalog.VerifyDefinitions( definitions, definitions.Select( definition => definition.Shortcut ).OfType<CommandShortcut>() );

    public IReadOnlyList<CommandMatch> Search( string query, IEnumerable<CommandDefinition> extra ) =>
        CommandSearch.Find( query, Definitions.Concat( extra ) )
            .Select( definition => new CommandMatch( definition.Id, definition.Title, definition.Category,
                definition.Shortcut?.ToString(), Unavailable( definition.Id ), definition.Icon ) )
            .ToArray();

    /// <summary>Search every registered action once. A placed control supplies a title only for an undeclared handler.</summary>
    public IReadOnlyList<CommandMatch> SearchPlaced( string query, IReadOnlyList<CommandDefinition> extra,
        IReadOnlyDictionary<string, List<Control>> controls, string category )
    {
        var known = Definitions.Concat( extra ).Select( definition => definition.Id ).ToHashSet( StringComparer.Ordinal );
        var additional = controls.Where( entry => !known.Contains( entry.Key ) && HasHandler( entry.Key ) ).Select( entry =>
        {
            var title = entry.Value.Select( control => control is MenuItem { Header: string label } ? label : AutomationProperties.GetName( control ) )
                .FirstOrDefault( label => !string.IsNullOrWhiteSpace( label ) );
            return title is null ? null : new CommandDefinition( entry.Key, title, category );
        } ).OfType<CommandDefinition>();
        return Search( query, extra.Concat( additional ) );
    }

    public string? Shortcut( KeyEventArgs key, bool source = false )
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
        return Match( key, source ? ShortcutScope.Source : ShortcutScope.Workspace );
    }

    public string? ExplorerShortcut( KeyEventArgs key ) => Match( key, ShortcutScope.Explorer );

    private string? Match( KeyEventArgs key, ShortcutScope scope ) =>
        Definitions.FirstOrDefault( definition => definition.Shortcut is { } shortcut && shortcut.Scope == scope && shortcut.Matches( key ) )?.Id;
}
