using System.Xml;
using Avalonia.Controls;

namespace Vipl.BookProof.References;

/// <summary>What the Sources pane needs from the workspace that hosts it.</summary>
public interface ISourcesHost : IPaneHost
{
    EditingSession Session { get; }

    /// <summary>The selection of the active document as Code or Design shows it; null when no document text is selected.</summary>
    CitationSourceRange? Selection( bool editable );
}

/// <summary>
/// The Sources pane (#467): the records of the project's own library with the places of the revision that cite the chosen one, and the
/// generated bibliography. The search narrows the records by their own fields. While it is shown it follows the library, the revision
/// and the caret: a citation at the caret chooses its source and its place. The pane changes nothing itself. The citation commands open
/// a place and add, edit or unlink a citation, each change as one undoable step.
/// </summary>
public sealed class SourcesPanel : DockedPane, IDisposable
{
    /// <summary>A record as the list shows it. It holds only its text, so a reading that changes no row leaves the list as it is.</summary>
    private sealed record SourceRow( string Id, string Record, string Uses, bool Cited )
    {
        public override string ToString() => ControlsText.Format( ControlsText.TwoPartDetail, Record, Uses );
    }

    /// <summary>One place that cites the chosen record. A citation that names the record at two locators has a row for each.</summary>
    private sealed record PlaceRow( Guid Citation, bool Found, string Caption )
    {
        public override string ToString() => Caption;
    }

    /// <summary>What was read, with the library and the revision that a citation at the caret is looked up in.</summary>
    private sealed record Reading( CitationLibrary Library, Book Revision, ReferenceUsage Usage, string? Bibliography );

    private readonly ISourcesHost _host;
    // Session: reset by Reset.
    private readonly LatestOperation _reading = new();
    // Session: reset by Reset.
    private readonly LatestOperation _following = new();
    private readonly TextBlock _note;
    private readonly StackPanel _library;
    private readonly TextBox _filter;
    private readonly TextBlock _summary;
    private readonly TextBlock _drafts;
    private readonly TextBlock _noMatch;
    private readonly ListBox _sources;
    private readonly StackPanel _details;
    private readonly TextBlock _record;
    private readonly Button _cite;
    private readonly TextBlock _noPlaces;
    private readonly ListBox _places;
    private readonly Button _goTo;
    private readonly Button _edit;
    private readonly Button _unlink;
    private readonly TextBlock _bibliography;
    private readonly Button _goToBibliography;

    private Reading? _read;
    private string? _source;
    private Guid? _citation;

    /// <summary>The citation the caret was last found in, so the pane moves only when the caret enters another one.</summary>
    private Guid? _atCaret;

    public SourcesPanel( ISourcesHost host, INameScope names ) : base( host, names, "StudioSources" )
    {
        _host = host;
        _note = Named( "Note", Muted( ReferenceUiText.ReferenceUsageReading ) );
        _filter = Named( "Filter", new TextBox
        {
            PlaceholderText = ReferenceUiText.ReferenceUsageFilter
        } );
        Describe( _filter, ReferenceUiText.ReferenceUsageFilter );

        // The text property is followed directly: the text-changed event is raised later, after the list was read.
        _filter.WhenTextChanges( ShowSources );
        _summary = Named( "Summary", Muted( "" ) );
        _drafts = Named( "Drafts", Muted( ControlsText.DraftsNotIncluded ) );
        _noMatch = Named( "NoMatch", Muted( ReferenceUiText.ReferenceUsageNoMatch ) );
        _sources = Rows<SourceRow>( "Records",
            StudioLayout.Number( "Sources.RecordsHeight" ),
            ReferenceUiText.ReferenceUsageSources,
            ShowSource,
            () => Start( GoTo ),
            row => new StackPanel
            {
                Children = { WrappedText( row.Record ), Muted( row.Uses ) }
            } );
        Describe( _sources, ReferenceUiText.ReferenceUsageSources, ReferenceUiText.ReferenceUsageHelp );
        _record = Named( "Details", Muted( "" ) );
        _cite = Action( "Cite", ReferenceUiText.ReferenceUsageCite, () => Start( Cite ) );
        _noPlaces = Named( "NoPlaces", Muted( ReferenceUiText.ReferenceUsageNoPlaces ) );
        _places = Rows<PlaceRow>( "Places",
            StudioLayout.Number( "Sources.PlacesHeight" ),
            ReferenceUiText.ReferenceUsageLocations,
            ShowPlace,
            () => Start( GoTo ),
            row => WrappedText( row.Caption ) );
        _goTo = Action( "GoTo", ReferenceUiText.ReferenceUsageGoTo, () => Start( GoTo ) );
        _edit = Action( "Edit", ReferenceUiText.ReferenceUsageEdit, () => Start( Edit ) );
        _unlink = Action( "Unlink", ReferenceUiText.ReferenceUsageUnlink, () => Start( Unlink ) );
        Describe( _unlink, ReferenceUiText.ReferenceUsageUnlink, ReferenceUiText.ReferenceUsageUnlinkHelp );
        _bibliography = Named( "Bibliography", Muted( "" ) );
        _goToBibliography = Action( "GoToBibliography", ReferenceUiText.ReferenceUsageGoToBibliography, () => Start( GoToBibliography ) );
        _details = new()
        {
            Classes = { StudioClasses.DialogForm },
            Children =
            {
                _record,
                Wrap( _cite ),
                Heading( ReferenceUiText.ReferenceUsageLocations ),
                _noPlaces,
                _places,
                Wrap( _goTo, _edit, _unlink )
            }
        };
        _library = new()
        {
            Classes = { StudioClasses.DialogForm },
            Children =
            {
                _summary,
                _drafts,
                _noMatch,
                _sources,
                _details,
                Heading( ReferenceUiText.ReferenceUsageBibliography ),
                _bibliography,
                Wrap( _goToBibliography )
            }
        };
        Content.Children.AddRange( [ _filter, _note, _library ] );
        ShowLibrary( null, ReferenceUiText.ReferenceUsageReading );
    }

    protected override object Source => ( _host.Session, _host.Session.Project.After, _host.Session.Project.Citations );

    private bool HasLibrary => _host.Session.Project is { After: not null } project && !project.Citations.Items.IsEmpty;

    private string? Cite => _source is { } source ? ReferenceCommandBindings.AddPrefix + source : null;

    private string? GoTo => FoundPlace is { } place ? ReferenceCommandBindings.UsagePrefix + place.Citation : null;

    private string? Edit => FoundPlace is { } place ? ReferenceCommandBindings.EditPrefix + place.Citation : null;

    /// <summary>A link whose text is lost can still be removed.</summary>
    private string? Unlink => Place is { } place ? ReferenceCommandBindings.UnlinkPrefix + place.Citation : null;

    private string? GoToBibliography => _read?.Bibliography is null ? null : ReferenceCommandBindings.UsagePrefix + ReferenceCommandBindings.BibliographyPlace;

    private PlaceRow? Place => _places.SelectedItem as PlaceRow;

    private PlaceRow? FoundPlace => Place is { Found: true } place ? place : null;

    /// <summary>Puts the typing into the search. It is there before the library is read, so the command that opens the pane can do this at once.</summary>
    public void FocusSearch() => _filter.Focus();

    /// <summary>Lets go of a replaced project, so none of its records and places is offered while those of the next one are read.</summary>
    public void Reset()
    {
        _reading.Cancel();
        _following.Cancel();
        ( _source, _citation, _atCaret ) = ( null, null, null );
        ShowLibrary( null, ReferenceUiText.ReferenceUsageReading );
        ReadAgain();
    }

    protected override Task ReadAsync() => _reading.RunAsync( ReadLibraryAsync );

    private async Task ReadLibraryAsync( LatestOperation.Ticket ticket )
    {
        var project = _host.Session.Project;
        var library = project.Citations;
        if ( project.After is not { } book || library.Items.IsEmpty )
        {
            ShowLibrary( null, project.After is null ? ControlsText.OpenARevisionEPUBFirst : ReferenceUiText.ImportABibliographicLibraryFirst );
            return;
        }

        // The library may have come while the pane was hidden. Its search takes the typing before the library is read.
        _filter.IsVisible = true;
        var read = await Task.Run( () => new Reading( library, book, ReferenceUsage.Read( library, book, ticket.Token ), BibliographyGeneration.GeneratedIn( book, ticket.Token ) ), ticket.Token );
        if ( ticket.IsCurrent )
        {
            ShowLibrary( read, "" );
            Follow();
        }
    }

    /// <summary>Shows what was read, or says why there is nothing to show.</summary>
    private void ShowLibrary( Reading? read, string without )
    {
        _read = read;
        _note.Text = without;
        _filter.IsVisible = HasLibrary;
        _note.IsVisible = read is null;
        _library.IsVisible = read is not null;
        _summary.Text = read is null ? "" : ReferenceUsageText.Summary( read.Usage );
        _bibliography.Text = read?.Bibliography is { } path
            ? ReferenceUiText.Format( ReferenceUiText.ReferenceUsageBibliographyIn, path )
            : ReferenceUiText.ReferenceUsageNoBibliography;
        ShowSources();
    }

    /// <summary>
    /// Lists the records the search finds. The chosen one stays chosen while it is listed; otherwise the first cited one is, so its places
    /// are in view at once.
    /// </summary>
    private void ShowSources()
    {
        SourceRow[] rows = [ .. _read?.Usage.Matching( _filter.Text ).Select( Row ) ?? [] ];
        var index = Array.FindIndex( rows, row => row.Id == _source );
        Show( _sources, rows, index >= 0 ? index : Math.Max( 0, Array.FindIndex( rows, row => row.Cited ) ) );
        _noMatch.IsVisible = rows.Length == 0;
        _sources.IsVisible = rows.Length > 0;
        ShowSource();
    }

    /// <summary>
    /// Shows the chosen record with its places. The chosen place stays chosen; when it is gone, the one that took its place is. For
    /// another record it is the first place that is still found.
    /// </summary>
    private void ShowSource()
    {
        var source = ( _sources.SelectedItem as SourceRow )?.Id;
        var used = _read?.Usage.References.FirstOrDefault( reference => CslItemData.IdOf( reference.Item.Key ) == source );
        PlaceRow[] places = [ .. used?.Locations.Select( location => new PlaceRow( location.Occurrence.Id, location.Found, ReferenceUsageText.Row( location ) ) ) ?? [] ];
        var index = Array.FindIndex( places, place => place.Citation == _citation );
        if ( index < 0 )
        {
            index = source == _source ? _places.SelectedIndex : Array.FindIndex( places, place => place.Found );
        }

        Show( _places, places, Math.Max( 0, index ) );
        _source = source;
        _details.IsVisible = used is not null;
        _record.Text = used is null ? "" : ReferenceUsageText.Details( used.Item );
        _noPlaces.IsVisible = places.Length == 0;
        _places.IsVisible = places.Length > 0;
        ShowPlace();
    }

    private void ShowPlace()
    {
        _citation = Place?.Citation;
        ShowAvailability();
    }

    protected override void Follow()
    {
        _drafts.IsVisible = _host.Session.Buffers.Any( buffer => buffer is { Side: BookSide.Revision, Modified: true } );
        ShowAvailability();
        if ( _read is not null )
        {
            _host.Events.Start( () => _following.RunAsync( FollowCaretAsync ) );
        }
    }

    private void ShowAvailability()
    {
        Offer( _cite, Cite );
        Offer( _goTo, GoTo );
        Offer( _edit, Edit );
        Offer( _unlink, Unlink );
        Offer( _goToBibliography, GoToBibliography );
    }

    /// <summary>Chooses the citation the caret has entered. A draft that is not well-formed yet has no citation to follow.</summary>
    private async Task FollowCaretAsync( LatestOperation.Ticket ticket )
    {
        await _host.WaitForPauseAsync( ticket.Token );
        if ( _read is not { } read || _host.Selection( editable: false ) is not { Buffer: { Side: BookSide.Revision } buffer } selection )
            return;

        CitationOccurrence? cited;
        try
        {
            cited = await Task.Run( () => CitationEditing.At( read.Library, read.Revision, buffer.Path, selection.Text, selection.Anchor, selection.Active, ticket.Token ), ticket.Token );
        }
        catch ( XmlException )
        {
            return;
        }

        if ( !ticket.IsCurrent || cited?.Id == _atCaret )
            return;
        _atCaret = cited?.Id;
        if ( cited is not null )
        {
            ShowCitation( cited );
        }
    }

    /// <summary>Chooses a citation and one of its records that the search has listed, first of all the record that is chosen already.</summary>
    private void ShowCitation( CitationOccurrence cited )
    {
        var records = cited.Items.Select( item => CslItemData.IdOf( item.Key ) ).ToHashSet( StringComparer.Ordinal );
        var listed = _sources.Items
            .OfType<SourceRow>()
            .Where( row => records.Contains( row.Id ) )
            .OrderByDescending( row => row.Id == _source )
            .FirstOrDefault();
        if ( listed is null )
            return;
        ( _source, _citation ) = ( listed.Id, cited.Id );
        ShowSources();
    }

    private static SourceRow Row( UsedReference reference ) => new( CslItemData.IdOf( reference.Item.Key ),
        CitationRecordText.Describe( reference.Item ),
        ReferenceUsageText.Uses( reference ),
        !reference.Locations.IsEmpty );

    public void Dispose()
    {
        _reading.Dispose();
        _following.Dispose();
    }
}
