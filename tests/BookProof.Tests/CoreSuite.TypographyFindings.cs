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
        // Issue #464: the selected finding shows its exact range with its context, so the reader sees the text around it and
        // where it stands in the source.
        await Test( "A proofing finding's context is the reader's text around its exact range, without markup or cut tags, with its line and column",
            () =>
        {
            const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>T</title></head><body>\n<p>Prvi pasus.</p>\n<p>Ovo je <b>pogresna</b> rec &amp; kraj.</p></body></html>";
            var offset = source.IndexOf( "pogresna", StringComparison.Ordinal );
            var context = ProofingFindingContext.Of( source, new( offset, "pogresna".Length ) );
            Check( context is { Match: "pogresna", Line: 3 } && context.Column == offset - source.LastIndexOf( '\n', offset ),
                $"The finding was not located: {context}" );
            Check( context!.Before.EndsWith( "Prvi pasus. Ovo je ", StringComparison.Ordinal ) && context.After.StartsWith( " rec & kraj. ", StringComparison.Ordinal ),
                $"The context kept markup or lost the block boundary: '{context.Before}' '{context.After}'" );

            var padded = "<p>" + new string( 'a', 500 ) + " <span class='x'>" + new string( 'b', 500 ) + " cilj " + new string( 'c', 500 ) + "</span></p>";
            var far = ProofingFindingContext.Of( padded, new( padded.IndexOf( "cilj", StringComparison.Ordinal ), 4 ) );
            Check( far is { Before.Length: ProofingFindingContext.ContextCharacters, After.Length: ProofingFindingContext.ContextCharacters }
                && !far.Before.Contains( '<' ) && !far.After.Contains( '<' ) && !far.Before.Contains( '>' ),
                "A long context was not limited or kept a tag the window cut" );

            // The source window before the finding starts inside the first tag's attributes.
            var cut = "<p class='lead'>" + new string( 'x', 370 ) + "</p><p>meta</p>";
            var inside = ProofingFindingContext.Of( cut, new( cut.IndexOf( "meta", StringComparison.Ordinal ), 4 ) );
            Check( inside is { Match: "meta" } && !inside.Before.Contains( "lead" ), "The context read the attributes of a tag the window cut through" );

            Check( ProofingFindingContext.Of( source, new( source.Length - 2, 3 ) ) is null && ProofingFindingContext.Of( source, new( - 1, 1 ) ) is null,
                "A range outside the source produced a context" );
            return Task.CompletedTask;
        } );
    }
}
