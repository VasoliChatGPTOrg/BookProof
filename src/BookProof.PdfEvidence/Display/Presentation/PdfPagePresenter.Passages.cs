using Avalonia.Input;
using Vipl.BookProof.DocumentNavigation;

namespace Vipl.BookProof.PdfEvidence;

/// <summary>Marks the passage that the books show on the scan, and takes a word of the scan as the place the books go to (#740).</summary>
public sealed partial class PdfPagePresenter
{
    /// <summary>The lines of the last located passage, on the page and the scan they were measured on.</summary>
    private ( string Scan, int Page, ImmutableArray<Rect> Lines )? _passage;

    private ( string Scan, int Page, int Text )? _chosenWord;

    /// <summary>The place in the text of the shown page of the word the reader chose there; another page or scan has none.</summary>
    public int? ChosenText => _chosenWord is { } chosen && chosen.Page == Session.Project.PdfPage && chosen.Scan == Scan.Identity ? chosen.Text : null;

    /// <summary>
    /// Marks the lines of <paramref name="passage"/> and brings them into view, or removes the marks for null. Returns false when the scan
    /// knows no place for any of them, so the page is shown without marks.
    /// </summary>
    public async Task<bool> MarkPassageAsync( ScanPassage? passage, CancellationToken ct )
    {
        var pdf = Session.Project.PdfContent;
        ImmutableArray<Rect> lines = passage is null || pdf.IsDefault ? [] :
            [ .. ( await Task.Run( () => PdfTextReader.Rectangles( pdf, [ .. passage.Lines.Select( line => ( passage.Page, line.Start, line.Text ) ) ], ct ), ct ) ).OfType<Rect>() ];
        if ( ct.IsCancellationRequested || _retired || pdf != Session.Project.PdfContent )
            return false;
        _passage = passage is null || lines.IsEmpty || Scan.Identity is not { } identity ? null : ( identity, passage.Page, lines );
        ShowPassage();
        UpdatePdfReferenceRegion();
        if ( _passage is not { } marked || marked.Page != Session.Project.PdfPage )
            return false;
        // The whole passage where it fits, and its beginning in any case.
        Reveal( marked.Page, lines.Aggregate( ( whole, line ) => whole.Union( line ) ) );
        Reveal( marked.Page, lines[ 0 ] );
        return true;
    }

    private void Reveal( int page, Rect fractions )
    {
        if ( Continuous is { } continuous )
        {
            continuous.Reveal( page, fractions );
        }
        else if ( DisplayedImage is PdfReferenceImage image )
        {
            image.Reveal( fractions );
        }
    }

    /// <summary>The marked lines of a page of the present scan, or none.</summary>
    private ImmutableArray<Rect> PassageOn( int page ) => _passage is { } passage && passage.Page == page && passage.Scan == Scan.Identity ? passage.Lines : [];

    /// <summary>Gives the page images their marks again, for example in a pane that was built anew.</summary>
    private void ShowPassage()
    {
        if ( Continuous is { } continuous )
        {
            var page = _passage?.Page ?? 0;
            continuous.MarkPassage( page, PassageOn( page ) );
        }
        else if ( DisplayedImage is PdfReferenceImage image )
        {
            image.Passage = PassageOn( Session.Project.PdfPage );
        }
    }

    /// <summary>A chosen word leads until the reader or the window turns to another page; coming back to its page leads by the page again.</summary>
    private void ForgetWordBeside( int page )
    {
        if ( _chosenWord?.Page != page )
        {
            _chosenWord = null;
        }
    }

    /// <summary>A tap on a word of the scan makes it the place that leads the books; the page alone leads where the scan has no word.</summary>
    private void ChooseWord( TappedEventArgs e )
    {
        if ( e.Source is not PdfReferenceImage { Bounds: { Width: > 0, Height: > 0 } bounds } image || TextLayer.Text is not { HasText: true } )
            return;
        var place = e.GetPosition( image );
        var page = image.Tag as int? ?? Session.Project.PdfPage;
        host.Events.Start( () => ChooseWordAsync( page, new( place.X / bounds.Width, place.Y / bounds.Height ) ) );
    }

    private async Task ChooseWordAsync( int page, Point point )
    {
        var pdf = Session.Project.PdfContent;
        var text = await Task.Run( () => PdfTextReader.IndexAt( pdf, page, point, CancellationToken.None ) );
        if ( _retired || host.Closed || pdf != Session.Project.PdfContent || Scan.Identity is not { } identity )
            return;
        _chosenWord = text is { } index ? ( identity, page, index ) : null;
        if ( page != Session.Project.PdfPage )
        {
            // A page beside the current one of the continuous column becomes the shown page, and the column stays where it is.
            Continuous?.ShowPage( page );
            ShowContinuousPdfPage( page );
        }
        else if ( text is not null && State is { ThreeWay: true, Mode: WorkMode.Compare } )
        {
            host.PdfNavigationChanged();
        }
    }
}
