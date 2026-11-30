internal sealed partial class CoreSuite
{
    private async Task TypographyFindingChecks()
    {
        await Test( "Typography findings follow the text language, skip markup and code, keep the exact source range and become stale after an edit",
            () =>
        {
            const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>\"T\"</title></head><body>"
                + "<p lang='sr-Latn'>Rekao je \"zdravo\" , zar ne...</p><p lang='en'>It's \"fine\" - really  done.</p>"
                + "<p lang='fr'>Bonjour: oui !</p><pre>\"raw\"  ...</pre><!-- \"note\" --><p class=\"a\">x</p></body></html>";
            var findings = TypographyCheck.Check( "book.xhtml", source ).ToArray();
            string Rules() => string.Join( " | ", findings.Select( finding => $"{finding.Rule}:{finding.Text}>{finding.Suggestion}@{finding.Language}" ) );
            Check( findings.Where( finding => finding.Language == "sr-Latn" ).Select( finding => ( finding.Rule, finding.Suggestion ) ).SequenceEqual( [
                ( ProofingRule.StraightDoubleQuote, "„" ), ( ProofingRule.StraightDoubleQuote, "“" ), ( ProofingRule.SpaceBeforePunctuation, "" ), ( ProofingRule.ThreeDots, "…" ) ] ),
                "Serbian findings were wrong: " + Rules() );
            Check( findings.Where( finding => finding.Language == "en" ).Select( finding => finding.Rule ).SequenceEqual( [
                ProofingRule.StraightApostrophe, ProofingRule.StraightDoubleQuote, ProofingRule.StraightDoubleQuote, ProofingRule.HyphenAsDash, ProofingRule.DoubleSpace ] ),
                "English findings were wrong: " + Rules() );
            Check( findings.Where( finding => finding.Language == "fr" ).All( finding => finding.Rule == ProofingRule.MissingHardSpace ) && findings.Count( finding => finding.Language == "fr" ) == 2,
                "French hard spaces were not reported: " + Rules() );
            Check( findings.All( finding => source.Substring( finding.Start, finding.Length ) == finding.Text && finding.IsCurrent( source ) ) && !findings.Any( finding => finding.Text.Contains( "raw" ) ),
                "A finding pointed outside its text or read preformatted text" );
            Check( !findings[ 0 ].IsCurrent( source.Replace( "Rekao", "Kazao" ) ), "A finding stayed current after its source changed" );
            return Task.CompletedTask;
        } );
    }
}
