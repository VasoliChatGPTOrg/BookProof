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
    }
}
