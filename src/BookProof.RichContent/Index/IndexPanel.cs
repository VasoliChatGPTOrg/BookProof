namespace Vipl.BookProof.RichContent;

/// <summary>What the Index pane needs from the workspace that hosts it.</summary>
public interface IIndexHost : IPaneHost
{
    EditingSession Session { get; }

    /// <summary>Shows a place of the book in the editor.</summary>
    Task OpenAsync( DocumentLocation location );

    void Report( string message );
}

/// <summary>
/// The Index pane (#467): the terms of the book's index with the marked places of the chosen one, each with the words around it. It lists
/// them as updating the index would write them, and says how many marks the index leaves out and how many of its locators lead nowhere.
/// The pane follows the committed revision and changes nothing itself. The index commands mark a term and update the index, each as one
/// undoable step.
/// </summary>
public sealed class IndexPanel : DockedPane, IDisposable
{
    /// <summary>A term as the list shows it. It holds only its text, so a reading that changes no row leaves the list as it is.</summary>
    private sealed record TermRow( string Term, int Places )
    {
        public override string ToString() => ControlsText.Format( RichContentText.IndexPreviewLine, Term, Places );
    }

    private sealed record PlaceRow( IndexPlace Place )
    {
        public override string ToString() => ControlsText.Format( ControlsText.TwoPartDetail, Place.Context, Place.Path );
    }

    private readonly IIndexHost _host;
    // Session: reset by Reset.
    private readonly LatestOperation _reading = new();
    private readonly TextBlock _note;
    private readonly StackPanel _index;
    private readonly TextBlock _summary;
    private readonly TextBlock _drafts;
    private readonly ListBox _terms;
    private readonly TextBlock _noPlaces;
    private readonly ListBox _places;
    private readonly Button _goTo;

    private IndexPlan? _plan;
    private string? _term;

    public IndexPanel( IIndexHost host, INameScope names ) : base( host, names, "StudioIndex" )
    {
        _host = host;
        _note = Named( "Note", Muted( RichContentText.IndexReading ) );
        _summary = Named( "Summary", Muted( "" ) );
        _drafts = Named( "Drafts", Muted( ControlsText.DraftsNotIncluded ) );
        _terms = Rows<TermRow>( "Terms", StudioLayout.Number( "IndexPane.TermsHeight" ), RichContentText.IndexTerms, ShowTerm, GoTo, row => WrappedText( row.ToString() ) );
        _noPlaces = Named( "NoPlaces", Muted( RichContentText.IndexNoPlaces ) );
        _places = Rows<PlaceRow>( "Places",
            StudioLayout.Number( "IndexPane.PlacesHeight" ),
            RichContentText.IndexPlaces,
            ShowPlace,
            GoTo,
            row => new StackPanel
            {
                Children =
                {
                    WrappedText( row.Place.Context ), Muted( row.Place.Path )
                }
            } );
        _goTo = Action( "GoTo", RichContentText.IndexGoTo, GoTo );
        _index = new()
        {
            Classes = { StudioClasses.DialogForm },
            Children =
            {
                _summary,
                _drafts,
                _terms,
                Heading( RichContentText.IndexPlaces ),
                _noPlaces,
                _places,
                Wrap( _goTo )
            }
        };
        Content.Children.AddRange( [ _note, _index ] );
        ShowIndex( null, RichContentText.IndexReading );
    }

    protected override object Source => ( _host.Session, _host.Session.Project.After );

    /// <summary>Lets go of a replaced book, so none of its places is offered while those of the next one are read.</summary>
    public void Reset()
    {
        _reading.Cancel();
        _term = null;
        ShowIndex( null, RichContentText.IndexReading );
        ReadAgain();
    }

    protected override Task ReadAsync() => _reading.RunAsync( ReadIndexAsync );

    private async Task ReadIndexAsync( LatestOperation.Ticket ticket )
    {
        if ( _host.Session.Project.After is not { } book )
        {
            ShowIndex( null, ControlsText.OpenARevisionEPUBFirst );
            return;
        }

        var plan = await Task.Run( () => SourceIndex.Plan( book, ticket.Token ), ticket.Token );
        if ( ticket.IsCurrent )
        {
            ShowIndex( plan.Entries.Count > 0 ? plan : null, RichContentText.NoIndexTerms );
        }
    }

    /// <summary>
    /// Lists the terms that were read, or says why there are none. The chosen term stays chosen; when it is gone, the one that took its
    /// place is.
    /// </summary>
    private void ShowIndex( IndexPlan? plan, string without )
    {
        _plan = plan;
        _note.Text = without;
        _note.IsVisible = plan is null;
        _index.IsVisible = plan is not null;
        _summary.Text = plan is null ? "" : Summary( plan );
        TermRow[] rows = [ .. plan?.Entries.Select( entry => new TermRow( entry.Term, entry.Places.Length ) ) ?? [] ];
        var index = Array.FindIndex( rows, row => row.Term == _term );
        Show( _terms, rows, index >= 0 ? index : Math.Max( 0, _terms.SelectedIndex ) );
        ShowTerm();
    }

    private void ShowTerm()
    {
        var places = _plan?.Entries.ElementAtOrDefault( _terms.SelectedIndex )?.Places ?? [];
        var term = ( _terms.SelectedItem as TermRow )?.Term;
        Show( _places, [ .. places.Select( place => new PlaceRow( place ) ) ], term == _term ? Math.Max( 0, _places.SelectedIndex ) : 0 );
        _term = term;
        _noPlaces.IsVisible = places.IsEmpty;
        _places.IsVisible = !places.IsEmpty;
        ShowPlace();
    }

    private void ShowPlace() => _goTo.IsEnabled = _places.SelectedItem is not null;

    protected override void Follow() => _drafts.IsVisible = _host.Session.Buffers.Any( buffer => buffer is { Side: BookSide.Revision, Modified: true } );

    private void GoTo()
    {
        if ( _places.SelectedItem is PlaceRow { Place: var place } )
        {
            _host.Events.Start( () => OpenPlaceAsync( place ) );
        }
    }

    /// <summary>Opens a place where the draft has its mark now, because an edit that is not applied yet may have moved or removed it.</summary>
    private async Task OpenPlaceAsync( IndexPlace place )
    {
        var session = _host.Session;
        var buffer = session.Open( BookSide.Revision, place.Path );
        var source = buffer.Draft;
        var mark = buffer.Error is null ? await Task.Run( () => SourceXml.Read( source ).FirstOrDefault( element => element.Id == place.Id ) ) : null;
        if ( !ReferenceEquals( _host.Session, session ) )
            return;
        if ( mark is null )
        {
            _host.Report( ControlsText.Format( RichContentText.IndexPlaceMissing, place.Path ) );
            return;
        }

        await _host.OpenAsync( new( BookSide.Revision, place.Path, place.Id )
        {
            SourceOffset = mark.OpenEnd
        } );
    }

    private static string Summary( IndexPlan plan ) => plan.AddedOccurrences + plan.RemovedLocators > 0
        ? ControlsText.Format( RichContentText.IndexPreview, plan.Entries.Count, plan.IndexPath, plan.AddedOccurrences, plan.RemovedLocators )
        : ControlsText.Format( RichContentText.IndexSummary, plan.Entries.Count, plan.IndexPath );

    public void Dispose() => _reading.Dispose();
}
