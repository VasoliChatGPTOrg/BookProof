namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    /// <summary>The observations between two one-chapter books whose texts match, after checking that no editable text hunk appeared.</summary>
    private static async Task<ImmutableArray<ComparisonObservation>> MatchedTextObservations( string before, string after, string unchangedMessage )
    {
        var comparison = ComparisonEngine.Compare( await ChapterBook( ( "chapter.xhtml", before ) ).ConfigureAwait( false ), await ChapterBook( ( "chapter.xhtml", after ) ).ConfigureAwait( false ), new() );
        Check( comparison.Changes.Count == 0, unchangedMessage );
        return ComparisonClassifier.Classify( comparison ).Observations;
    }

    /// <summary>Checks that matched text crosses exactly one paragraph break, observed as the expected merge or split and never as the other.</summary>
    private static void CheckParagraphBreak( ImmutableArray<ComparisonObservation> rows, ChangeEvidence expected )
    {
        var other = expected == ChangeEvidence.ParagraphMerged ? ChangeEvidence.ParagraphSplit : ChangeEvidence.ParagraphMerged;
        Check( rows.Count( row => row.Evidence == expected ) == 1 && rows.All( row => row.Evidence != other ), $"The matched paragraph break was not observed as {expected}" );
    }

    private async Task ChangeClassification()
    {
        await Test( "Text type evidence distinguishes punctuation and possible omitted words without inferring OCR correctness",
            () =>
            {
                ( string Before, string After, ChangeAspect Aspect, bool Suggested )[] cases =
                [
                    ( ".", "!", ChangeAspect.Punctuation, false ),
                    ( "", "“”,", ChangeAspect.Punctuation, false ),
                    ( "", "𐐀word", ChangeAspect.MissingWords, true ),
                    ( "lost words", "", ChangeAspect.MissingWords, true ),
                    ( "read", "lead", ChangeAspect.Text, false ),
                    ( "+", "−", ChangeAspect.Text, false ),
                    ( "😀", "😃", ChangeAspect.Text, false ),
                    ( " ", "\n", ChangeAspect.Text, false )
                ];
                foreach ( var item in cases )
                {
                    var change = new TextChange( 1, 0, item.Before.Length, 0, item.After.Length, item.Before, item.After, "type" );
                    Check( change.Assessment.Aspect == item.Aspect, "The changed text was assigned the wrong observation type" );
                    Check( change.Assessment.Suggested == item.Suggested, "A possible omission was presented as an observed error" );
                }

                return Task.CompletedTask;
            } ).ConfigureAwait( false );

        await Test( "Matched text exposes a paragraph boundary and partial-word inline formatting without adding editable text hunks",
            async () =>
            {
                var rows = await MatchedTextObservations( "<p><b>ab</b>c one two</p>", "<p>a<b>bc</b> one</p><p>two</p>", "Formatting or paragraph structure changed the semantic text queue" ).ConfigureAwait( false );
                Check( rows.Count( row => row.Evidence == ChangeEvidence.InlineFormatting ) == 1, "Partial-word formatting coverage was lost" );
                CheckParagraphBreak( rows, ChangeEvidence.ParagraphSplit );
                foreach ( var source in rows.SelectMany( row => new[] { row.Original, row.Revision } ).OfType<InspectionSource>() )
                {
                    Check( source.Offset is { } start && source.Text[ start ] == '<', "Evidence navigation did not capture an exact source owner" );
                }
            } ).ConfigureAwait( false );

        await Test( "Merged paragraphs and moved or missing printed page breaks are break changes of their own kinds, never text changes",
            async () =>
            {
                var rows = await MatchedTextObservations(
                    "<p>Alpha beta<span id='p5' role='doc-pagebreak' aria-label='5'></span> gamma delta.</p><p>Epsilon zeta.</p><p><span id='p6' role='doc-pagebreak' aria-label='6'></span>Eta theta.</p>",
                    "<p>Alpha beta gamma<span id='p5' role='doc-pagebreak' aria-label='5'></span> delta. Epsilon zeta.</p><p>Eta theta.</p>",
                    "Paragraph or page breaks changed the semantic text queue" ).ConfigureAwait( false );
                CheckParagraphBreak( rows, ChangeEvidence.ParagraphMerged );
                var pages = rows.Where( row => row.Aspect == ChangeAspect.PageBreak ).ToArray();
                Check( pages.Any( row => row.Evidence == ChangeEvidence.PageBreakMoved && row.Finding?.Value.Contains( '5' ) == true )
                       && pages.Any( row => row is { Evidence: ChangeEvidence.PageBreakMissing, Finding.Value: "6" } ) && pages.All( row => row.Suggested ),
                    "The moved and missing printed page breaks were not observed: " + string.Join( "; ", pages.Select( row => $"{row.Evidence} {row.Excerpt}" ) ) );
                Check( rows.All( row => row.Aspect != ChangeAspect.Semantic || row.Finding?.Name.Contains( "page", StringComparison.OrdinalIgnoreCase ) != true ),
                    "A printed page break finding stayed among semantic changes" );
            } ).ConfigureAwait( false );

        await Test( "Printed page breaks come only from the book's markers and stand at the text before them in their block",
            () =>
            {
                const string head = "<html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops'><head><title>Pages</title></head><body>";
                using var marked = new DesignDocument( head
                                                       + "<p>First <em>page</em><span epub:type='pagebreak' title='12'>12</span> continues.</p><span role='doc-pagebreak' aria-label='xiii'></span><p>Next page.</p></body></html>" );
                var breaks = PrintedPageBreaks.Of( marked );
                Check( breaks.SequenceEqual( [ new PrintedBreak( 0, "First page".Length, "12" ), new PrintedBreak( 1, 0, "xiii" ) ] ),
                    "Printed page markers were not placed at their text offsets: " + string.Join( ", ", breaks ) );
                using var unmarked = new DesignDocument( head + "<p>One long paragraph.</p><p>Another paragraph.</p></body></html>" );
                Check( PrintedPageBreaks.Of( unmarked ).Count == 0, "A book without page markers received invented page breaks" );
                return Task.CompletedTask;
            } ).ConfigureAwait( false );

        await Test( "Declared styles language link targets and semantic block roles are reported with reviewable evidence",
            async () =>
            {
                var rows = await MatchedTextObservations( "<p class='first' style='color:red' lang='en'><b>word</b> <a href='#old'>link</a></p>",
                    "<h2 class='second' style='color:blue' lang='sr'><strong>word</strong> <a href='#new'>link</a></h2>",
                    "Source roles were mixed into editable text differences" ).ConfigureAwait( false );
                Check( rows.Any( row => row.Evidence == ChangeEvidence.StyleDeclarations ), "Class or inline style declarations were not observed" );
                Check( rows.Any( row => row is { Evidence: ChangeEvidence.BlockRole, Suggested: false } ), "A changed block role was not observed" );
                Check( rows.Any( row => row is { Evidence: ChangeEvidence.InlineSemantics, Suggested: true } ), "Semantic source matching did not require review" );
                Check( rows.All( row => row.Evidence != ChangeEvidence.InlineFormatting ), "Equivalent bold coverage was incorrectly described as a formatting change" );
            } ).ConfigureAwait( false );

        // Introduced by a7b761e0 "Explain comparison types with reviewable source evidence" (no issue cited): inert
        // wrappers, class order, source wrapping, renamed files and spine splits invent no text or paragraph evidence.
        await Test( "Inert wrappers class ordering source wrapping renamed files and spine splits do not invent text or paragraph evidence",
            async () =>
            {
                var before = await ChapterBook( ( "whole.xhtml", "<p class='alpha beta'><span>a</span>bc one two three</p>" ) ).ConfigureAwait( false );
                var after = await ChapterBook( ( "renamed.xhtml", "<p class='beta alpha'>abc\n one</p>" ), ( "part.xhtml", "<p class='alpha beta'>two three</p>" ) ).ConfigureAwait( false );
                var comparison = ComparisonEngine.Compare( before, after, new() );
                Check( comparison.Changes.Count == 0, "Source wrapping or splitting changed the semantic comparison" );
                var rows = ComparisonClassifier.Classify( comparison ).Observations;
                Check( rows.Length == 0, "Inert wrappers, class order or a resource boundary invented an observation" );
            } ).ConfigureAwait( false );

        // Introduced by a7b761e0 "Explain comparison types with reviewable source evidence" (no issue cited): a CSS or
        // embedded stylesheet change is observed as a source change, never claimed as a computed visual error.
        await Test( "CSS and embedded stylesheet observations name source changes without claiming a computed visual error",
            async () =>
            {
                var ( before, after ) = await ChapterPair( "<style>p { color:red }</style><p>Same text</p>", "<style>p { color:blue }</style><p>Same text</p>" ).ConfigureAwait( false );
                before.Resources[ "style.css" ] = [ .. Encoding.UTF8.GetBytes( "p { margin:0 }" ) ];
                after.Resources[ "style.css" ] = [ .. Encoding.UTF8.GetBytes( "p { margin: 0 }" ) ];
                var comparison = ComparisonEngine.Compare( before, after, new() );
                var rows = ComparisonClassifier.Classify( comparison ).Observations;
                Check( comparison.Changes.Count == 0, "Stylesheet bytes became an editable text hunk" );
                Check( rows.Count( row => row.Evidence == ChangeEvidence.StylesheetSource ) == 1, "The CSS source change was not observed" );
                Check( rows.Count( row => row.Evidence == ChangeEvidence.EmbeddedStyleSource ) == 1, "The embedded CSS source change was not observed" );
            } ).ConfigureAwait( false );

        // Introduced by a7b761e0 "Explain comparison types with reviewable source evidence" (no issue cited): semantic
        // audit observations keep immutable source snapshots and are explicitly review suggestions.
        await Test( "Semantic audit observations retain immutable source snapshots and are explicitly review suggestions",
            async () =>
            {
                var before = await Sample( "original.html" ).ConfigureAwait( false );
                var after = await Sample( "revision.epub" ).ConfigureAwait( false );
                var original = before.OriginalContent;
                var comparison = ComparisonEngine.Compare( before, after, new() );
                var rows = ComparisonClassifier.Classify( comparison ).Observations;
                var findings = rows.Where( row => row.Evidence == ChangeEvidence.SemanticFinding ).ToArray();
                Check( findings.Length > 0 && findings.All( row => row is { Suggested: true, Finding: not null } ), "Semantic audit matches were promoted to certain errors" );
                var captured = rows.Select( row => row.Revision ).OfType<InspectionSource>().First( source => source.Offset.HasValue && after.FindDocument( source.Path ) is not null );
                var sourceText = captured.Text;
                after.FindDocument( captured.Path )!.Edit( dom => dom.Body!.TextContent = "Later content" );
                Check( captured.Text == sourceText, "Later content replaced the captured evidence source" );
                Check( before.OriginalContent.SequenceEqual( original ), "Classification changed the Original bytes" );
            } ).ConfigureAwait( false );

        // Introduced by a7b761e0 "Explain comparison types with reviewable source evidence" (no issue cited): cancelled
        // type analysis returns no partial evidence.
        await Test( "Cancelled type analysis returns no partial evidence",
            async () =>
            {
                var book = await ChapterBook( ( "chapter.xhtml", "<p>Unchanged text</p>" ) ).ConfigureAwait( false );
                var comparison = ComparisonEngine.Compare( book, book, new() );
                using var cancellation = new CancellationTokenSource();
                await cancellation.CancelAsync().ConfigureAwait( false );
                try
                {
                    ComparisonClassifier.Classify( comparison, cancellation.Token );
                    Check( false, "Cancelled analysis returned a report" );
                }
                catch ( OperationCanceledException )
                {
                }
            } ).ConfigureAwait( false );

        // Introduced by a7b761e0 "Explain comparison types with reviewable source evidence" (no issue cited): asynchronous
        // type analysis reads the books it captured, so later DOM edits do not change its evidence.
        // Issue #501 (TD-54): the original book is not read, so it is a discard.
        await Test( "Asynchronous type analysis retains captured book inputs while later DOM edits continue",
            async () =>
            {
                var ( _, after, comparison ) = await ComparedChapters( "<p>Old wording</p>", "<p>New wording</p>" ).ConfigureAwait( false );
                var captured = after.GetDocumentSource( "chapter.xhtml" );
                var pending = ComparisonClassifier.DescribeAsync( comparison );
                after.Documents.Single().Edit( dom => dom.Body!.TextContent = "Later edit" );
                var report = await pending.ConfigureAwait( false );
                Check( report.Observations.First().Revision?.Text == captured, "The worker read a later live DOM instead of its immutable input" );
                using var cancellation = new CancellationTokenSource();
                await cancellation.CancelAsync().ConfigureAwait( false );
                try
                {
                    await ComparisonClassifier.DescribeAsync( comparison, cancellation.Token ).ConfigureAwait( false );
                    Check( false, "Cancelled asynchronous analysis returned a report" );
                }
                catch ( OperationCanceledException )
                {
                }
            } ).ConfigureAwait( false );
    }
}
