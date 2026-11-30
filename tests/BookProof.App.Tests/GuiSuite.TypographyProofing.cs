internal sealed partial class GuiSuite
{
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
    }
}
