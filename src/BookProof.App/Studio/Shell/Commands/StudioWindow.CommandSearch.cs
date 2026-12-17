using Avalonia.Interactivity;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    internal CommandPaletteWindow? ActiveCommandPalette { get; private set; }

    internal IReadOnlyList<CommandMatch> SearchCommandsFor( string query )
    {
        List<CommandDefinition> extra = [ .. DockCommands.Definitions( ToolDock?.PaneIds ?? [], ToolTitle, ShellText.Panels ),
            .. _panelToggles.Aliases( ToolTitle, ShellText.View ),
            .. _ribbonGaps.Values.Select( gap => new CommandDefinition( gap.Id, gap.Title, gap.Category ) ),
            .. PrintRibbon.Commands.Values.Select( command => new CommandDefinition( command.Id, command.Title, UiText.PrintCategory, Icon: command.Icon ) ) ];
        if ( Session.Project.After is { } book )
        {
            extra.AddRange( BookStyles.Catalog( book ).SelectMany( NamedStyleCommands ) );
        }

        return [ .. _commandRouter.SearchPlaced( query, extra, Commands, UiText.Ribbon ).Select( match =>
            match.Id == UniformTypographyCommand ? match with
            {
                Checked = ActiveUniformComparison is not null
            } : match ) ];
    }

    private void AttachCommandSearch()
    {
        var doubleShift = new DoubleShiftGesture( TimeSpan.FromMilliseconds( Options.Timing.DoubleShiftMilliseconds ) );
        AddHandler( KeyDownEvent,
            ( _, e ) => Events.Start( async () =>
        {
            doubleShift.KeyDown( e.Key );
            if ( _commandRouter.Shortcut( e ) != "command-search" )
                return;
            e.Handled = true;
            await ExecuteAsync( "command-search" );
        } ),
            RoutingStrategies.Tunnel,
            true );
        AddHandler( KeyUpEvent,
            ( _, e ) => Events.Start( async () =>
        {
            if ( !doubleShift.KeyUp( e.Key, TimeSpan.FromMilliseconds( Environment.TickCount64 ) ) )
                return;
            e.Handled = true;
            await ExecuteAsync( "search-everywhere" );
        } ),
            RoutingStrategies.Tunnel,
            true );
    }

    /// <summary>
    /// Opens Search Everywhere on a category: the command-search shortcuts open Actions, double Shift and the top search open
    /// All. A chosen command runs; a chosen place opens where it was found.
    /// </summary>
    private async Task ShowCommandSearchAsync( SearchCategory category = SearchCategory.Actions )
    {
        if ( CommandExecuting || ActiveCommandPalette is not null )
            return;
        PlaceNavigation navigation = new( new FindHost( this ), _runtime.PlaceSearch.FindAsync );
        object? choice;
        try
        {
            var places = _runtime.PlaceSearch;
            ActiveCommandPalette = new CommandPaletteWindow( SearchCommandsFor, places.HasPlaces ? navigation.SearchAsync : null, category, places.Categories );
            choice = await ActiveCommandPalette.ShowDialog<object?>( this );
        }
        finally
        {
            ActiveCommandPalette = null;
        }
        if ( choice is null || _closed )
            return;
        if ( choice is PlaceMatch place )
        {
            try
            {
                await navigation.OpenAsync( place );
            }
            catch ( Exception error ) when ( CommandFailurePolicy.IsExpected( error ) )
            {
                ShowOperationFailure( error, NavigationText.SearchEverywhere );
            }
            return;
        }
        if ( choice is not string command )
            return;
        var reason = CommandUnavailable( command );
        if ( reason is not null )
        {
            GlobalStatus.Text = reason;
            return;
        }
        await ExecuteAsync( command );
        if ( command is "view-code" or "view-split" && State.ActivePath is { } path && Views[ State.ActiveSide ].Editors.TryGetValue( path, out var editor ) )
        {
            editor.TextArea.Focus();
        }
    }
}
