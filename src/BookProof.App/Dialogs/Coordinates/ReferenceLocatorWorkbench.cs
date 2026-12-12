namespace Vipl.BookProof.App.Dialogs.Coordinates;

/// <summary>The revision text selected when the reference locators opened: its document, the source it was read from and the range.</summary>
internal sealed record ReferenceSelection( string Path, string Source, int Anchor, int Active );

/// <summary>A result of a locator search as the dialog lists it, with the text it leads to when it leads anywhere.</summary>
internal sealed record ReferenceLocatorRow( ReferenceLookup Lookup, ReferencePlace? Start, ReferencePlace? End, string Text )
{
    public override string ToString() => Text;
}

/// <summary>What the reference locators close with: a place to show, or an EPUB copy to export with one scheme's markers.</summary>
internal sealed record ReferenceLocatorChoice( ReferencePlace? Start = null, ReferencePlace? End = null, string? Label = null, string? ExportScheme = null, bool PageList = false );

/// <summary>
/// The locator search, quotation and caret operations of the reference locators dialog (#608) on one committed revision and its
/// reference systems as they were when the dialog opened. Nothing here changes the book or the project; searches read the book off the
/// UI thread while the modal dialog keeps it from being edited. <see cref="ShowStatus"/> is the reader's choice to show the canonical
/// references at the caret in the status bar.
/// </summary>
internal sealed class ReferenceLocatorWorkbench( Book revision, ReferenceSystemLibrary library, ReferenceSelection? selection, Func<string, Task> copy )
{
    internal ImmutableArray<ReferenceScheme> Schemes => library.Schemes;

    internal ReferenceSystemLibrary Library => library;

    internal Book Revision => revision;

    internal bool HasSelection => selection is not null;

    internal bool ShowStatus { get; set; }

    /// <summary>Looks the text up in the scheme, or in every scheme that reads it; the rows and the summary to show.</summary>
    internal async Task<( ImmutableArray<ReferenceLocatorRow> Rows, string Summary )> SearchAsync( string text, string? scheme, CancellationToken ct = default )
    {
        var lookups = await Task.Run( () => ReferenceNavigation.Search( revision, library, text, scheme, ct ), ct );
        if ( lookups.IsEmpty )
            return ( [], UiText.Format( ReferenceUiText.ReferenceLocatorNoScheme, text.Trim() ) );

        var summary = UiText.Format( ReferenceUiText.ReferenceLocatorSummary,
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
    internal ( string? Text, string Status ) Quotation( string? scheme )
    {
        if ( selection is not { } selected )
            return ( null, ReferenceUiText.ReferenceQuotationNoSelection );

        ReferenceQuotation quotation;
        try
        {
            quotation = ReferenceNavigation.Quote( revision,
                library,
                scheme is null ? library.Schemes.Select( candidate => candidate.Id ) : [ scheme ],
                selected.Path,
                selected.Source,
                selected.Anchor,
                selected.Active );
        }
        catch ( Exception error ) when ( error is BookOperationRefusedException or InvalidDataException )
        {
            return ( null, error.Message );
        }

        List<string> notes = [ .. quotation.Citations
            .Where( citation => citation.Ambiguous )
            .Select( citation => UiText.Format( ReferenceUiText.ReferenceQuotationAmbiguous, citation.Text ) ) ];
        if ( !quotation.Uncovered.IsEmpty )
        {
            notes.Add( UiText.Format( ReferenceUiText.ReferenceQuotationUncovered, string.Join( ", ", quotation.Uncovered.Select( uncovered => uncovered.Name ) ) ) );
        }

        if ( quotation.Citations.IsEmpty )
            return ( null, string.Join( " ", notes.Prepend( ReferenceUiText.ReferenceQuotationNoLocator ) ) );

        var text = UiText.Format( ReferenceUiText.ReferenceQuotationFormat, quotation.Text, string.Join( "; ", quotation.Citations.Select( citation => citation.Text ) ) );
        return ( text, string.Join( " ", notes ) );
    }

    /// <summary>Copies the quotation; the status to show.</summary>
    internal async Task<string> CopyQuotationAsync( string? scheme )
    {
        var ( text, status ) = Quotation( scheme );
        if ( text is null )
            return status;

        await copy( text );
        return string.Join( " ", new[] { UiText.Format( ReferenceUiText.ReferenceQuotationCopied, text ), status }.Where( part => part.Length > 0 ) );
    }

    /// <summary>The canonical references that hold the start of the selection, in every scheme.</summary>
    internal string AtSelection()
    {
        if ( selection is not { } selected || ReferenceMap.PlaceOf( revision, selected.Path, Math.Min( selected.Anchor, selected.Active ) ) is not { } place ||
            revision.GetDocumentSource( selected.Path ) != selected.Source )
            return ReferenceUiText.ReferenceLocatorAtNothing;

        var labels = LabelsAt( library.Schemes.Select( scheme => ReferenceMap.Build( revision, library, scheme.Id ) ), place );
        return labels.Length == 0 ? ReferenceUiText.ReferenceLocatorAtNothing : UiText.Format( ReferenceUiText.ReferenceLocatorAtSelection, string.Join( " · ", labels ) );
    }

    /// <summary>The label of each scheme's innermost coordinate at the place, written by its scheme, in the maps' order.</summary>
    internal static ImmutableArray<string> LabelsAt( IEnumerable<ReferenceMap> maps, ReferencePlace place ) => [ .. maps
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
                    UiText.Format( ReferenceUiText.ReferenceLocatorFound, lookup.Scheme.Name, locator, first.Coordinate.Anchor!.Text, span.Start.Path ) );
                break;
            case ReferenceLookupStatus.Ambiguous or ReferenceLookupStatus.Incomplete:
                foreach ( var place in lookup.Places )
                {
                    var readings = string.Join( " / ", place.Coordinate.Readings().Select( lookup.Scheme.Format ) );
                    var text = lookup.Status == ReferenceLookupStatus.Ambiguous
                        ? UiText.Format( ReferenceUiText.ReferenceLocatorAmbiguousPlace, lookup.Scheme.Name, locator, readings, place.Coordinate.Anchor!.Text, place.Start.Path )
                        : UiText.Format( ReferenceUiText.ReferenceLocatorIncompletePlace, lookup.Scheme.Name, locator, readings, place.Coordinate.Anchor!.Text, place.Start.Path );
                    yield return new( lookup, place.Start, place.End, text );
                }

                break;
            case ReferenceLookupStatus.Unresolved:
                yield return new( lookup, null, null, UiText.Format( ReferenceUiText.ReferenceLocatorUnresolved, lookup.Scheme.Name, locator, lookup.Unresolved.Length ) );
                break;
            default:
                yield return new( lookup, null, null, UiText.Format( ReferenceUiText.ReferenceLocatorMissing, lookup.Scheme.Name, locator ) );
                break;
        }
    }
}
