using System.Collections.Immutable;
using Avalonia.Input;
using Vipl.BookProof.Shell.Dialogs;
using Vipl.BookProof.Shell.Panels;
using Entry = ( string Id, string TitleKey, string Icon );

namespace Vipl.BookProof.Shell.Routing;

/// <summary>Shell-owned groups in palette order. Each access resolves labels in the current interface language.</summary>
public sealed class ShellCommandCatalog( Func<string, string> text, bool publishing )
{
    public IEnumerable<CommandDefinition> DraftSelection => Entries( DraftCommands.Selection, text( "EPUB" ), true );

    public IEnumerable<CommandDefinition> ApplicationMenu => Entries( [ ( QuickAccessMenu.Command, "ApplicationMenu", "folder" ) ], text( "File" ), shortcut: _ => new( Key.F, ShortcutKeys.Alt ) );

    public IEnumerable<CommandDefinition> History => Entries( [ ( HistoryCommand.Command, "History", "history" ) ], text( "Edit" ) );

    public IEnumerable<CommandDefinition> DraftHistory => Entries( DraftCommands.History, text( "Edit" ), shortcut: DraftShortcut );

    public IEnumerable<CommandDefinition> DraftList => Entries( DraftCommands.List, text( "Source" ) );

    public IEnumerable<CommandDefinition> DraftCommit => Entries( DraftCommands.Commit, text( "EPUB" ), shortcut: DraftShortcut );

    public IEnumerable<CommandDefinition> DraftReset => Entries( DraftCommands.Reset, text( "EPUB" ), true );

    public IEnumerable<CommandDefinition> FileErrors => Files( ProjectFileCommands.Errors, ControlsText.Validation );

    public IEnumerable<CommandDefinition> OpenOriginal => Files( ProjectFileCommands.Before, text( "Compare" ) );

    public IEnumerable<CommandDefinition> OpenRevision => Files( ProjectFileCommands.After, text( "File" ), CommandTone.Accent );

    public IEnumerable<CommandDefinition> OpenReference => Files( ProjectFileCommands.Reference, text( "Compare" ), CommandTone.Danger );

    public IEnumerable<CommandDefinition> Project => Files( ProjectFileCommands.Project, text( "File" ) );

    public IEnumerable<CommandDefinition> RemoveSources => Files( ProjectFileCommands.Remove, text( "Compare" ) );

    public IEnumerable<CommandDefinition> Presets => Entries( LayoutCommands.Presets, text( "Workspace" ) );

    public IEnumerable<CommandDefinition> Editing => Entries( LayoutCommands.Editing, text( "Workspace" ) );

    public IEnumerable<CommandDefinition> Comparison => Entries( LayoutCommands.Comparison, text( "Workspace" ) );

    public IEnumerable<CommandDefinition> TwoSources => Entries( LayoutCommands.TwoSources, text( "Compare" ) );

    public IEnumerable<CommandDefinition> ThreeSources => Entries( LayoutCommands.ThreeSources, text( "Compare" ) );

    public IEnumerable<CommandDefinition> Docking => Panels( PanelLayoutCommands.Docking, ShellText.Panels );

    public IEnumerable<CommandDefinition> Inspector => Panels( PanelLayoutCommands.Inspector, ShellText.Panels );

    public IEnumerable<CommandDefinition> Columns => Panels( PanelLayoutCommands.Columns, text( "Workspace" ) );

    public IEnumerable<CommandDefinition> Editor => Panels( PanelLayoutCommands.Editor, text( "Workspace" ) );

    public IEnumerable<CommandDefinition> Navigation => Panels( PanelFocusCommands.Navigation, ShellText.Panels );

    public IEnumerable<CommandDefinition> PanelActions => [
        .. Panels( PanelLayoutCommands.Outline, ShellText.Panels ),
        .. Panels( PanelFocusCommands.Tools, ShellText.Panels ),
        .. Panels( PanelLayoutCommands.Panels, ShellText.Panels ),
        .. Panels( PanelLayoutCommands.Ribbon, ShellText.View )
    ];

    public IEnumerable<CommandDefinition> Entries( ImmutableArray<Entry> entries, string category, bool refreshOnContentChange = false,
        Func<string, CommandShortcut?>? shortcut = null, CommandTone tone = CommandTone.Neutral ) =>
        entries.Select( entry => new CommandDefinition( entry.Id, text( entry.TitleKey ), category, shortcut?.Invoke( entry.Id ), tone, entry.Icon, RefreshOnContentChange: refreshOnContentChange ) );

    public IEnumerable<CommandDefinition> Entries( ImmutableArray<( string Id, string TitleKey )> entries, string category ) =>
        entries.Select( entry => new CommandDefinition( entry.Id, text( entry.TitleKey ), category ) );

    private IEnumerable<CommandDefinition> Files( ImmutableArray<Entry> entries, string category, CommandTone tone = CommandTone.Neutral ) =>
        Entries( publishing ? entries : entries.RemoveAll( entry => entry.Id == ProjectFileCommands.Readiness ), category, shortcut: FileShortcut, tone: tone );

    private IEnumerable<CommandDefinition> Panels( ImmutableArray<PanelCommand> entries, string category ) =>
        entries.Select( entry => new CommandDefinition( entry.Id, text( entry.TitleKey ), category, PanelShortcut( entry ), Icon: entry.Icon ) );

    private static CommandShortcut? PanelShortcut( PanelCommand entry )
    {
        if ( entry.Key is not { } key )
            return null;
        var native = Enum.Parse<Key>( key.ToString() );
        return entry.ExplorerOnly ? new( native, Scope: ShortcutScope.Explorer ) : new( native, ShortcutKeys.Command );
    }

    private static CommandShortcut? FileShortcut( string id ) => ProjectFileCommands.Shortcut( id ) is { } key ? CommandKey( ( key, false ) ) : null;

    private static CommandShortcut DraftShortcut( string id ) => CommandKey( DraftCommands.Shortcut( id ) );

    public static CommandShortcut CommandKey( ( ConsoleKey Key, bool Shift ) shortcut )
    {
        var ( key, shift ) = shortcut;
        var modifiers = shift ? ShortcutKeys.Command | ShortcutKeys.Shift : ShortcutKeys.Command;
        return new( Enum.Parse<Key>( key.ToString() ), modifiers );
    }
}
