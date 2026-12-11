using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.Print;

namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    // A Serbian Cyrillic chapter with typographic punctuation, an unambiguous and an ambiguous scene break marker (#690).
    private const string PreparedChapter = "<p>„Ноћ је била тамна…“</p>\n<p>* * *</p>\n<p>The story goes on.</p>\n<p>~</p>\n<p>The end of the story.</p>";

    private async Task PrintPreparationChecks()
    {
        // Issue #690 (transferred #451/#452 acceptance: "output-only by default", "structure/output application ... output-copy
        // pipeline; keep originals untouched"; #452 "use evidence and context rather than unconditional guess"): the print applies
        // the profile's punctuation style, Serbian transliteration and heuristics to the output copy only, applies unattended only
        // the heuristic proposals of high confidence, says how many it left for the review, and leaves the book unchanged.
        await Test( "Print applies the profile's normalizations and confident heuristics to the output copy only and reports what it left for review",
            async () =>
            {
                var book = await PrintBodyBook( "", "", PreparedChapter, "sr" );
                var before = ResourceBytes( book );
                var profile = PrintProfileStating( ( "punctuation", "plain-punctuation" ), ( "transliterate", "serbian-cyrillic-latin" ), ( "heuristics", true ),
                    ( "sceneReplacement", "⁂" ) );
                var prepared = await PrintPreparation.PrepareAsync( BookSnapshot.Capture( book ), profile );
                Check( prepared.Book.TryGetResource( "OEBPS/glava.xhtml", out var bytes ) && Book.Decode( bytes ) is var chapter
                    && chapter.Contains( "<p>\"Noć je bila tamna...\"</p>", StringComparison.Ordinal ) && chapter.Contains( "<p>⁂</p>", StringComparison.Ordinal )
                    && chapter.Contains( "<p>~</p>", StringComparison.Ordinal ) && prepared.LeftForReview > 0 && prepared.Applied >= 3 && prepared.Refusals.IsEmpty,
                    "The output copy was not normalized, or a weak heuristic proposal was applied unattended: " + Book.Decode( bytes ) );
                Check( await PrintPreparation.PrepareAsync( BookSnapshot.Capture( book ), PrintProfileStating() ) is { Applied: 0, LeftForReview: 0 } untouched
                    && untouched.Book.TryGetResource( "OEBPS/glava.xhtml", out var kept ) && kept.SequenceEqual( before[ "OEBPS/glava.xhtml" ] ),
                    "A profile without preparation steps changed the output copy" );

                // Owner decision of 2026-12-10 on #690: the output copy gets typed indents as a direct formatting class, never inline.
                var indented = await PrintBodyBook( "", "", "<p>&#160;&#160;&#160;&#160;One line.</p>\n<p>&#160;&#160;&#160;&#160;Another line.</p>", "sr" );
                var indentedBefore = ResourceBytes( indented );
                var copy = await PrintPreparation.PrepareAsync( BookSnapshot.Capture( indented ), PrintProfileStating( ( "heuristics", true ) ) );
                Check( copy.Book.TryGetResource( "OEBPS/glava.xhtml", out var indentedBytes ) && Book.Decode( indentedBytes ) is var indentedChapter
                    && !indentedChapter.Contains( "&#160;", StringComparison.Ordinal ) && !indentedChapter.Contains( " style=", StringComparison.Ordinal )
                    && indentedChapter.Split( "<p class=" ).Length == 3 && copy.Book.TryGetResource( "OEBPS/Styles/bookproof-overrides.css", out var css )
                    && Book.Decode( css ).Contains( "text-indent: 1em", StringComparison.Ordinal ) && copy.Refusals.IsEmpty && PrintLeftBook( indented, indentedBefore ),
                    "The output copy did not give typed indents a direct formatting class, or changed the book: " + Book.Decode( indentedBytes ) );

                var output = await PrintOnA6( book, profile );
                Check( output.Layout.Findings.Any( finding => finding.Kind == PrintFindingKind.PreparationLeftForReview
                        && finding.Message == ErrorText.Format( ErrorText.PrintPreparationLeftForReview, prepared.LeftForReview ) )
                    && string.Join( " ", PdfPageTexts( output ) ).Contains( "Noć je bila tamna", StringComparison.Ordinal ) && PrintLeftBook( book, before ),
                    "The print did not use the prepared copy, did not report what it left for review, or changed the book" );
            } );
    }
}
