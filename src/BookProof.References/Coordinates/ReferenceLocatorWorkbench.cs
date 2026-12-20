using Vipl.BookProof.References.Localization;

namespace Vipl.BookProof.References;

/// <summary>The revision text selected when the reference locators opened: its document, the source it was read from and the range.</summary>
public sealed record ReferenceSelection( string Path, string Source, int Anchor, int Active );

/// <summary>A result of a locator search as the dialog lists it, with the text it leads to when it leads anywhere.</summary>
public sealed record ReferenceLocatorRow( ReferenceLookup Lookup, ReferencePlace? Start, ReferencePlace? End, string Text )
{
    public override string ToString() => Text;
}

/// <summary>What the reference locators close with: a place to show, or an EPUB copy to export with one scheme's markers.</summary>
public sealed record ReferenceLocatorChoice( ReferencePlace? Start = null, ReferencePlace? End = null, string? Label = null, string? ExportScheme = null, bool PageList = false );

/// <summary>
/// The locator search, quotation and caret operations of the reference locators dialog (#608) on one committed revision and its
/// reference systems as they were when the dialog opened. Nothing here changes the book or the project; searches read the book off the
/// UI thread while the modal dialog keeps it from being edited. <see cref="ShowStatus"/> is the reader's choice to show the canonical
/// references at the caret in the status bar, <see cref="ShowInline"/> the choice to draw the labels beside the text in Code and Design
/// (#686). <see cref="PrepareAsync"/> places every scheme's coordinates once off the UI thread (#686);
/// until it has, each operation places the coordinates it needs itself.
/// </summary>
public sealed class ReferenceLocatorWorkbench( Book revision, ReferenceSystemLibrary library, ReferenceSelection? selection, Func<string, Task> copy )
{
    /// <summary>The map of every scheme in library order once <see cref="PrepareAsync"/> has built them; null before.</summary>
    private ImmutableArray<ReferenceMap>? _maps;

    // Session-bound dialogs recheck on the caller's thread. Standalone readers own their snapshots.
    internal Func<bool> IsCurrent { get; init; } = static () => true;

    public ImmutableArray<ReferenceScheme> Schemes => library.Schemes;

    public bool HasSelection => selection is not null;

    public bool ShowStatus { get; set; }

    public bool ShowInline { get; set; }

    /// <summary>Whether the maps are built, so the quotation and the references at the selection no longer place coordinates.</summary>
    public bool Prepared => _maps is not null;

    /// <summary>
    /// Places the coordinates of every scheme in the revision off the calling thread, once (#686). A very large book is mapped while the
    /// dialog stays responsive; <see cref="AtSelection"/>, <see cref="Quotation"/> and searches then read these maps. Cancelling leaves the
    /// workbench as it was, building its maps per operation.
    /// </summary>
    public async Task PrepareAsync( CancellationToken ct = default )
    {
        ct.ThrowIfCancellationRequested();
        if ( _maps is not null )
            return;

        var maps = await Task.Run( () => new ReferenceMap.Builder( revision, BookSide.Revision, library, ct ).All(), ct );
        _maps ??= maps;
    }

    /// <summary>Looks the text up in the scheme, or in every scheme that reads it; the rows and the summary to show.</summary>
    public async Task<( ImmutableArray<ReferenceLocatorRow> Rows, string Summary )> SearchAsync( string text, string? scheme, CancellationToken ct = default )
    {
        ct.ThrowIfCancellationRequested();
        if ( !IsCurrent() )
            return ( [], ReferenceUiText.ReferenceLocatorsContextChanged );

        var prepared = _maps;
        var lookups = await Task.Run( () => prepared is { } maps
            ? ReferenceNavigation.Search( library, text, scheme, id => MapOf( maps, id ) )
            : ReferenceNavigation.Search( revision, library, text, scheme, ct ),
            ct );
        ct.ThrowIfCancellationRequested();
        if ( !IsCurrent() )
            return ( [], ReferenceUiText.ReferenceLocatorsContextChanged );
        if ( lookups.IsEmpty )
            return ( [], ReferenceUiText.Format( ReferenceUiText.ReferenceLocatorNoScheme, text.Trim() ) );

        var summary = ReferenceUiText.Format( ReferenceUiText.ReferenceLocatorSummary,
            Count( ReferenceLookupStatus.Found ),
            Count( ReferenceLookupStatus.Ambiguous ),
            Count( ReferenceLookupStatus.Incomplete ),
            Count( ReferenceLookupStatus.Unresolved ),
            Count( ReferenceLookupStatus.Missing ) );
        return ( [ .. lookups.SelectMany( Rows ) ], summary );

        int Count( ReferenceLookupStatus status ) => lookups.Count( lookup => lookup.Status == status );
    }

    /// <summary>
    /// The quotation of the selection with its locators in the scheme, or in every scheme, written as the reader copies it, and the
    /// notes on repeated or uncertain labels and on schemes that do not hold the selection. Null text when nothing can be copied.
    /// </summary>
    public ( string? Text, string Status ) Quotation( string? scheme )
    {
        if ( !IsCurrent() )
            return ( null, ReferenceUiText.ReferenceLocatorsContextChanged );
        if ( selection is null )
            return ( null, ReferenceUiText.ReferenceQuotationNoSelection );

        ReferenceQuotation quotation;
        try
        {
            var schemes = scheme is null ? library.Schemes.Select( candidate => candidate.Id ) : [ scheme ];
            quotation = _maps is { } maps
                ? ReferenceNavigation.Quote( revision, schemes, selection.Path, selection.Source, selection.Anchor, selection.Active, id => MapOf( maps, id ), CancellationToken.None )
                : ReferenceNavigation.Quote( revision, library, schemes, selection.Path, selection.Source, selection.Anchor, selection.Active );
        }
        catch ( Exception error ) when ( error is BookOperationRefusedException or InvalidDataException )
        {
            return ( null, error.Message );
        }

        List<string> notes = [ .. quotation.Citations
            .Where( citation => citation.Ambiguous )
            .Select( citation => ReferenceUiText.Format( ReferenceUiText.ReferenceQuotationAmbiguous, citation.Text ) ) ];
        if ( !quotation.Uncovered.IsEmpty )
        {
            notes.Add( ReferenceUiText.Format( ReferenceUiText.ReferenceQuotationUncovered, string.Join( ", ", quotation.Uncovered.Select( uncovered => uncovered.Name ) ) ) );
        }

        if ( quotation.Citations.IsEmpty )
            return ( null, string.Join( " ", notes.Prepend( ReferenceUiText.ReferenceQuotationNoLocator ) ) );

        var text = ReferenceUiText.Format( ReferenceUiText.ReferenceQuotationFormat, quotation.Text, string.Join( "; ", quotation.Citations.Select( citation => citation.Text ) ) );
        return ( text, string.Join( " ", notes ) );
    }

    /// <summary>Copies the quotation; the status to show.</summary>
    public async Task<string> CopyQuotationAsync( string? scheme )
    {
        var ( text, status ) = Quotation( scheme );
        if ( text is null )
            return status;

        await copy( text );
        return IsCurrent()
            ? string.Join( " ", new[] { ReferenceUiText.Format( ReferenceUiText.ReferenceQuotationCopied, text ), status }.Where( part => part.Length > 0 ) )
            : ReferenceUiText.ReferenceLocatorsContextChanged;
    }

    /// <summary>The canonical references that hold the start of the selection, in every scheme.</summary>
    public string AtSelection()
    {
        if ( !IsCurrent() )
            return ReferenceUiText.ReferenceLocatorsContextChanged;
        if ( selection is null || ReferenceMap.PlaceOf( revision, selection.Path, Math.Min( selection.Anchor, selection.Active ) ) is not { } place ||
            revision.GetDocumentSource( selection.Path ) != selection.Source )
            return ReferenceUiText.ReferenceLocatorAtNothing;

        var labels = LabelsAt( _maps ?? new ReferenceMap.Builder( revision, BookSide.Revision, library, CancellationToken.None ).All(), place );
        return labels.Length == 0 ? ReferenceUiText.ReferenceLocatorAtNothing : ReferenceUiText.Format( ReferenceUiText.ReferenceLocatorAtSelection, string.Join( " · ", labels ) );
    }

    /// <summary>The prepared map of a scheme; a scheme the library does not define is refused as when a map is built for it.</summary>
    private static ReferenceMap MapOf( ImmutableArray<ReferenceMap> maps, string scheme ) =>
        maps.FirstOrDefault( map => map.Scheme.Id == scheme ) ?? throw new BookOperationRefusedException( ReferencesErrors.ReferenceSchemeUnavailable );

    /// <summary>The label of each scheme's innermost coordinate at the place, written by its scheme, in the maps' order.</summary>
    public static ImmutableArray<string> LabelsAt( IEnumerable<ReferenceMap> maps, ReferencePlace place ) => [ .. maps
        .SelectMany( map => map.At( place ).Take( 1 ).Select( extent => map.Scheme.Format( extent.Coordinate.Label ) ) ) ];

    private static IEnumerable<ReferenceLocatorRow> Rows( ReferenceLookup lookup )
    {
        var locator = lookup.Scheme.Format( lookup.Locator );
        switch ( lookup.Status )
        {
            case ReferenceLookupStatus.Found when lookup.Span is { } span:
                var first = lookup.Places.First( place => place.Start == span.Start );
                yield return new( lookup,
                    span.Start,
                    span.End,
                    ReferenceUiText.Format( ReferenceUiText.ReferenceLocatorFound, lookup.Scheme.Name, locator, first.Coordinate.Anchor!.Text, span.Start.Path ) );
                break;
            case ReferenceLookupStatus.Ambiguous or ReferenceLookupStatus.Incomplete:
                foreach ( var place in lookup.Places )
                {
                    var readings = string.Join( " / ", place.Coordinate.Readings().Select( lookup.Scheme.Format ) );
                    var text = lookup.Status == ReferenceLookupStatus.Ambiguous
                        ? ReferenceUiText.Format( ReferenceUiText.ReferenceLocatorAmbiguousPlace, lookup.Scheme.Name, locator, readings, place.Coordinate.Anchor!.Text, place.Start.Path )
                        : ReferenceUiText.Format( ReferenceUiText.ReferenceLocatorIncompletePlace, lookup.Scheme.Name, locator, readings, place.Coordinate.Anchor!.Text, place.Start.Path );
                    yield return new( lookup, place.Start, place.End, text );
                }

                break;
            case ReferenceLookupStatus.Unresolved:
                yield return new( lookup, null, null, ReferenceUiText.Format( ReferenceUiText.ReferenceLocatorUnresolved, lookup.Scheme.Name, locator, lookup.Unresolved.Length ) );
                break;
            default:
                yield return new( lookup, null, null, ReferenceUiText.Format( ReferenceUiText.ReferenceLocatorMissing, lookup.Scheme.Name, locator ) );
                break;
        }
    }
}
