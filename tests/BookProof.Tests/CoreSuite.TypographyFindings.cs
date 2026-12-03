namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private const string TypographySource = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>\"T\"</title></head><body>"
        + "<p lang='sr-Latn'>Rekao je \"zdravo\" , zar ne...</p><p lang='en'>It's \"fine\" - really  done.</p>"
        + "<p lang='fr'>Bonjour: oui !</p><pre>\"raw\"  ...</pre><!-- \"note\" --><p class=\"a\">x</p></body></html>";

    private async Task TypographyFindingChecks()
    {
        await Test( "Typography proofing follows the text language, skips markup and code, keeps exact ranges and proposes changes without applying them",
            () =>
        {
            var changes = TypographyCheck.Check( TypographySource, 0, TypographySource.Length ).ToArray();
            string Listed() => string.Join( " | ", changes.Select( change => $"{change.Description}:{change.Before}>{change.After}" ) );
            Check( changes.Take( 4 ).Select( change => change.After ).SequenceEqual( [ "„", "“", "", "…" ] ), "Serbian findings were wrong: " + Listed() );
            Check( changes.Skip( 4 ).Take( 5 ).Select( change => change.After ).SequenceEqual( [ "’", "“", "”", " – ", " " ] ),
                "English findings were wrong: " + Listed() );
            Check( changes.Skip( 9 ).Select( change => change.Description ).SequenceEqual( [ Vipl.BookProof.Core.Localization.ErrorText.TypographyMissingHardSpace, Vipl.BookProof.Core.Localization.ErrorText.TypographyMissingHardSpace ] ),
                "French hard spaces were not reported: " + Listed() );
            Check( changes.All( change => TypographySource.Substring( change.Start, change.Length ) == change.Before ) && !changes.Any( change => change.Before.Contains( "raw" ) ),
                "A finding pointed outside its text or read preformatted text" );

            var paragraph = TypographySource.IndexOf( "<p lang='en'>", StringComparison.Ordinal );
            var scoped = ProofingRun.Inspect( "book.xhtml", TypographySource, paragraph, paragraph + 60, null, new( CheckOcr: false ) );
            Check( scoped.Length > 0 && scoped.All( finding => finding.Language == "en" && finding.Suggestion is not null && finding.Range.Offset >= paragraph ),
                "The proofing run did not report scoped typography findings with their language" );
            return Task.CompletedTask;
        } );
    }
}
