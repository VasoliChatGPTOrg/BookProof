internal sealed partial class GuiSuite
{
    private void FootnoteRemovalChecks()
    {
        Test( "Remove footnote confirms and deletes the reference with its only note body and restores both on Undo",
            () =>
        {
            const string source = "<html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops'><head><title>Notes</title></head><body>"
                + "<p>Lead<a id='ref' epub:type='noteref' href='#note'>Mark7</a> after</p><aside id='note' epub:type='footnote'><p>Gone body</p>"
                + "<a epub:type='backlink' href='#ref'>back</a></aside></body></html>";
            CheckContentRemovalConfirmation( source, "Mark7", "footnote-remove", "StudioRemoveFootnoteDialog", UiText.RibbonRemoveFootnote, "Lead after" );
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
                && studio.GlobalStatus.Text == UiText.Format( UiText.FootnotesRenumbered, 1 ),
                "References and backlinks were not renumbered together: " + studio.GlobalStatus.Text );
            Execute( studio, "undo" );
            Check( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == original, "One Undo did not restore the labels" );
            studio.CloseTestSession();
        } );
    }
}
