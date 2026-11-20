using System.Text;

internal sealed partial class CoreSuite
{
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
        } );

        await Test( "Matched text exposes a paragraph boundary and partial-word inline formatting without adding editable text hunks",
            async () =>
        {
            var before = await ChapterBook( ( "chapter.xhtml", "<p><b>ab</b>c one two</p>" ) );
            var after = await ChapterBook( ( "chapter.xhtml", "<p>a<b>bc</b> one</p><p>two</p>" ) );
            var comparison = ComparisonEngine.Compare( before, after, new() );
            Check( comparison.Changes.Count == 0, "Formatting or paragraph structure changed the semantic text queue" );
            var report = ComparisonClassifier.Describe( comparison );
            Check( report.Observations.Count( row => row.Evidence == ChangeEvidence.InlineFormatting ) == 1, "Partial-word formatting coverage was lost" );
            Check( report.Observations.Count( row => row.Evidence == ChangeEvidence.ParagraphBoundary ) == 1, "The matched paragraph split was not observed" );
            foreach ( var source in report.Observations.SelectMany( row => new[] { row.Original, row.Revision } ).OfType<InspectionSource>() )
            {
                Check( source.Offset is { } start && source.Text[ start ] == '<', "Evidence navigation did not capture an exact source owner" );
            }
        } );

        await Test( "Declared styles language link targets and semantic block roles are reported with reviewable evidence",
            async () =>
        {
            var before = await ChapterBook( ( "chapter.xhtml", "<p class='first' style='color:red' lang='en'><b>word</b> <a href='#old'>link</a></p>" ) );
            var after = await ChapterBook( ( "chapter.xhtml", "<h2 class='second' style='color:blue' lang='sr'><strong>word</strong> <a href='#new'>link</a></h2>" ) );
            var comparison = ComparisonEngine.Compare( before, after, new() );
            Check( comparison.Changes.Count == 0, "Source roles were mixed into editable text differences" );
            var rows = ComparisonClassifier.Describe( comparison ).Observations;
            Check( rows.Any( row => row.Evidence == ChangeEvidence.StyleDeclarations ), "Class or inline style declarations were not observed" );
            Check( rows.Any( row => row.Evidence == ChangeEvidence.BlockRole && !row.Suggested ), "A changed block role was not observed" );
            Check( rows.Any( row => row.Evidence == ChangeEvidence.InlineSemantics && row.Suggested ), "Semantic source matching did not require review" );
            Check( rows.All( row => row.Evidence != ChangeEvidence.InlineFormatting ), "Equivalent bold coverage was incorrectly described as a formatting change" );
        } );

        await Test( "Inert wrappers class ordering source wrapping renamed files and spine splits do not invent text or paragraph evidence",
            async () =>
        {
            var before = await ChapterBook( ( "whole.xhtml", "<p class='alpha beta'><span>a</span>bc one two three</p>" ) );
            var after = await ChapterBook( ( "renamed.xhtml", "<p class='beta alpha'>abc\n one</p>" ), ( "part.xhtml", "<p class='alpha beta'>two three</p>" ) );
            var comparison = ComparisonEngine.Compare( before, after, new() );
            Check( comparison.Changes.Count == 0, "Source wrapping or splitting changed the semantic comparison" );
            var rows = ComparisonClassifier.Describe( comparison ).Observations;
            Check( rows.Length == 0, "Inert wrappers, class order or a resource boundary invented an observation" );
        } );

        await Test( "CSS and embedded stylesheet observations name source changes without claiming a computed visual error",
            async () =>
        {
            var before = await ChapterBook( ( "chapter.xhtml", "<style>p { color:red }</style><p>Same text</p>" ) );
            var after = await ChapterBook( ( "chapter.xhtml", "<style>p { color:blue }</style><p>Same text</p>" ) );
            before.Resources[ "style.css" ] = [ .. Encoding.UTF8.GetBytes( "p { margin:0 }" ) ];
            after.Resources[ "style.css" ] = [ .. Encoding.UTF8.GetBytes( "p { margin: 0 }" ) ];
            var comparison = ComparisonEngine.Compare( before, after, new() );
            var rows = ComparisonClassifier.Describe( comparison ).Observations;
            Check( comparison.Changes.Count == 0, "Stylesheet bytes became an editable text hunk" );
            Check( rows.Count( row => row.Evidence == ChangeEvidence.StylesheetSource ) == 1, "The CSS source change was not observed" );
            Check( rows.Count( row => row.Evidence == ChangeEvidence.EmbeddedStyleSource ) == 1, "The embedded CSS source change was not observed" );
        } );

        await Test( "Semantic audit observations retain immutable source snapshots and are explicitly review suggestions",
            async () =>
        {
            var before = await Sample( "original.html" );
            var after = await Sample( "revision.epub" );
            var original = before.OriginalContent;
            var comparison = ComparisonEngine.Compare( before, after, new() );
            var rows = ComparisonClassifier.Describe( comparison ).Observations;
            var findings = rows.Where( row => row.Evidence == ChangeEvidence.SemanticFinding ).ToArray();
            Check( findings.Length > 0 && findings.All( row => row.Suggested && row.Finding is not null ), "Semantic audit matches were promoted to certain errors" );
            var captured = rows.Select( row => row.Revision ).OfType<InspectionSource>().First( source => source.Offset.HasValue && after.FindDocument( source.Path ) is not null );
            var sourceText = captured.Text;
            after.FindDocument( captured.Path )!.Edit( dom => dom.Body!.TextContent = "Later content" );
            Check( captured.Text == sourceText, "Later content replaced the captured evidence source" );
            Check( before.OriginalContent.SequenceEqual( original ), "Classification changed the Original bytes" );
        } );

        await Test( "Cancelled type analysis returns no partial evidence",
            async () =>
        {
            var book = await ChapterBook( ( "chapter.xhtml", "<p>Unchanged text</p>" ) );
            var comparison = ComparisonEngine.Compare( book, book, new() );
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();
            try
            {
                ComparisonClassifier.Describe( comparison, cancellation.Token );
                Check( false, "Cancelled analysis returned a report" );
            }
            catch ( OperationCanceledException )
            {
            }
        } );

        await Test( "Asynchronous type analysis retains captured book inputs while later DOM edits continue",
            async () =>
        {
            var before = await ChapterBook( ( "chapter.xhtml", "<p>Old wording</p>" ) );
            var after = await ChapterBook( ( "chapter.xhtml", "<p>New wording</p>" ) );
            var comparison = ComparisonEngine.Compare( before, after, new() );
            var captured = after.GetDocumentSource( "chapter.xhtml" );
            var pending = ComparisonClassifier.DescribeAsync( comparison );
            after.Documents.Single().Edit( dom => dom.Body!.TextContent = "Later edit" );
            var report = await pending;
            Check( report.Observations.First().Revision?.Text == captured, "The worker read a later live DOM instead of its immutable input" );
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();
            try
            {
                await ComparisonClassifier.DescribeAsync( comparison, cancellation.Token );
                Check( false, "Cancelled asynchronous analysis returned a report" );
            }
            catch ( OperationCanceledException )
            {
            }
        } );
    }
}
