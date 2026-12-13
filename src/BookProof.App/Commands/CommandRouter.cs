using Avalonia.Input;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.App.Commands;

/// <summary>The emphasis every placed control of a command shares.</summary>
internal enum CommandTone
{
    Neutral, Accent, Success, Danger
}

/// <summary>
/// A command's identity, presentation and optional shortcut. A localized missing-handler reason allows the command
/// to be declared by an edition even when the appropriate feature module is absent. A content feature may also
/// declare the source capabilities its handlers must cover. Commands opt into a fresh availability check when
/// the current book, draft or selection changes, independently of the number of controls that display them.
/// </summary>
internal sealed record CommandDefinition( string Id,
    string Title,
    string Category,
    CommandShortcut? Shortcut = null,
    CommandTone Tone = CommandTone.Neutral,
    string? Icon = null,
    string? MissingHandlerReason = null,
    ContentCommandScope? RequiredContentScope = null,
    bool RefreshOnContentChange = false ) : ICommandDeclaration, ISearchableCommand;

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

internal sealed class CommandRouter( Func<string?> unavailable, Func<IReadOnlyList<CommandDefinition>>? definitions = null )
    : CommandRegistry<CommandDefinition>( unavailable, definitions ?? Catalog )
{
    private static IReadOnlyList<CommandDefinition> Catalog() => StudioCommandCatalog.Definitions;

    // Declarations also cover optional commands absent from an edition. A binding group may
    // contribute additional actions that are not listed in the search catalog.
    private HashSet<string> ContentSubscriptions => field ??= Definitions.Where( definition => definition.RefreshOnContentChange )
        .Select( definition => definition.Id )
        .ToHashSet( StringComparer.Ordinal );

    internal IReadOnlySet<string> ContentChangeCommands => ContentSubscriptions;

    internal void RegisterContentGroup( Action register ) => ContentSubscriptions.UnionWith( RegisterGroup( register ) );

    internal void VerifyCatalog( IReadOnlyCollection<string> placements )
    {
        VerifyDefinitions( Definitions );
        VerifyHandlers( placements, StudioCommandCatalog.PendingPlacements );
    }

    /// <summary>Rejects ambiguous identities and shortcuts before looking up any command presentation or handler.</summary>
    internal static void VerifyDefinitions( IReadOnlyList<CommandDefinition> definitions ) =>
        CommandCatalog.VerifyDefinitions( definitions, definitions.Select( definition => definition.Shortcut ).OfType<CommandShortcut>() );

    internal IReadOnlyList<CommandMatch> Search( string query, IEnumerable<CommandDefinition> extra ) =>
        CommandSearch.Find( query, Definitions.Concat( extra ) )
            .Select( definition => new CommandMatch( definition.Id, definition.Title, definition.Category,
                definition.Shortcut?.ToString(), Unavailable( definition.Id ), definition.Icon ) )
            .ToArray();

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
