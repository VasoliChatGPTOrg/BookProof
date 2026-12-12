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
/// declare the source capabilities its handlers must cover.
/// </summary>
internal sealed record CommandDefinition( string Id, string Title, string Category, CommandShortcut? Shortcut = null,
    CommandTone Tone = CommandTone.Neutral, string? Icon = null, string? MissingHandlerReason = null, ContentCommandScope? RequiredContentScope = null ) : ICommandDeclaration;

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
    private const int MaximumResults = 60;

    private static IReadOnlyList<CommandDefinition> Catalog() => StudioCommandCatalog.Definitions;

    internal void VerifyCatalog( IReadOnlyCollection<string> placements )
    {
        VerifyDefinitions( Definitions );
        VerifyHandlers( placements, StudioCommandCatalog.PendingPlacements );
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

    internal IReadOnlyList<CommandMatch> Search( string query, IEnumerable<CommandDefinition> extra )
    {
        var terms = query.Split( ' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries );
        return Definitions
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
