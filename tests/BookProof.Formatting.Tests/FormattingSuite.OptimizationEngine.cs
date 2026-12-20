using System.Text.Json;
using Vipl.BookProof.StyleEngine.Localization;
using Xunit;

namespace Vipl.BookProof.Formatting.Tests;

public sealed partial class FormattingSuite
{
    // #667. Authored CSS needs to be part of the document before capturing the optimization preview.
    private static async Task AddEmbeddedStyleAsync( EditingSession session, string css )
    {
        var book = session.Project.After!;
        const string path = "a.xhtml";
        var source = book.GetDocumentSource( path ).Replace( "</head>", "<style>" + css + "</style></head>", StringComparison.Ordinal );
        await book.ReplaceDocumentSourceAsync( path, source, ct: TestContext.Current.CancellationToken );
    }

    private const string OptimizationNamespace = "bp-d-1234abcd-";
    private const string OptimizationHeader = "/* BookProof direct formatting v1\n";
    // TD-75 (#621): the direct formatting metadata the fixture writes into its stylesheet, with generated metadata instead
    // of reflection over anonymous types; the members keep the order and names of the anonymous types they replace.
    private sealed record OptimizationRule( string ClassName, Dictionary<string, string> Properties );

    private sealed record OptimizationMetadata( string Namespace, int NextClassId, OptimizationRule[] Styles );

    private static string OptimizationClass( int index ) => OptimizationNamespace + index;

    private static string OptimizationClasses( int index ) => OptimizationNamespace.TrimEnd( '-' ) + " " + OptimizationClass( index );

    private static Dictionary<string, string> OptimizationProperties( string? weight = null, string? style = null )
    {
        var properties = new Dictionary<string, string>
        {
            [ CssProperties.FontFamily ] = CssFontFamilies.Monospace
        };
        if ( weight is not null )
        {
            properties[ CssProperties.FontWeight ] = weight;
        }

        if ( style is not null )
        {
            properties[ CssProperties.FontStyle ] = style;
        }

        return properties;
    }

    private static async Task<EditingSession> OptimizationFixture( string body, Dictionary<string, string>[]? properties = null, string? otherBody = null, ( string Path, string Body )[]? additional = null )
    {
        var seed = await DirectFixture( additional: additional );
        await seed.ApplyCharacterStyleAsync( DirectTarget( seed ), CssProperties.FontFamily, CssFontFamilies.Monospace, ct: TestContext.Current.CancellationToken );
        var book = seed.Project.After!;
        var sheet = DirectSheet( book );
        var rules = ( properties ?? [ OptimizationProperties() ] ).Select( ( values, index ) => new OptimizationRule( OptimizationClass( index + 1 ), values.OrderBy( pair => pair.Key, StringComparer.Ordinal ).ToDictionary() ) ).ToArray();
        var metadata = JsonSerializer.Serialize( new OptimizationMetadata( OptimizationNamespace, rules.Length + 1, rules ), FixtureJson.Default.OptimizationMetadata ).Replace( "/", "\\u002F", StringComparison.Ordinal );
        var css = OptimizationHeader + metadata + "\n*/\n\n" + string.Join( "\n\n",
            rules.Select( rule => "." + OptimizationNamespace.TrimEnd( '-' ) + "." + rule.ClassName + " {\n" + string.Join( "\n", rule.Properties.Select( pair => $"  {pair.Key}: {pair.Value};" ) ) + "\n}" ) ) + "\n";
        book.Resources[ sheet ] = [ .. Encoding.UTF8.GetBytes( css ) ];
        foreach ( var document in book.AllDocuments.ToArray() )
        {
            var source = book.GetDocumentSource( document.Path );
            var replacement = document.Path switch
            {
                "a.xhtml" => body,
                "b.xhtml" => otherBody,
                _ => null
            };
            if ( replacement is not null )
            {
                var start = source.IndexOf( '>', source.IndexOf( "<body", StringComparison.Ordinal ) ) + 1;
                source = source[ .. start ] + replacement + source[ source.IndexOf( "</body>", StringComparison.Ordinal ) .. ];
            }

            if ( !source.Contains( "href=\"" + sheet + "\"", StringComparison.Ordinal ) )
            {
                source = source.Replace( "</head>", "<link rel=\"stylesheet\" href=\"" + sheet + "\" /></head>", StringComparison.Ordinal );
            }

            await book.ReplaceDocumentSourceAsync( document.Path, source, ct: TestContext.Current.CancellationToken );
        }

        var reopened = await ReloadExportAsync( "optimization.epub", book, TestContext.Current.CancellationToken );
        return new( new ReviewProject
        {
            Before = reopened,
            After = reopened
        } );
    }

    private static int OptimizationRuleCount( Book book )
    {
        var css = Book.Decode( book.Resources[ DirectSheet( book ) ] );
        using var json = JsonDocument.Parse( css[ OptimizationHeader.Length .. css.IndexOf( "\n*/", StringComparison.Ordinal ) ] );
        return json.RootElement.GetProperty( "Styles" ).GetArrayLength();
    }

    private static Task<StyleOptimizationPreview> OptimizationPreview( EditingSession session, StyleOptimizationMode mode = StyleOptimizationMode.Conservative, StyleOptimizationScope scope = StyleOptimizationScope.EntireEpub, CharacterTarget? selection = null ) => session.PreviewStyleOptimizationAsync( new( scope, mode, selection?.Path ?? "a.xhtml", selection ), ct: TestContext.Current.CancellationToken );

    private static async Task CheckRetainedForeignStylesAsync( EditingSession session, StyleOptimizationPreview preview, string path, ImmutableArray<byte> bytes )
    {
        await session.ApplyStyleOptimizationAsync( preview, ct: TestContext.Current.CancellationToken );
        Assert.True( OptimizationRuleCount( session.Project.After! ) == 2
            && session.Project.After!.Resources[ path ].SequenceEqual( bytes ), "Optimization collected a foreign class reference or changed its resource bytes" );
    }

    private static async Task<( EditingSession Session, SourceBuffer Buffer )> OptimizationDraftFixture( string body, string replacement, bool duplicateRule = false )
    {
        Dictionary<string, string>[]? properties = duplicateRule ? [ OptimizationProperties(), OptimizationProperties() ] : null;
        var session = await OptimizationFixture( body, properties );
        return ( session, ReplaceRevisionDraftText( session, "a.xhtml", "word", replacement ) );
    }

    [ Fact( DisplayName = "Paragraph direct formatting and its normalization preserve surrounding lexical source bytes" ) ]
    public async Task ParagraphDirectFormatting()
    {
        var session = await DirectFixture();
        var buffer = session.Open( BookSide.Revision, "a.xhtml" );
        const string untouched = "<!-- lexical boundary --><p   id = 'untouched' >Keep  Č ć.</p>";
        session.UpdateDraft( buffer, buffer.Draft.Replace( "</body>", untouched + "</body>", StringComparison.Ordinal ) );
        await session.ApplyParagraphPropertiesAsync( new( BookSide.Revision, buffer.Path, 0, buffer.Revision ),
            [ 0 ],
            new Dictionary<string, string>
            {
                [ CssProperties.Color ] = "#123456"
            },
            ct: TestContext.Current.CancellationToken );
        Assert.True( session.Project.After!.GetDocumentSource( buffer.Path ).Contains( untouched, StringComparison.Ordinal ), "A local paragraph edit reserialized surrounding author markup" );
    }

    [ Fact( DisplayName = "Repeated local font changes reuse rules and retire unused overrides without adding history steps" ) ]
    public async Task RepeatedLocalFormatting()
    {
        var session = await DirectFixture();
        var initial = session.Project.After!;
        var named = initial.StylesheetPaths.Single();
        var beforeNamed = initial.Resources[ named ];
        foreach ( var family in new[] { "Georgia", "Arial", "Georgia" }

        )
        {
            var target = DirectTarget( session );
            var result = await session.ApplyCharacterStyleAsync( target with
            {
                Anchor = target.Active,
                Active = target.Anchor
            }, CssProperties.FontFamily, CharacterStyles.FamilyValue( family ), ct: TestContext.Current.CancellationToken );
            Assert.True( result.Anchor > result.Active
                && result.Text[ result.Active .. result.Anchor ] == "word", "Local cleanup moved or reversed the selected word" );
        }

        Assert.True( OptimizationRuleCount( session.Project.After! ) <= 1
            && session.Project.After!.Resources[ named ].SequenceEqual( beforeNamed ), "Successive formatting accumulated unused rules or changed a named style" );
        for ( var index = 0; index < 3; index ++ )
        {
            await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        }

        Assert.False( session.CanUndo, "Background cleanup introduced independent committed Undo steps" );
    }

    [ Fact( DisplayName = "Explicit dry run deduplicates owned rules across spine files and commits one reversible transaction" ) ]
    public async Task DryRun()
    {
        var session = await OptimizationFixture( $"<p><span class='{OptimizationClasses( 1 )}'>word</span></p>", [ OptimizationProperties(), OptimizationProperties() ], $"<p><span class='{OptimizationClasses( 2 )}'>Čitanje</span></p>" );
        var before = await HistoryResourcesAsync( session.Project.After! );
        var preview = await OptimizationPreview( session );
        Assert.True( preview.Summary is { Consolidated: > 0, Rules: 1 }
            && await HistoryMatchesAsync( session.Project.After!, before ), "Dry run changed the book or failed to identify the duplicate rule" );
        await session.ApplyStyleOptimizationAsync( preview, ct: TestContext.Current.CancellationToken );
        Assert.True( OptimizationRuleCount( session.Project.After! ) == 1
            && !session.Project.After!.GetDocumentSource( "b.xhtml" ).Contains( OptimizationClass( 2 ), StringComparison.Ordinal ), "Equivalent classes did not share the deterministic canonical rule" );
        Assert.True( await HistoryMatchesAsync( session.Project.Before!, before ), "Optimization changed the Original" );
        await VerifyOptimizationHistoryAsync( session, before );
    }

    private static async Task VerifyOptimizationHistoryAsync( EditingSession session, Dictionary<string, byte[]> before )
    {
        var optimized = await HistoryResourcesAsync( session.Project.After! );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( await HistoryMatchesAsync( session.Project.After!, before ) && !session.CanUndo, "One Undo did not restore all optimized files" );
        await session.RedoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( await HistoryMatchesAsync( session.Project.After!, optimized ), "Redo did not restore the exact prepared revision" );
    }

    [ Fact( DisplayName = "Generated spans merge and flatten while IDs links language comments and authored emphasis remain exact" ) ]
    public async Task GeneratedSpans()
    {
        var classes = OptimizationClasses( 1 );
        var protectedMarkup = $"<a id='link' href='#target'><span class='{classes}' lang='sr'>ČĆ</span></a><!-- keep --><em id='target'>meaning</em>";
        var session = await OptimizationFixture( $"<p><span class='{classes}'><span class='{classes}'>word</span></span><span class='{classes}'> tail</span>{protectedMarkup}</p>" );
        var preview = await OptimizationPreview( session );
        Assert.True( preview.Summary is { RemovedSpans: > 0, MergedSpans: > 0 }, "Compatible generated wrappers were not normalized" );
        await session.ApplyStyleOptimizationAsync( preview, ct: TestContext.Current.CancellationToken );
        var after = session.Project.After!;
        var source = after.GetDocumentSource( "a.xhtml" );
        Assert.True( source.Contains( protectedMarkup, StringComparison.Ordinal )
            && source.Contains( ">word tail</span>", StringComparison.Ordinal ), "Wrapper normalization changed a semantic boundary or text" );
        var reopened = await ReloadExportAsync( "normalized.epub", after, TestContext.Current.CancellationToken );
        Assert.True( reopened.GetDocumentSource( "a.xhtml" ) == source, "Export or reopen changed the normalized source" );
    }

    [ Fact( DisplayName = "Selection scope preserves other passages and maps backward non ASCII selections and readings" ) ]
    public async Task SelectionScope()
    {
        var session = await OptimizationFixture( $"<p id='first'><span class='{OptimizationClasses( 2 )}'>Čć Ћ</span></p><p id='last'><span class='{OptimizationClasses( 2 )}'>outside</span></p>", [ OptimizationProperties(), OptimizationProperties() ] );
        var source = session.Project.After!.GetDocumentSource( "a.xhtml" );
        var start = source.IndexOf( "Čć Ћ", StringComparison.Ordinal );
        var target = new CharacterTarget( "a.xhtml", source, start + 4, start );
        var preview = await OptimizationPreview( session, scope: StyleOptimizationScope.Selection, selection: target );
        var file = preview.Files.Single( file => file.Path == target.Path );
        var position = new DocumentLocation( BookSide.Revision, target.Path, "first" )
        {
            SourceOffset = start,
            BlockIndex = 0
        };
        var view = new DocumentViewState
        {
            SelectionStart = start + 4,
            SelectionEnd = start,
            Position = position,
            Selection = new( position with
            {
                SourceOffset = start + 4,
                TextOffset = 4
            }, position ),
            CodeReading = new( position, .3 )
        };
        file.MapView( view );
        Assert.True( file.After[ view.SelectionEnd .. view.SelectionStart ] == "Čć Ћ"
            && view.Selection!.Direction == SelectionDirection.Backward
            && view.CodeReading!.Fraction == .3
            && view.Position!.SourceOffset == view.SelectionEnd,
            "Optimization lost the selection's direction, Unicode text or reading anchor" );
        await session.ApplyStyleOptimizationAsync( preview, ct: TestContext.Current.CancellationToken );
        Assert.True( OptimizationRuleCount( session.Project.After! ) == 2
            && session.Project.After!.GetDocumentSource( "a.xhtml" ).Contains( $"<p id='last'><span class='{OptimizationClasses( 2 )}'>outside</span></p>", StringComparison.Ordinal ),
            "Selection scope changed another passage or removed its still-used rule" );
    }

    [ Fact( DisplayName = "Ordinary bold and italic variants share a base while metadata and semantic emphasis block substitutions" ) ]
    public async Task OrdinaryBold()
    {
        var retained = $"<em><span class='{OptimizationClasses( 3 )}'>semantic</span></em><span id='anchor' class='{OptimizationClasses( 2 )}'>identified</span>";
        var session = await OptimizationFixture( $"<p><span class='{OptimizationClasses( 1 )}'>word</span> <span class='{OptimizationClasses( 2 )}'>italic</span> <span class='{OptimizationClasses( 3 )}'>bold</span> <span class='{OptimizationClasses( 4 )}'>both</span>{retained}</p>",
            [ OptimizationProperties(), OptimizationProperties( style: "italic" ), OptimizationProperties( weight: "700" ), OptimizationProperties( "bold", "italic" ) ] );
        var preview = await OptimizationPreview( session );
        await session.ApplyStyleOptimizationAsync( preview, ct: TestContext.Current.CancellationToken );
        var source = session.Project.After!.GetDocumentSource( "a.xhtml" );
        Assert.True( source.Contains( "<i>italic</i>", StringComparison.Ordinal )
            && source.Contains( "<b>bold</b>", StringComparison.Ordinal )
            && source.Contains( "<b><i>both</i></b>", StringComparison.Ordinal )
            && source.Contains( retained, StringComparison.Ordinal ),
            "Visual variants were not shared or authored semantics/metadata were rewritten" );
        var after = session.Project.After!;
        Assert.False( Book.Decode( after.Resources[ DirectSheet( after ) ] ).Contains( OptimizationClass( 4 ), StringComparison.Ordinal ), "A redundant bold/italic-only variant remained after its last use" );
        Assert.True( ComparisonEngine.Compare( session.Project.Before!, after, new(), ct: TestContext.Current.CancellationToken ).Changes.Count == 0, "Visual normalization introduced a text comparison difference" );
    }

    [ Fact( DisplayName = "Authored inline boxes and nonordinary weights prevent unsafe visual mark substitutions" ) ]
    public async Task AuthoredInline()
    {
        foreach ( var authoredBox in new[] { true, false }

        )
        {
            var variant = authoredBox ? OptimizationProperties( style: "italic" ) : OptimizationProperties( "600", "oblique" );
            var session = await OptimizationFixture( $"<p><span class='{OptimizationClasses( 1 )}'>word</span><span class='{OptimizationClasses( 2 )}'> variant</span></p>", [ OptimizationProperties(), variant ] );
            var book = session.Project.After!;
            if ( authoredBox )
            {
                await book.ReplaceDocumentSourceAsync( "a.xhtml", book.GetDocumentSource( "a.xhtml" ).Replace( "</head>", "<style>i { display: block; }</style></head>", StringComparison.Ordinal ), ct: TestContext.Current.CancellationToken );
            }

            var before = book.GetDocumentSource( "a.xhtml" );
            var preview = await OptimizationPreview( session );
            await session.ApplyStyleOptimizationAsync( preview, ct: TestContext.Current.CancellationToken );
            Assert.True( session.Project.After!.GetDocumentSource( "a.xhtml" ) == before
                && ( !authoredBox
                || preview.Summary.Skipped > 0 ), "An authored box or nonordinary weight was converted into a visual mark" );
        }
    }

    [ Fact( DisplayName = "Unsupported CSS is reported and important inline formatting retains its effective appearance" ) ]
    public async Task UnsupportedCss()
    {
        foreach ( var css in new[]
        {
            "span:hover { color: black; }",
            "@media print { span { color: black; } }",
            "span { color: var(--ink); }"
        }

        )
        {
            var session = await OptimizationFixture( $"<p><span class='{OptimizationClasses( 1 )}'>word</span><span class='{OptimizationClasses( 1 )}'> tail</span></p>" );
            await AddEmbeddedStyleAsync( session, css );
            var preview = await OptimizationPreview( session );
            Assert.True( preview.Files.IsEmpty && preview.Notices.Any() && preview.Summary.Skipped > 0, "Uncertain authored CSS was silently rewritten" );
        }

        var important = await OptimizationFixture( $"<p><span id='kept' style='font-family: serif !important' class='{OptimizationClasses( 1 )}'>word</span></p>" );
        var original = DirectValue( important.Project.After!, "#kept", CssProperties.FontFamily );
        await important.ApplyStyleOptimizationAsync( await OptimizationPreview( important ), ct: TestContext.Current.CancellationToken );
        Assert.True( DirectValue( important.Project.After!, "#kept", CssProperties.FontFamily ) == original
            && important.Project.After!.GetDocumentSource( "a.xhtml" ).Contains( "style='font-family: serif !important'", StringComparison.Ordinal ), "Inline priority or author bytes changed during optimization" );
    }

    [ Fact( DisplayName = "Refactor proposes frequent complete paragraphs and requires an approved named style without altering imported CSS" ) ]
    public async Task RefactorProposal()
    {
        var session = await OptimizationFixture( $"<p id='one' class='bp-body {OptimizationClasses( 1 )}'>word</p><p id='two' class='bp-body {OptimizationClasses( 1 )}'>Čitanje</p>" );
        await AddEmbeddedStyleAsync( session, "[lang|='sr'] { white-space: normal; }" );
        var before = await HistoryResourcesAsync( session.Project.After! );
        var preview = await OptimizationPreview( session, StyleOptimizationMode.RefactorSuggestions );
        var suggestion = preview.Suggestions.Single();
        Assert.True( suggestion.Paragraphs == 2
            && await HistoryMatchesAsync( session.Project.After!, before ), "Refactor changed the maintenance model before approval" );
        await BookStyleRefusedAsync( session, () => session.ApplyStyleOptimizationAsync( preview, suggestion.Style.Id, ct: TestContext.Current.CancellationToken ) );
        await session.ApplyStyleOptimizationAsync( preview, suggestion.Style.Id, "Čitljiv tekst", ct: TestContext.Current.CancellationToken );
        var style = BookStyles.Catalog( session.Project.After! ).Single( style => style.Id == suggestion.Style.Id );
        Assert.True( style.Name == "Čitljiv tekst"
            && style.Properties[ CssProperties.FontFamily ] == CssFontFamilies.Monospace
            && XDocument.Parse( session.Project.After!.GetDocumentSource( "a.xhtml" ) ).Descendants().Count( element => ( ( string? ) element.Attribute( "class" ) )?.Contains( style.ClassName, StringComparison.Ordinal ) == true ) == 2,
            "The approved named style was not shared by its complete paragraph pattern" );
        // #677. The promoted definition, its links and both paragraphs share one history entry.
        await VerifyOptimizationHistoryAsync( session, before );
    }

    // Issue #220 (explicit Optimize Styles): optimization keeps valid draft checkpoints and refuses invalid drafts,
    // stale previews and cancellation.
    [ Fact( DisplayName = "Optimization retains valid draft checkpoints and refuses invalid drafts stale previews and cancellation" ) ]
    public async Task OptimizationRetention()
    {
        var ( session, buffer ) = await OptimizationDraftFixture( $"<p><span class='{OptimizationClasses( 2 )}'>word</span></p>", "reč", duplicateRule: true );
        var preview = await OptimizationPreview( session );
        Assert.True( buffer.Modified
            && buffer.Draft.Contains( OptimizationClass( 2 ), StringComparison.Ordinal ), "Dry run accepted or changed an existing draft" );
        await session.ApplyStyleOptimizationAsync( preview, ct: TestContext.Current.CancellationToken );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.Contains( "reč", session.Project.After!.GetDocumentSource( "a.xhtml" ), StringComparison.Ordinal );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.Contains( "word", session.Project.After!.GetDocumentSource( "a.xhtml" ), StringComparison.Ordinal );
        var current = await OptimizationPreview( session );
        session.UpdateDraft( buffer, buffer.Draft + "<!-- newer -->" );
        await BookStyleRefusedAsync( session, () => session.ApplyStyleOptimizationAsync( current, ct: TestContext.Current.CancellationToken ) );
        session.UpdateDraft( buffer, buffer.Draft + "<" );
        await BookStyleRefusedAsync( session, () => OptimizationPreview( session ) );
        using var cancel = new CancellationTokenSource();
        await cancel.CancelAsync();
        var canceled = false;
        buffer.Discard();
        try
        {
            await session.PreviewStyleOptimizationAsync( new( StyleOptimizationScope.EntireEpub, StyleOptimizationMode.Consolidate ), cancel.Token );
        }
        catch ( OperationCanceledException )
        {
            canceled = true;
        }

        Assert.True( canceled, "A canceled preview continued analyzing or mutating the revision" );
    }

    [ Fact( DisplayName = "Late background results cannot clobber newer drafts and accepted cleanup shares the latest draft Undo" ) ]
    public async Task LateAnalysis()
    {
        var ( session, buffer ) = await OptimizationDraftFixture( $"<p><span class='{OptimizationClasses( 1 )}'>word</span><span class='{OptimizationClasses( 1 )}'> tail</span></p>", "first" );
        var firstTask = session.PreviewDraftStyleOptimizationAsync( buffer, ct: TestContext.Current.CancellationToken );
        var preceding = buffer.Draft;
        session.UpdateDraft( buffer, buffer.Draft.Replace( "first", "newest", StringComparison.Ordinal ) );
        var first = await firstTask;
        Assert.True( first is not null && !session.ApplyDraftStyleOptimization( first ), "A stale optimizer result replaced the latest draft" );
        var latest = await session.PreviewDraftStyleOptimizationAsync( buffer, ct: TestContext.Current.CancellationToken );
        Assert.True( latest is not null
            && session.ApplyDraftStyleOptimization( latest )
            && buffer.Draft.Contains( ">newest tail</span>", StringComparison.Ordinal ), "Current background cleanup failed to merge the edited region" );
        var normalized = buffer.Draft;
        Assert.True( session.UndoDraft( buffer ) && buffer.Draft == preceding, "Background cleanup created a separate draft Undo step" );
        Assert.True( session.RedoDraft( buffer )
            && buffer.Draft == normalized
            && !session.CanUndo, "Redo or committed history was polluted by background cleanup" );
    }

    [ Fact( DisplayName = "Apply retains newer draft classes when an optional cleanup candidate would have collected their rules" ) ]
    public async Task ApplyRetention()
    {
        var ( session, buffer ) = await OptimizationDraftFixture( $"<p><span class='{OptimizationClasses( 1 )}'>word</span><span class='{OptimizationClasses( 1 )}'> tail</span></p>", "captured", duplicateRule: true );
        var applying = session.ApplyDraftsAsync( ct: TestContext.Current.CancellationToken );
        var newest = buffer.Draft.Replace( "captured", "newest", StringComparison.Ordinal ).Replace( OptimizationClass( 1 ), OptimizationClass( 2 ), StringComparison.Ordinal );
        session.UpdateDraft( buffer, newest );
        await applying;
        Assert.True( buffer.Draft == newest
            && buffer.Modified
            && buffer.Baseline.Contains( "captured", StringComparison.Ordinal )
            && session.Project.After!.GetDocumentSource( "a.xhtml" ).Contains( "captured", StringComparison.Ordinal )
            && OptimizationRuleCount( session.Project.After ) == 2,
            "Optional cleanup dropped a newer draft or its required class definition" );
    }

    [ Fact( DisplayName = "Optimization refuses XML names changed by the HTML proof model" ) ]
    public async Task OptimizationRefusal()
    {
        ( string Open, string Close, string Css )[] contexts = [ ( "<DIV>", "</DIV>", "div { font-family: monospace; }" ), ( "<div CLASS='inherited'>", "</div>", ".inherited { font-family: monospace; }" ), ( "<h:div xmlns:h='http://www.w3.org/1999/xhtml'>", "</h:div>", "div { font-family: monospace; }" ), ( "<div xmlns:epub='http://www.idpf.org/2007/ops' epub:type='chapter'>", "</div>", "@namespace epub 'http://www.idpf.org/2007/ops'; [epub|type] { font-family: monospace; }" ), ( "<div xmlns:epub='http://www.idpf.org/2007/ops' epub:type='chapter'>", "</div>", "[*|type] { font-family: monospace; }" ) ];
        foreach ( var context in contexts )
        {
            var paragraphs = $"<p class='{OptimizationClasses( 1 )}'>word</p><p class='{OptimizationClasses( 1 )}'>tail</p>";
            var session = await OptimizationFixture( context.Open + paragraphs + context.Close );
            var book = session.Project.After!;
            await book.ReplaceDocumentSourceAsync( "a.xhtml", book.GetDocumentSource( "a.xhtml" ).Replace( "</head>", "<style>" + context.Css + "</style></head>", StringComparison.Ordinal ), ct: TestContext.Current.CancellationToken );
            var before = await HistoryResourcesAsync( book );
            foreach ( var mode in Enum.GetValues<StyleOptimizationMode>() )
            {
                var preview = await OptimizationPreview( session, mode, StyleOptimizationScope.CurrentHtml );
                Assert.True( preview.Files.IsEmpty
                    && preview.Suggestions.IsEmpty
                    && ( mode == StyleOptimizationMode.RefactorSuggestions
                    || preview.Summary.Skipped > 0 )
                    && await HistoryMatchesAsync( session.Project.After!, before ),
                    "Optimization trusted HTML-normalized XML names or changed the rejected source" );
            }
        }
    }

    [ Fact( DisplayName = "Unknown foreign XML encodings retain uncertain rules without aborting optimization" ) ]
    public async Task ForeignMarkup()
    {
        var session = await OptimizationFixture( $"<p class='{OptimizationClasses( 2 )}'>word</p>", [ OptimizationProperties(), OptimizationProperties() ] );
        const string path = "unknown-encoding.xml";
        var bytes = Encoding.UTF8.GetBytes( $"<?xml version='1.0' encoding='bookproof-unknown-encoding'?><foreign class='{OptimizationClass( 2 )}' />" ).ToImmutableArray();
        session.Project.After!.Resources[ path ] = bytes;
        var preview = await OptimizationPreview( session );
        Assert.True( preview.Notices.Any( notice => notice.Path == path
            && notice.Message == StyleEngineErrors.OptimizationUncertainReferences ), "An unsupported resource encoding did not report uncertain class references" );
        await CheckRetainedForeignStylesAsync( session, preview, path, bytes );
    }

    [ Fact( DisplayName = "Wide XML resources with unusual extensions keep generated rules and their exact bytes" ) ]
    public async Task WideXml()
    {
        Encoding[] encodings = [ new UnicodeEncoding( true, false, true ),
            new UnicodeEncoding( false, false, true ),
            new UTF32Encoding( true, false, true ),
            new UTF32Encoding( false, false, true ),
            new UTF32Encoding( true, true, true ) ];
        foreach ( var encoding in encodings )
        {
            foreach ( var leading in new[] { "", " \n\t" }

            )
            {
                var session = await OptimizationFixture( $"<p><span class='{OptimizationClasses( 2 )}'>word</span></p>", [ OptimizationProperties(), OptimizationProperties() ] );
                var bytes = encoding.GetPreamble().Concat( encoding.GetBytes( leading + $"<svg xmlns='http://www.w3.org/2000/svg'><text class='{OptimizationClass( 2 )}'>Čć Ћ</text></svg>" ) ).ToImmutableArray();
                const string path = "foreign-markup.data";
                session.Project.After!.Resources[ path ] = bytes;
                var preview = await OptimizationPreview( session );
                await CheckRetainedForeignStylesAsync( session, preview, path, bytes );
            }
        }
    }

    [ Fact( DisplayName = "Class liveness retains foreign SVG references and history invalidates cached counts after a copied resource is removed" ) ]
    public async Task ClassLiveness()
    {
        var session = await OptimizationFixture( $"<p><span class='{OptimizationClasses( 2 )}'>word</span></p>", [ OptimizationProperties(), OptimizationProperties() ] );
        session.Project.After!.Resources[ "sprite.svg" ] = [ .. Encoding.UTF8.GetBytes( $"<svg xmlns='http://www.w3.org/2000/svg'><text class='{OptimizationClasses( 2 )}'>foreign</text></svg>" ) ];
        await session.ApplyStyleOptimizationAsync( await OptimizationPreview( session ), ct: TestContext.Current.CancellationToken );
        Assert.Equal( 2, OptimizationRuleCount( session.Project.After! ) );
        session.Project.After!.Resources.Remove( "sprite.svg" );
        await session.ApplyStyleOptimizationAsync( await OptimizationPreview( session ), ct: TestContext.Current.CancellationToken );
        Assert.Equal( 1, OptimizationRuleCount( session.Project.After! ) );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.Equal( 2, OptimizationRuleCount( session.Project.After! ) );
    }

    [ Fact( DisplayName = "Large multi spine background normalization touches only the edited paragraph and preserves all other resource bytes" ) ]
    public async Task MultiSpine()
    {
        var body = string.Concat( Enumerable.Range( 0, 120 ).Select( Paragraph ) );
        var additional = Enumerable.Range( 0, 16 ).Select( index => ( $"chapter-{index}.xhtml", Paragraph( index ) ) ).ToArray();
        var session = await OptimizationFixture( body, additional: additional );
        var before = await HistoryResourcesAsync( session.Project.After! );
        var buffer = session.Open( BookSide.Revision, "a.xhtml" );
        session.UpdateDraft( buffer, buffer.Draft.Replace( "word60", "changed60", StringComparison.Ordinal ) );
        var result = await session.PreviewDraftStyleOptimizationAsync( buffer, ct: TestContext.Current.CancellationToken );
        Assert.True( result is not null && session.ApplyDraftStyleOptimization( result ), "The changed paragraph produced no incremental cleanup" );
        Assert.True( buffer.Draft.Contains( Paragraph( 59 ), StringComparison.Ordinal )
            && buffer.Draft.Contains( Paragraph( 61 ), StringComparison.Ordinal )
            && XDocument.Parse( buffer.Draft ).Descendants().Count( element => element.Name.LocalName == "span" ) == 239,
            "A local edit optimized unrelated paragraphs" );
        Assert.True( session.Project.After!.Documents.Count == 18
            && await HistoryMatchesAsync( session.Project.After!, before ), "Background draft cleanup rewrote committed spine resources" );
        await session.ApplyDraftsAsync( ct: TestContext.Current.CancellationToken );
        var after = session.Project.After!;
        Assert.True( before.Where( pair => pair.Key != "a.xhtml" ).All( pair => after.Resources[ pair.Key ].SequenceEqual( pair.Value ) ), "Applying one normalized draft changed an unrelated resource" );
        return;
        string Paragraph( int index ) => $"<p id='p{index}'><span class='{OptimizationClasses( 1 )}'>word{index}</span><span class='{OptimizationClasses( 1 )}'> Čć</span></p>";
    }
}
