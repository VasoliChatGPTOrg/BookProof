using System.Collections.Immutable;
using Vipl.BookProof.Core;
using Xunit;

namespace Vipl.BookProof.Review.Tests;

// #650 and #667. Preserve the original CoreSuite.ChangeClassification cases and assertions with their owner.
public sealed partial class ReviewSuite
{
    /// <summary>The observations between two one-chapter books whose texts match, after checking that no editable text hunk appeared.</summary>
    private static async Task<ImmutableArray<ComparisonObservation>> MatchedTextObservations( string before, string after, string unchangedMessage )
    {
        var comparison = ComparisonEngine.Compare( await ChapterBook( ( "chapter.xhtml", before ) ), await ChapterBook( ( "chapter.xhtml", after ) ), new(), ct: TestContext.Current.CancellationToken );
        Assert.True( comparison.Changes.Count == 0, unchangedMessage );
        return ComparisonClassifier.Classify( comparison, ct: TestContext.Current.CancellationToken ).Observations;
    }

    /// <summary>Checks that matched text crosses exactly one paragraph break, observed as the expected merge or split and never as the other.</summary>
    private static void CheckParagraphBreak( ImmutableArray<ComparisonObservation> rows, ChangeEvidence expected )
    {
        var other = expected == ChangeEvidence.ParagraphMerged ? ChangeEvidence.ParagraphSplit : ChangeEvidence.ParagraphMerged;
        Assert.True( rows.Count( row => row.Evidence == expected ) == 1
            && rows.All( row => row.Evidence != other ), $"The matched paragraph break was not observed as {expected}" );
    }

    [ Fact( DisplayName = "Text type evidence distinguishes punctuation and possible omitted words without inferring OCR correctness" ) ]
    public void ClassifiesTextEvidence()
    {
        ( string Before, string After, ChangeAspect Aspect, bool Suggested )[] cases = [ ( ".", "!", ChangeAspect.Punctuation, false ),
            ( "", "“”,", ChangeAspect.Punctuation, false ),
            ( "", "𐐀word", ChangeAspect.MissingWords, true ),
            ( "lost words", "", ChangeAspect.MissingWords, true ),
            ( "read", "lead", ChangeAspect.Text, false ),
            ( "+", "−", ChangeAspect.Text, false ),
            ( "😀", "😃", ChangeAspect.Text, false ),
            ( " ", "\n", ChangeAspect.Text, false ) ];
        foreach ( var item in cases )
        {
            var change = new TextChange( 1, 0, item.Before.Length, 0, item.After.Length, item.Before, item.After, "type" );
            Assert.True( change.Assessment.Aspect == item.Aspect, "The changed text was assigned the wrong observation type" );
            Assert.True( change.Assessment.Suggested == item.Suggested, "A possible omission was presented as an observed error" );
        }
    }

    [ Fact( DisplayName = "Matched text exposes a paragraph boundary and partial-word inline formatting without adding editable text hunks" ) ]
    public async Task DistinguishesParagraphBoundaries()
    {
        var rows = await MatchedTextObservations( "<p><b>ab</b>c one two</p>", "<p>a<b>bc</b> one</p><p>two</p>", "Formatting or paragraph structure changed the semantic text queue" );
        Assert.True( rows.Count( row => row.Evidence == ChangeEvidence.InlineFormatting ) == 1, "Partial-word formatting coverage was lost" );
        CheckParagraphBreak( rows, ChangeEvidence.ParagraphSplit );
        foreach ( var source in rows.SelectMany( row => new[] { row.Original, row.Revision } ).OfType<InspectionSource>() )
        {
            Assert.True( source.Offset is { } start && source.Text[ start ] == '<', "Evidence navigation did not capture an exact source owner" );
        }
    }

    [ Fact( DisplayName = "Merged paragraphs and moved or missing printed page breaks are break changes of their own kinds, never text changes" ) ]
    public async Task TracksPageBreaks()
    {
        var rows = await MatchedTextObservations( "<p>Alpha beta<span id='p5' role='doc-pagebreak' aria-label='5'></span> gamma delta.</p><p>Epsilon zeta.</p><p><span id='p6' role='doc-pagebreak' aria-label='6'></span>Eta theta.</p>", "<p>Alpha beta gamma<span id='p5' role='doc-pagebreak' aria-label='5'></span> delta. Epsilon zeta.</p><p>Eta theta.</p>", "Paragraph or page breaks changed the semantic text queue" );
        CheckParagraphBreak( rows, ChangeEvidence.ParagraphMerged );
        var pages = rows.Where( row => row.Aspect == ChangeAspect.PageBreak ).ToArray();
        Assert.True( pages.Any( row => row.Evidence == ChangeEvidence.PageBreakMoved
            && row.Finding?.Value.Contains( '5' ) == true )
            && pages.Any( row => row is { Evidence: ChangeEvidence.PageBreakMissing, Finding.Value: "6" } )
            && pages.All( row => row.Suggested ),
            "The moved and missing printed page breaks were not observed: " + string.Join( "; ", pages.Select( row => $"{row.Evidence} {row.Excerpt}" ) ) );
        Assert.True( rows.All( row => row.Aspect != ChangeAspect.Semantic
            || row.Finding?.Name.Contains( "page", StringComparison.OrdinalIgnoreCase ) != true ), "A printed page break finding stayed among semantic changes" );
    }

    [ Fact( DisplayName = "Declared styles language link targets and semantic block roles are reported with reviewable evidence" ) ]
    public async Task RecordsSemanticChanges()
    {
        var rows = await MatchedTextObservations( "<p class='first' style='color:red' lang='en'><b>word</b> <a href='#old'>link</a></p>", "<h2 class='second' style='color:blue' lang='sr'><strong>word</strong> <a href='#new'>link</a></h2>", "Source roles were mixed into editable text differences" );
        Assert.True( rows.Any( row => row.Evidence == ChangeEvidence.StyleDeclarations ), "Class or inline style declarations were not observed" );
        Assert.True( rows.Any( row => row is { Evidence: ChangeEvidence.BlockRole, Suggested: false } ), "A changed block role was not observed" );
        Assert.True( rows.Any( row => row is { Evidence: ChangeEvidence.InlineSemantics, Suggested: true } ), "Semantic source matching did not require review" );
        Assert.True( rows.All( row => row.Evidence != ChangeEvidence.InlineFormatting ), "Equivalent bold coverage was incorrectly described as a formatting change" );
    }

    // Introduced by a7b761e0 "Explain comparison types with reviewable source evidence" (no issue cited): inert
    // wrappers, class order, source wrapping, renamed files and spine splits invent no text or paragraph evidence.
    [ Fact( DisplayName = "Inert wrappers class ordering source wrapping renamed files and spine splits do not invent text or paragraph evidence" ) ]
    public async Task IgnoresInertWrappers()
    {
        var before = await ChapterBook( ( "whole.xhtml", "<p class='alpha beta'><span>a</span>bc one two three</p>" ) );
        var after = await ChapterBook( ( "renamed.xhtml", "<p class='beta alpha'>abc\n one</p>" ), ( "part.xhtml", "<p class='alpha beta'>two three</p>" ) );
        var comparison = ComparisonEngine.Compare( before, after, new(), ct: TestContext.Current.CancellationToken );
        Assert.True( comparison.Changes.Count == 0, "Source wrapping or splitting changed the semantic comparison" );
        var rows = ComparisonClassifier.Classify( comparison, ct: TestContext.Current.CancellationToken ).Observations;
        Assert.True( rows.Length == 0, "Inert wrappers, class order or a resource boundary invented an observation" );
    }

    // Introduced by a7b761e0 "Explain comparison types with reviewable source evidence" (no issue cited): a CSS or
    // embedded stylesheet change is observed as a source change, never claimed as a computed visual error.
    [ Fact( DisplayName = "CSS and embedded stylesheet observations name source changes without claiming a computed visual error" ) ]
    public async Task LocatesStylesheetChanges()
    {
        var ( before, after ) = await ChapterPair( "<style>p { color:red }</style><p>Same text</p>", "<style>p { color:blue }</style><p>Same text</p>" );
        before.Resources[ "style.css" ] = [ .. "p { margin:0 }"u8 ];
        after.Resources[ "style.css" ] = [ .. "p { margin: 0 }"u8 ];
        var comparison = ComparisonEngine.Compare( before, after, new(), ct: TestContext.Current.CancellationToken );
        var rows = ComparisonClassifier.Classify( comparison, ct: TestContext.Current.CancellationToken ).Observations;
        Assert.True( comparison.Changes.Count == 0, "Stylesheet bytes became an editable text hunk" );
        Assert.True( rows.Count( row => row.Evidence == ChangeEvidence.StylesheetSource ) == 1, "The CSS source change was not observed" );
        Assert.True( rows.Count( row => row.Evidence == ChangeEvidence.EmbeddedStyleSource ) == 1, "The embedded CSS source change was not observed" );
    }

    // Introduced by a7b761e0 "Explain comparison types with reviewable source evidence" (no issue cited): semantic
    // audit observations keep immutable source snapshots and are explicitly review suggestions.
    [ Fact( DisplayName = "Semantic audit observations retain immutable source snapshots and are explicitly review suggestions" ) ]
    public async Task PreservesEvidenceSnapshots()
    {
        var before = await LoadSourceSample( "original.html" );
        var after = await LoadSourceSample( "revision.epub" );
        var original = before.OriginalContent;
        var comparison = ComparisonEngine.Compare( before, after, new(), ct: TestContext.Current.CancellationToken );
        var rows = ComparisonClassifier.Classify( comparison, ct: TestContext.Current.CancellationToken ).Observations;
        var findings = rows.Where( row => row.Evidence == ChangeEvidence.SemanticFinding ).ToArray();
        Assert.True( findings.Length > 0
            && findings.All( row => row is { Suggested: true, Finding: not null } ), "Semantic audit matches were promoted to certain errors" );
        var captured = rows.Select( row => row.Revision ).OfType<InspectionSource>().First( source => source.Offset.HasValue
            && after.FindDocument( source.Path ) is not null );
        var sourceText = captured.Text;
        after.FindDocument( captured.Path )!.Edit( dom => dom.Body!.TextContent = "Later content" );
        Assert.True( captured.Text == sourceText, "Later content replaced the captured evidence source" );
        Assert.True( before.OriginalContent.SequenceEqual( original ), "Classification changed the Original bytes" );
    }

    // Introduced by a7b761e0 "Explain comparison types with reviewable source evidence" (no issue cited): cancelled
    // type analysis returns no partial evidence.
    [ Fact( DisplayName = "Cancelled type analysis returns no partial evidence" ) ]
    public async Task CancelsClassification()
    {
        var book = await ChapterBook( ( "chapter.xhtml", "<p>Unchanged text</p>" ) );
        var comparison = ComparisonEngine.Compare( book, book, new(), ct: TestContext.Current.CancellationToken );
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        try
        {
            ComparisonClassifier.Classify( comparison, cancellation.Token );
            Assert.Fail( "Cancelled analysis returned a report" );
        }
        catch ( OperationCanceledException )
        {
        }
    }

    // Introduced by a7b761e0 "Explain comparison types with reviewable source evidence" (no issue cited): asynchronous
    // type analysis reads the books it captured, so later DOM edits do not change its evidence.
    // Issue #501 (TD-54): the original book is not read, so it is a discard.
    [ Fact( DisplayName = "Asynchronous type analysis retains captured book inputs while later DOM edits continue" ) ]
    public async Task CapturesInputs()
    {
        var ( _, after, comparison ) = await ComparedChapters( "<p>Old wording</p>", "<p>New wording</p>" );
        var captured = after.GetDocumentSource( "chapter.xhtml" );
        var pending = ComparisonClassifier.DescribeAsync( comparison, ct: TestContext.Current.CancellationToken );
        after.Documents.Single().Edit( dom => dom.Body!.TextContent = "Later edit" );
        var report = await pending;
        Assert.True( report.Observations.First().Revision?.Text == captured, "The worker read a later live DOM instead of its immutable input" );
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        try
        {
            await ComparisonClassifier.DescribeAsync( comparison, cancellation.Token );
            Assert.Fail( "Cancelled asynchronous analysis returned a report" );
        }
        catch ( OperationCanceledException )
        {
        }
    }
}
