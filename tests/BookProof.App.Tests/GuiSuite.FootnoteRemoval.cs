namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    /// <summary>The given number of Undo steps restore the revision's book.xhtml to the source as opened; the session closes afterwards.</summary>
    private static void UndoRestoresSource( StudioWindow studio, string original, int steps = 1 )
    {
        for ( var step = 0; step < steps; step ++ )
        {
            Execute( studio, "undo" );
        }

        Check( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == original, "One Undo did not restore the source" );
        studio.CloseTestSession();
    }

    private const string EndnoteSource = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Notes</title></head><body><p>Lead paragraph</p></body></html>";

    private void FootnoteRemovalChecks()
    {
        Test( "Remove footnote confirms and deletes the reference with its only note body and restores both on Undo",
            () =>
        {
            const string source = "<html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops'><head><title>Notes</title></head><body>"
                + "<p>Lead<a id='ref' epub:type='noteref' href='#note'>Mark7</a> after</p><aside id='note' epub:type='footnote'><p>Gone body</p>"
                + "<a epub:type='backlink' href='#ref'>back</a></aside></body></html>";
            CheckContentRemovalConfirmation( source, "Mark7", "footnote-remove", "StudioRemoveFootnoteDialog", RichContentText.RibbonRemoveFootnote, "Lead after" );
        } );

        Test( "Renumber footnotes previews reading-order labels, cancels without edits and renumbers references and backlinks in one Undo step",
            () =>
        {
            const string source = "<html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops'><head><title>Notes</title></head><body>"
                + "<p>A<a id='r1' epub:type='noteref' href='#n1'>4</a> B<a id='r2' epub:type='noteref' href='#n2'>8</a></p>"
                + "<aside id='n1' epub:type='footnote'><p>One</p><a epub:type='backlink' href='#r1'>4</a></aside>"
                + "<aside id='n2' epub:type='footnote'><p>Two</p><a epub:type='backlink' href='#r2'>8</a></aside></body></html>";
            var studio = OpenRevisionSource( source );
            var original = studio.Session.Project.After!.GetDocumentSource( "book.xhtml" );
            FootnoteNumberingPreview? shown = null;
            studio.DialogAnswers.FootnoteNumbering = preview =>
            {
                shown = preview( new HashSet<string>() );
                return Task.FromResult<ImmutableHashSet<string>?>( null );
            };
            Execute( studio, "footnote-renumber" );
            Check( shown is { Changed: 2 } && shown.Labels.Select( label => label.Proposed ).SequenceEqual( [ "1", "2" ] )
                && studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == original,
                "Cancelling renumbered or the preview was wrong" );

            studio.DialogAnswers.FootnoteNumbering = _ => Task.FromResult<ImmutableHashSet<string>?>( [] );
            Execute( studio, "footnote-renumber" );
            var renumbered = studio.Session.Project.After!.GetDocumentSource( "book.xhtml" );
            Check( renumbered.Contains( "href='#n1'>1</a>" ) && renumbered.Contains( "href='#n2'>2</a>" ) && renumbered.Contains( "href='#r1'>1</a>" ) && renumbered.Contains( "href='#r2'>2</a>" )
                && studio.GlobalStatus.Text == UiText.Format( RichContentText.FootnotesRenumbered, 1 ),
                "References and backlinks were not renumbered together: " + studio.GlobalStatus.Text );
            UndoRestoresSource( studio, original );
        } );

        Test( "Insert endnote offers the endnote document, cancels without edits and adds a linked endnote body in one Undo step",
            () =>
        {
            var ( studio, code, original ) = OpenSourceAt( EndnoteSource, "paragraph", 0 );
            SourceFootnoteTarget? offered = null;
            studio.DialogAnswers.Footnote = ( target, _ ) =>
            {
                offered = target;
                return Task.FromResult<FootnoteEdit?>( null );
            };
            Execute( studio, "insert-endnote" );
            Check( offered is { Existing: false, NotePath: "book.xhtml" } && code.Text == original, "The endnote target was wrong or cancelling changed the source" );

            studio.DialogAnswers.Footnote = ( _, _ ) => Task.FromResult<FootnoteEdit?>( new( "1", "End body" ) );
            Execute( studio, "insert-endnote" );
            Check( code.Text.Contains( "epub:type=\"endnote\"" ) && code.Text.Contains( "End body" ) && code.Text.Contains( "epub:type=\"noteref\"" ), "The endnote was not inserted: " + code.Text );
            UndoRestoresSource( studio, original );
        } );
    }
}
