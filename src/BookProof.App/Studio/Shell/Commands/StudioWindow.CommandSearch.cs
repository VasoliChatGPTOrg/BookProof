using Avalonia.Automation;
using Avalonia.Interactivity;
using Vipl.BookProof.Ribbon;
using static Vipl.BookProof.Core.WorkspaceDockingState;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    internal CommandPaletteWindow? ActiveCommandPalette { get; private set; }

    internal IReadOnlyList<CommandMatch> SearchCommandsFor( string query )
    {
        // Listed once, because both the known identifiers and the search read them.
        List<CommandDefinition> extra = [ .. DockCommands.Definitions( ToolDock?.PaneIds ?? [], ToolTitle ),
            .. _panelToggles.Aliases( ToolTitle, UiText.View ),
            .. _ribbonGaps.Values.Select( gap => new CommandDefinition( gap.Id, gap.Title, gap.Category ) ),
            .. _printCommands.Values.Select( command => new CommandDefinition( command.Id, command.Title, UiText.PrintCategory, Icon: command.Icon ) ) ];
        if ( Session.Project.After is { } book )
        {
            extra.AddRange( BookStyles.Catalog( book ).SelectMany( NamedStyleCommands ) );
        }

        var known = StudioCommandCatalog.Definitions.Concat( extra ).Select( definition => definition.Id ).ToHashSet( StringComparer.Ordinal );
        var controls = Commands.Where( entry => !known.Contains( entry.Key ) && _commandRouter.HasHandler( entry.Key ) );
        var additional = controls.Select( entry =>
        {
            var title = entry.Value.Select( control => control is MenuItem { Header: string label } ? label : AutomationProperties.GetName( control ) )
                .FirstOrDefault( label => !string.IsNullOrWhiteSpace( label ) );
            return title is null ? null : new CommandDefinition( entry.Key, title, UiText.Ribbon );
        } ).OfType<CommandDefinition>();
        return [ .. _commandRouter.Search( query, extra.Concat( additional ) ).Select( match =>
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
        object? choice;
        try
        {
            var places = _runtime.PlaceSearch;
            ActiveCommandPalette = new CommandPaletteWindow( SearchCommandsFor, places.HasPlaces ? SearchPlacesAsync : null, category, places.Categories );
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
            await OpenSearchPlaceAsync( place );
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

    /// <summary>
    /// The places of a Search Everywhere query after the Find pause: rendered text of every loaded book, outline headings, IDs and
    /// printed pages, text resources, and comparison changes. All takes the first few of each group.
    /// </summary>
    private async Task<IReadOnlyList<PlaceMatch>> SearchPlacesAsync( string query, SearchCategory category, CancellationToken ct )
    {
        await Task.Delay( Options.Timing.FindMilliseconds, ct );
        var limit = category == SearchCategory.All ? SearchEverywhere.GroupPreviewLimit : SearchEverywhere.GroupLimit;
        var places = new List<PlaceMatch>();
        try
        {
            var request = new SearchRequest( State.ActiveSide, null, false, FindScope.LoadedBooks, true, new(), query );
            await foreach ( var match in _runtime.PlaceSearch.FindAsync( Session, request, category, limit, ct ) )
            {
                places.Add( match );
            }
        }
        catch ( Exception error ) when ( error is not OperationCanceledException )
        {
            GlobalStatus.Text = OperationFailure( error, NavigationText.SearchEverywhere, UiText.SearchFailed ) ?? UiText.SearchFailed;
        }

        return places;
    }

    /// <summary>Opens a Search Everywhere place: text where Find would, a landmark or resource in its book pane, a change in Changes.</summary>
    private async Task OpenSearchPlaceAsync( PlaceMatch place )
    {
        try
        {
            if ( place.CanOpen?.Invoke( Session ) == false )
            {
                GlobalStatus.Text = UiText.SearchEverywherePlaceUnavailable;
                return;
            }

            switch ( place.Target )
            {
                case SourceSearchMatch hit:
                    await NavigateSourceMatchAsync( hit, place.SearchedBooks );
                    break;
                case DocumentLocation location when Session.BookFor( location.Side )?.Resources.ContainsKey( location.Path ) == true:
                    await OpenExplorerLocationAsync( location );
                    break;
                case TextChange change:
                    await SelectSearchedChangeAsync( change );
                    break;
                default:
                    GlobalStatus.Text = UiText.SearchEverywherePlaceUnavailable;
                    break;
            }
        }
        catch ( Exception error ) when ( CommandFailurePolicy.IsExpected( error ) )
        {
            ShowOperationFailure( error, NavigationText.SearchEverywhere );
        }
    }

    /// <summary>Selects a searched change in Changes, clearing the Changes text filter when it hides the change.</summary>
    private async Task SelectSearchedChangeAsync( TextChange change )
    {
        if ( Listed() is null && !string.IsNullOrEmpty( _navigation.Changes.Query.Text ) )
        {
            _navigation.Changes.Query.Text = "";
            FilterLiveChanges( false );
        }

        if ( Listed() is not { } current )
        {
            GlobalStatus.Text = UiText.SearchEverywhereChangeHidden;
            return;
        }
        await FocusToolAsync( ChangesPane );
        _navigation.Changes.Results.SelectedItem = current;
        return;
        TextChange? Listed() => _navigation.Changes.Results.Items.OfType<TextChange>().FirstOrDefault( listed => listed.Fingerprint == change.Fingerprint );
    }
}
