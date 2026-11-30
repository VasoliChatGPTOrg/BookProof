internal sealed partial class GuiSuite
{
    private const string ProofingPanelSource = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Panel</title></head><body><p>Lead paragraph</p></body></html>";

    private void TypographyProofingChecks()
    {
        Test( "Typography proofing lists only language-aware typography findings without changing text and navigates to the exact range",
            () =>
        {
            const string source = "<html xmlns='http://www.w3.org/1999/xhtml' lang='sr-Latn'><head><title>Proof</title></head><body><p>Rekao je \"zdravo\" , zar ne</p></body></html>";
            var studio = OpenRevisionSource( source );
            var candidates = ReadProofingCandidates( studio, "proof-typography" );
            Check( candidates.Select( candidate => candidate.Suggestion?.After ).SequenceEqual( [ "„", "“", "" ] ) && candidates.All( candidate => candidate.OcrArtifact is null )
                && studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == source,
                "The typography findings were wrong or the text changed" );
            Execute( studio, "proof-issue-next" );
            Check( studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].SelectedText == "\"", "The first finding's exact range was not selected" );
            studio.CloseTestSession();
        } );

        Test( "Source panel shares the active live buffer and caret, keeps an invalid draft and leaves the main view when hidden",
            () =>
        {
            var ( studio, code, original ) = OpenSourceAt( ProofingPanelSource, "Lead", 0 );
            Execute( studio, "panel-source" );
            var panel = studio.SourcePanelEditor;
            Dispatcher.UIThread.RunJobs();
            Check( panel.Text == original && studio.ToolDock is { } dock && !dock.IsHidden( "source" ), "The source panel did not show the active resource" );
            panel.CaretOffset = original.IndexOf( "paragraph", StringComparison.Ordinal );
            Dispatcher.UIThread.RunJobs();
            Check( code.CaretOffset == panel.CaretOffset, "The main code view did not follow the panel caret" );

            panel.Text = "<html";
            Dispatcher.UIThread.RunJobs();
            var buffer = studio.Session.FindBuffer( BookSide.Revision, "book.xhtml" )!;
            Check( buffer.Draft == "<html" && buffer.Error is not null, "The invalid draft did not reach the shared buffer" );
            Execute( studio, "panel-source" );
            Dispatcher.UIThread.RunJobs();
            Check( studio.ToolDock!.IsHidden( "source" ) && buffer.Draft == "<html" && studio.State.ActivePath == "book.xhtml", "Hiding the panel changed the draft or the main view" );
            studio.CloseTestSession();
        } );
    }
}
