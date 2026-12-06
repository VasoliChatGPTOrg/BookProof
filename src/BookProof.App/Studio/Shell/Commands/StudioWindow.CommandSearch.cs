using static Vipl.BookProof.Core.WorkspaceDockingState;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    internal CommandPaletteWindow? ActiveCommandPalette { get; private set; }

    internal IReadOnlyList<CommandMatch> SearchCommandsFor( string query )
    {
        // Listed once, because both the known identifiers and the search read them.
        List<CommandDefinition> extra = [ .. ToolDockCommandDefinitions(),
            .. PanelAliasDefinitions(),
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
            var title = entry.Value.Select( control => control is MenuItem { Header: string label } ? label : Avalonia.Automation.AutomationProperties.GetName( control ) )
                .FirstOrDefault( label => !string.IsNullOrWhiteSpace( label ) );
            return title is null ? null : new CommandDefinition( entry.Key, title, UiText.Ribbon );
        } ).OfType<CommandDefinition>();
        return [ .. _commandRouter.Search( query, extra.Concat( additional ) ).Select( match =>
            match.Id == UniformTypographyCommand ? match with
            {
                Checked = ActiveUniformComparison is not null
            } : match ) ];
    }

    internal string? CommandUnavailable( string id ) => _commandRouter.Unavailable( id );

    /// <summary>Shows why an action cannot run now and reports whether it was refused.</summary>
    private bool Refused( string? reason )
    {
        if ( reason is not null )
        {
            GlobalStatus.Text = reason;
        }

        return reason is not null;
    }

    private bool CommandRefused( string id ) => Refused( CommandUnavailable( id ) );

    private void AttachCommandSearch()
    {
        var doubleShift = new DoubleShiftGesture( TimeSpan.FromMilliseconds( Options.Timing.DoubleShiftMilliseconds ) );
        AddHandler( KeyDownEvent,
            ( _, e ) => Events.Start( async () =>
        {
            doubleShift.KeyDown( e.Key );
            if ( CommandRouter.Shortcut( e ) != "command-search" )
                return;
            e.Handled = true;
            await ExecuteAsync( "command-search" ).ConfigureAwait(false);
        } ),
            Avalonia.Interactivity.RoutingStrategies.Tunnel,
            true );
        AddHandler( KeyUpEvent,
            ( _, e ) => Events.Start( async () =>
        {
            if ( !doubleShift.KeyUp( e.Key, TimeSpan.FromMilliseconds( Environment.TickCount64 ) ) )
                return;
            e.Handled = true;
            await ExecuteAsync( "search-everywhere" ).ConfigureAwait(false);
        } ),
            Avalonia.Interactivity.RoutingStrategies.Tunnel,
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
            ActiveCommandPalette = new CommandPaletteWindow( SearchCommandsFor, SearchPlacesAsync, category );
            choice = await ActiveCommandPalette.ShowDialog<object?>( this ).ConfigureAwait(false);
        }
        finally
        {
            ActiveCommandPalette = null;
        }
        if ( choice is null || _closed )
            return;
        if ( choice is PlaceMatch place )
        {
            await OpenSearchPlaceAsync( place ).ConfigureAwait(false);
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
        await ExecuteAsync( command ).ConfigureAwait(false);
        if ( ( command is "view-code" or "view-split" ) && State.ActivePath is { } path && Views[ State.ActiveSide ].Editors.TryGetValue( path, out var editor ) )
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
        await Task.Delay( Options.Timing.FindMilliseconds, ct ).ConfigureAwait(false);
        var limit = category == SearchCategory.All ? SearchEverywhere.GroupPreviewLimit : SearchEverywhere.GroupLimit;
        var places = new List<PlaceMatch>();
        try
        {
            var request = new SearchRequest( State.ActiveSide, null, false, FindScope.LoadedBooks, true, new(), query );
            if ( Wants( SearchCategory.Text ) )
            {
                var snapshot = await _search.FindAsync( Session, request, ct ).ConfigureAwait(false);
                places.AddRange( snapshot.Result.Matches
                    .Take( limit )
                    .Select( match => new PlaceMatch( SearchCategory.Text, match.Excerpt, FindResults.Location( match ), match )
                    {
                        SearchedBooks = snapshot.Books
                    } ) );
            }

            if ( Wants( SearchCategory.Structure ) )
            {
                var documents = new SearchInputCapture( Session, request ).Capture().Inputs;
                places.AddRange( await Task.Run( () => SearchEverywhere.Structure( documents, query, limit, ct ), ct ).ConfigureAwait(false) );
            }

            if ( Wants( SearchCategory.Files ) )
            {
                places.AddRange( SearchEverywhere.Files( LoadedBooks(), query, limit ) );
            }

            if ( Wants( SearchCategory.Changes ) && LiveComparison is { } comparison )
            {
                places.AddRange( SearchEverywhere.Changes( comparison.Changes, ContentScopeLabel( Session.Project.Options.Scope ), query, limit ) );
            }
        }
        catch ( Exception error ) when ( error is not OperationCanceledException )
        {
            GlobalStatus.Text = OperationFailure( error, UiText.SearchEverywhere, UiText.SearchFailed ) ?? UiText.SearchFailed;
        }

        return places;
        bool Wants( SearchCategory group ) => category == SearchCategory.All || category == group;
    }

    private IEnumerable<( BookSide Side, Book Book )> LoadedBooks()
    {
        foreach ( var side in new[] { BookSide.Revision, BookSide.Original } )
        {
            if ( Session.BookFor( side ) is { } book )
            {
                yield return ( side, book );
            }
        }
    }

    /// <summary>Opens a Search Everywhere place: text where Find would, a landmark or resource in its book pane, a change in Changes.</summary>
    private async Task OpenSearchPlaceAsync( PlaceMatch place )
    {
        try
        {
            switch ( place.Target )
            {
                case SourceSearchMatch hit:
                    await NavigateSourceMatchAsync( hit, place.SearchedBooks ).ConfigureAwait(false);
                    break;
                case DocumentLocation location when Session.BookFor( location.Side )?.Resources.ContainsKey( location.Path ) == true:
                    await OpenExplorerLocationAsync( location ).ConfigureAwait(false);
                    break;
                case TextChange change:
                    await SelectSearchedChangeAsync( change ).ConfigureAwait(false);
                    break;
                default:
                    GlobalStatus.Text = UiText.SearchEverywherePlaceUnavailable;
                    break;
            }
        }
        catch ( Exception error ) when ( CommandFailurePolicy.IsExpected( error ) )
        {
            ShowOperationFailure( error, UiText.SearchEverywhere );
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
        await FocusToolAsync( WorkspaceDockingState.ChangesPane ).ConfigureAwait(false);
        _navigation.Changes.Results.SelectedItem = current;
        return;
        TextChange? Listed() => _navigation.Changes.Results.Items.OfType<TextChange>().FirstOrDefault( listed => listed.Fingerprint == change.Fingerprint );
    }

    private async Task FocusToolAsync( string pane )
    {
        if ( ToolDock is null || !KnownPane( pane ) )
            return;
        if ( pane == CorrectionPane && State.Mode != WorkMode.Compare )
        {
            SetWorkMode( WorkMode.Compare );
            await RefreshLiveAsync().ConfigureAwait(false);
        }
        SelectToolPane( pane );
        // Focusing the book panel by its resources command shows the resources; the contents have their own command.
        if ( pane == BookPane )
        {
            ShowBookView( true );
        }

        if ( pane == FindPane )
        {
            EnsureFindPaneSpace();
            _findPanel.FocusQuery();
        }
        if ( pane == PdfAlignmentPane )
        {
            EnsurePdfAlignmentSpace();
        }

        GlobalStatus.Text = UiText.Format( UiText.Opened, ToolTitle( pane ) );
    }
}
