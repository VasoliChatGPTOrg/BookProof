using System.Collections.Immutable;
using Vipl.BookProof.Core;
using Vipl.BookProof.Core.Localization;

namespace Vipl.BookProof.Proofing.Tests;

// #650 and #667. Preserve the original CoreSuite.TypographyFindingChecks cases and assertions with their owner.
internal sealed partial class ProofingSuite
{
    private const string TypographySource = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>\"T\"</title></head><body>"
        + "<p lang='sr-Latn'>Rekao je \"zdravo\" , zar ne...</p><p lang='en'>It's \"fine\" - really  done.</p>"
        + "<p lang='fr'>Bonjour: oui !</p><pre>\"raw\"  ...</pre><!-- \"note\" --><p class=\"a\">x</p></body></html>";

    private static Task RefuseOverlappingProofingReplacements()
    {
        var source = XhtmlSource( "<p>First ﬀ.</p>" );
        var diagnostics = ProofingRun.Inspect( "book.xhtml", source, 0, source.Length, "en", new() );
        var sources = new Dictionary<string, string>
        {
            [ "book.xhtml" ] = source
        };
        try
        {
            ProofingRun.PrepareReplacements( sources, [ diagnostics.Single(), diagnostics.Single() ] );
            throw new CheckFailedException( "Overlapping proofing suggestions were accepted" );
        }
        catch ( BookOperationRefusedException )
        {
            Check( sources[ "book.xhtml" ] == source );
        }
        return Task.CompletedTask;
    }

    private async Task TypographyFindingChecks()
    {
        // Issue #315 (replace-all-proof): matching proofing findings are replaced together, and overlapping suggestions are
        // refused before any edit is applied.
        await Test( "Batch proofing replacement refuses overlapping suggestions before applying edits", RefuseOverlappingProofingReplacements );
        await Test( "Typography proofing follows the text language, skips markup and code, keeps exact ranges and proposes changes without applying them",
            () =>
            {
                var changes = TypographyCheck.Check( TypographySource, 0, TypographySource.Length ).ToArray();
                Check( changes.Take( 4 ).Select( change => change.After ).SequenceEqual( [ "„", "“", "", "…" ] ), "Serbian findings were wrong: " + ListedChanges() );
                Check( changes.Skip( 4 ).Take( 5 ).Select( change => change.After ).SequenceEqual( [ "’", "“", "”", " – ", " " ] ),
                    "English findings were wrong: " + ListedChanges() );
                Check( changes.Skip( 9 ).Select( change => change.Description ).SequenceEqual( [ ErrorText.TypographyMissingHardSpace, ErrorText.TypographyMissingHardSpace ] ),
                    "French hard spaces were not reported: " + ListedChanges() );
                Check( changes.All( change => TypographySource.Substring( change.Start, change.Length ) == change.Before ) && !changes.Any( change => change.Before.Contains( "raw" ) ),
                    "A finding pointed outside its text or read preformatted text" );

                var paragraph = TypographySource.IndexOf( "<p lang='en'>", StringComparison.Ordinal );
                var scoped = ProofingRun.Inspect( "book.xhtml", TypographySource, paragraph, paragraph + 60, null, new( CheckOcr: false ) );
                Check( scoped.Length > 0 && scoped.All( finding => finding is { Language: "en", Suggestion: not null } && finding.Range.Offset >= paragraph ),
                    "The proofing run did not report scoped typography findings with their language" );
                return Task.CompletedTask;
                string ListedChanges() => string.Join( " | ", changes.Select( change => $"{change.Description}:{change.Before}>{change.After}" ) );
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
        // Issue #464 (a choice of several suggestions): an unknown word offers every close dictionary word, so the reader can
        // pick the right one instead of the first; the choice keeps the exact range and a finding found again stays equal.
        await Test( "A misspelling offers its dictionary's close words in its own casing, at most five, and applies the one chosen",
            () =>
            {
                const string source = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>T</title></head><body><p>Teh end, xyzzy.</p></body></html>";
                string[] words = [ "tea", "tee", "ten", "the", "eh", "tech", "end" ];
                var lexicons = new SpellingLexicons( [ new ProofingDictionaryImport( "en", "utf-8", words.Length, 0, [ .. words.Select( word => ProofingTerm.Create( "en", word ) ) ] ) ] );
                ProofingSettings settings = new( CheckOcr: false, CheckGrammar: false, CheckTypography: false );
                var findings = Inspect();
                Check( findings is [ _, { MatchText: "xyzzy", Suggestion: null, Replacements.IsEmpty: true } ],
                    "A word without close dictionary words offered a replacement" );
                var finding = findings[ 0 ];
                Check( finding.Replacements.SequenceEqual( [ "Tea", "Tee", "Ten", "The", "Eh" ] ) && finding.Replacements.Length == SpellingLexicons.MaximumSuggestions,
                    "The suggestions were not the close words of the same length first, in the word's casing: " + string.Join( ", ", finding.Replacements ) );
                Check( finding.Equals( Inspect()[ 0 ] ) && finding.GetHashCode() == Inspect()[ 0 ].GetHashCode(), "A finding found again did not equal the first" );

                var chosen = finding.WithReplacement( "The" );
                Check( chosen.Suggestion is { After: "The", Before: "Teh" } && chosen.Range == finding.Range && chosen.Replacements.SequenceEqual( [ "The", "Tea", "Tee", "Ten", "Eh" ] )
                       && !chosen.Equals( finding ),
                    "Choosing a suggestion changed its range or lost the other choices" );
                var files = ProofingRun.PrepareReplacements( new Dictionary<string, string>
                {
                    [ "book.xhtml" ] = source
                }, [ chosen ] );
                Check( files.Single().After == source.Replace( "Teh end", "The end", StringComparison.Ordinal ), "The chosen suggestion was not the one applied" );
                Check( Throws<ArgumentException>( () => finding.WithReplacement( "Tech" ) ), "A replacement the finding does not offer was applied" );
                Check( Throws<OperationCanceledException>( () => ProofingRun.Inspect( "book.xhtml", source, 0, source.Length, "en", settings, new( lexicons ), new CancellationToken( true ) ) ),
                    "A cancelled check went on" );
                return Task.CompletedTask;
                ImmutableArray<ProofingDiagnostic> Inspect() => ProofingRun.Inspect( "book.xhtml", source, 0, source.Length, "en", settings, new( lexicons ) );
            } );
    }
}
