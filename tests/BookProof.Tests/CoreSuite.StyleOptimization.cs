using System.Text.Json;
using Vipl.BookProof.Core.Localization;

namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private const string OptimizationNamespace = "bp-d-1234abcd-";
    private const string OptimizationHeader = "/* BookProof direct formatting v1\n";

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

    private static async Task<EditingSession> OptimizationFixture( string body, Dictionary<string, string>[]? properties = null,
        string? otherBody = null, ( string Path, string Body )[]? additional = null )
    {
        var seed = await DirectFixture( additional: additional ).ConfigureAwait( false );
        await seed.ApplyCharacterStyleAsync( DirectTarget( seed ), CssProperties.FontFamily, CssFontFamilies.Monospace ).ConfigureAwait( false );
        var book = seed.Project.After!;
        var sheet = DirectSheet( book );
        var rules = ( properties ?? [ OptimizationProperties() ] ).Select( ( values, index ) => new
        {
            ClassName = OptimizationClass( index + 1 ),
            Properties = values.OrderBy( pair => pair.Key, StringComparer.Ordinal ).ToDictionary()
        } ).ToArray();
        var metadata = JsonSerializer.Serialize( new
        {
            Namespace = OptimizationNamespace,
            NextClassId = rules.Length + 1,
            Styles = rules
        } ).Replace( "/", "\\u002F", StringComparison.Ordinal );
        var css = OptimizationHeader + metadata + "\n*/\n\n" + string.Join( "\n\n",
            rules.Select( rule =>
            "." + OptimizationNamespace.TrimEnd( '-' ) + "." + rule.ClassName + " {\n" +
            string.Join( "\n", rule.Properties.Select( pair => $"  {pair.Key}: {pair.Value};" ) ) + "\n}" ) ) + "\n";
        book.Resources[ sheet ] = [ .. Encoding.UTF8.GetBytes( css ) ];
        foreach ( var document in book.AllDocuments.ToArray() )
        {
            var source = book.GetDocumentSource( document.Path );
            var replacement = document.Path == "a.xhtml" ? body : document.Path == "b.xhtml" ? otherBody : null;
            if ( replacement is not null )
            {
                var start = source.IndexOf( '>', source.IndexOf( "<body", StringComparison.Ordinal ) ) + 1;
                source = source[ .. start ] + replacement + source[ source.IndexOf( "</body>", StringComparison.Ordinal ) .. ];
            }
            if ( !source.Contains( "href=\"" + sheet + "\"", StringComparison.Ordinal ) )
            {
                source = source.Replace( "</head>", "<link rel=\"stylesheet\" href=\"" + sheet + "\" /></head>", StringComparison.Ordinal );
            }
            await book.ReplaceDocumentSourceAsync( document.Path, source ).ConfigureAwait( false );
        }
        var reopened = await Book.LoadBytesAsync( "optimization.epub", await book.ExportBytesAsync().ConfigureAwait( false ) ).ConfigureAwait( false );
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

    private static Task<StyleOptimizationPreview> OptimizationPreview( EditingSession session,
        StyleOptimizationMode mode = StyleOptimizationMode.Conservative, StyleOptimizationScope scope = StyleOptimizationScope.EntireEpub, CharacterTarget? selection = null )
        => session.PreviewStyleOptimizationAsync( new( scope, mode, selection?.Path ?? "a.xhtml", selection ) );

    private static async Task CheckRetainedForeignStylesAsync( EditingSession session, StyleOptimizationPreview preview,
        string path, ImmutableArray<byte> bytes )
    {
        await session.ApplyStyleOptimizationAsync( preview ).ConfigureAwait( false );
        Check( OptimizationRuleCount( session.Project.After! ) == 2 && session.Project.After!.Resources[ path ].SequenceEqual( bytes ),
            "Optimization collected a foreign class reference or changed its resource bytes" );
    }

    private static async Task<( EditingSession Session, SourceBuffer Buffer )> OptimizationDraftFixture( string body, string replacement,
        bool duplicateRule = false )
    {
        Dictionary<string, string>[]? properties = duplicateRule ? [ OptimizationProperties(), OptimizationProperties() ] : null;
        var session = await OptimizationFixture( body, properties ).ConfigureAwait( false );
        return ( session, ReplaceRevisionDraftText( session, "a.xhtml", "word", replacement ) );
    }

    private async Task StyleOptimizationChecks()
    {
        await Test( "Paragraph direct formatting and its normalization preserve surrounding lexical source bytes",
            async () =>
            {
                var session = await DirectFixture().ConfigureAwait( false );
                var buffer = session.Open( BookSide.Revision, "a.xhtml" );
                const string untouched = "<!-- lexical boundary --><p   id = 'untouched' >Keep  Č ć.</p>";
                session.UpdateDraft( buffer, buffer.Draft.Replace( "</body>", untouched + "</body>", StringComparison.Ordinal ) );
                await session.ApplyParagraphPropertiesAsync( new( BookSide.Revision, buffer.Path, 0, buffer.Revision ), [ 0 ],
                    new Dictionary<string, string>
                    {
                        [ CssProperties.Color ] = "#123456"
                    } ).ConfigureAwait( false );
                Check( session.Project.After!.GetDocumentSource( buffer.Path ).Contains( untouched, StringComparison.Ordinal ),
                    "A local paragraph edit reserialized surrounding author markup" );
            } ).ConfigureAwait( false );

        await Test( "Repeated local font changes reuse rules and retire unused overrides without adding history steps",
            async () =>
            {
                var session = await DirectFixture().ConfigureAwait( false );
                var initial = session.Project.After!;
                var named = initial.StylesheetPaths.Single();
                var beforeNamed = initial.Resources[ named ];
                foreach ( var family in new[] { "Georgia", "Arial", "Georgia" } )
                {
                    var target = DirectTarget( session );
                    var result = await session.ApplyCharacterStyleAsync( target with
                    {
                        Anchor = target.Active,
                        Active = target.Anchor
                    }, CssProperties.FontFamily, CharacterStyles.FamilyValue( family ) ).ConfigureAwait( false );
                    Check( result.Anchor > result.Active && result.Text[ result.Active .. result.Anchor ] == "word", "Local cleanup moved or reversed the selected word" );
                }
                Check( OptimizationRuleCount( session.Project.After! ) <= 1 && session.Project.After!.Resources[ named ].SequenceEqual( beforeNamed ),
                    "Successive formatting accumulated unused rules or changed a named style" );
                for ( var index = 0; index < 3; index ++ )
                {
                    await session.UndoAsync().ConfigureAwait( false );
                }
                Check( !session.CanUndo, "Background cleanup introduced independent committed Undo steps" );
            } ).ConfigureAwait( false );

        await Test( "Explicit dry run deduplicates owned rules across spine files and commits one reversible transaction",
            async () =>
            {
                var session = await OptimizationFixture( $"<p><span class='{OptimizationClasses( 1 )}'>word</span></p>",
                    [ OptimizationProperties(), OptimizationProperties() ], $"<p><span class='{OptimizationClasses( 2 )}'>Čitanje</span></p>" ).ConfigureAwait( false );
                var before = await HistoryResourcesAsync( session.Project.After! ).ConfigureAwait( false );
                var preview = await OptimizationPreview( session ).ConfigureAwait( false );
                Check( preview.Summary is { Consolidated: > 0, Rules: 1 } && await HistoryMatchesAsync( session.Project.After!, before ).ConfigureAwait( false ),
                    "Dry run changed the book or failed to identify the duplicate rule" );
                await session.ApplyStyleOptimizationAsync( preview ).ConfigureAwait( false );
                var optimized = await HistoryResourcesAsync( session.Project.After! ).ConfigureAwait( false );
                Check( OptimizationRuleCount( session.Project.After! ) == 1 && !session.Project.After!.GetDocumentSource( "b.xhtml" ).Contains( OptimizationClass( 2 ), StringComparison.Ordinal ),
                    "Equivalent classes did not share the deterministic canonical rule" );
                Check( await HistoryMatchesAsync( session.Project.Before!, before ).ConfigureAwait( false ), "Optimization changed the Original" );
                await session.UndoAsync().ConfigureAwait( false );
                Check( await HistoryMatchesAsync( session.Project.After!, before ).ConfigureAwait( false ) && !session.CanUndo, "One Undo did not restore all optimized files" );
                await session.RedoAsync().ConfigureAwait( false );
                Check( await HistoryMatchesAsync( session.Project.After!, optimized ).ConfigureAwait( false ), "Redo did not restore the exact prepared revision" );
            } ).ConfigureAwait( false );

        await Test( "Generated spans merge and flatten while IDs links language comments and authored emphasis remain exact",
            async () =>
            {
                var classes = OptimizationClasses( 1 );
                var protectedMarkup = $"<a id='link' href='#target'><span class='{classes}' lang='sr'>ČĆ</span></a><!-- keep --><em id='target'>meaning</em>";
                var session = await OptimizationFixture( $"<p><span class='{classes}'><span class='{classes}'>word</span></span><span class='{classes}'> tail</span>{protectedMarkup}</p>" ).ConfigureAwait( false );
                var preview = await OptimizationPreview( session ).ConfigureAwait( false );
                Check( preview.Summary is { RemovedSpans: > 0, MergedSpans: > 0 }, "Compatible generated wrappers were not normalized" );
                await session.ApplyStyleOptimizationAsync( preview ).ConfigureAwait( false );
                var after = session.Project.After!;
                var source = after.GetDocumentSource( "a.xhtml" );
                Check( source.Contains( protectedMarkup, StringComparison.Ordinal ) && source.Contains( ">word tail</span>", StringComparison.Ordinal ),
                    "Wrapper normalization changed a semantic boundary or text" );
                var reopened = await Book.LoadBytesAsync( "normalized.epub", await after.ExportBytesAsync().ConfigureAwait( false ) ).ConfigureAwait( false );
                Check( reopened.GetDocumentSource( "a.xhtml" ) == source, "Export or reopen changed the normalized source" );
            } ).ConfigureAwait( false );

        await Test( "Selection scope preserves other passages and maps backward non ASCII selections and readings",
            async () =>
            {
                var session = await OptimizationFixture( $"<p id='first'><span class='{OptimizationClasses( 2 )}'>Čć Ћ</span></p><p id='last'><span class='{OptimizationClasses( 2 )}'>outside</span></p>",
                    [ OptimizationProperties(), OptimizationProperties() ] ).ConfigureAwait( false );
                var source = session.Project.After!.GetDocumentSource( "a.xhtml" );
                var start = source.IndexOf( "Čć Ћ", StringComparison.Ordinal );
                var target = new CharacterTarget( "a.xhtml", source, start + 4, start );
                var preview = await OptimizationPreview( session, scope: StyleOptimizationScope.Selection, selection: target ).ConfigureAwait( false );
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
                Check( file.After[ view.SelectionEnd .. view.SelectionStart ] == "Čć Ћ" && view.Selection!.Direction == SelectionDirection.Backward
                    && view.CodeReading!.Fraction == .3 && view.Position!.SourceOffset == view.SelectionEnd,
                    "Optimization lost the selection's direction, Unicode text or reading anchor" );
                await session.ApplyStyleOptimizationAsync( preview ).ConfigureAwait( false );
                Check( OptimizationRuleCount( session.Project.After! ) == 2 && session.Project.After!.GetDocumentSource( "a.xhtml" ).Contains( $"<p id='last'><span class='{OptimizationClasses( 2 )}'>outside</span></p>", StringComparison.Ordinal ),
                    "Selection scope changed another passage or removed its still-used rule" );
            } ).ConfigureAwait( false );

        await Test( "Ordinary bold and italic variants share a base while metadata and semantic emphasis block substitutions",
            async () =>
            {
                var retained = $"<em><span class='{OptimizationClasses( 3 )}'>semantic</span></em><span id='anchor' class='{OptimizationClasses( 2 )}'>identified</span>";
                var session = await OptimizationFixture( $"<p><span class='{OptimizationClasses( 1 )}'>word</span> <span class='{OptimizationClasses( 2 )}'>italic</span> <span class='{OptimizationClasses( 3 )}'>bold</span> <span class='{OptimizationClasses( 4 )}'>both</span>{retained}</p>",
                    [ OptimizationProperties(), OptimizationProperties( style: "italic" ), OptimizationProperties( weight: "700" ), OptimizationProperties( "bold", "italic" ) ] ).ConfigureAwait( false );
                var preview = await OptimizationPreview( session ).ConfigureAwait( false );
                await session.ApplyStyleOptimizationAsync( preview ).ConfigureAwait( false );
                var source = session.Project.After!.GetDocumentSource( "a.xhtml" );
                Check( source.Contains( "<i>italic</i>", StringComparison.Ordinal ) && source.Contains( "<b>bold</b>", StringComparison.Ordinal )
                    && source.Contains( "<b><i>both</i></b>", StringComparison.Ordinal ) && source.Contains( retained, StringComparison.Ordinal ),
                    "Visual variants were not shared or authored semantics/metadata were rewritten" );
                var after = session.Project.After!;
                Check( !Book.Decode( after.Resources[ DirectSheet( after ) ] ).Contains( OptimizationClass( 4 ), StringComparison.Ordinal ),
                    "A redundant bold/italic-only variant remained after its last use" );
                Check( ComparisonEngine.Compare( session.Project.Before!, after, new() ).Changes.Count == 0,
                    "Visual normalization introduced a text comparison difference" );
            } ).ConfigureAwait( false );

        await Test( "Authored inline boxes and nonordinary weights prevent unsafe visual mark substitutions",
            async () =>
            {
                foreach ( var authoredBox in new[] { true, false } )
                {
                    var variant = authoredBox ? OptimizationProperties( style: "italic" ) : OptimizationProperties( "600", "oblique" );
                    var session = await OptimizationFixture( $"<p><span class='{OptimizationClasses( 1 )}'>word</span><span class='{OptimizationClasses( 2 )}'> variant</span></p>",
                        [ OptimizationProperties(), variant ] ).ConfigureAwait( false );
                    var book = session.Project.After!;
                    if ( authoredBox )
                    {
                        await book.ReplaceDocumentSourceAsync( "a.xhtml", book.GetDocumentSource( "a.xhtml" ).Replace( "</head>", "<style>i { display: block; }</style></head>", StringComparison.Ordinal ) ).ConfigureAwait( false );
                    }
                    var before = book.GetDocumentSource( "a.xhtml" );
                    var preview = await OptimizationPreview( session ).ConfigureAwait( false );
                    await session.ApplyStyleOptimizationAsync( preview ).ConfigureAwait( false );
                    Check( session.Project.After!.GetDocumentSource( "a.xhtml" ) == before && ( !authoredBox || preview.Summary.Skipped > 0 ),
                        "An authored box or nonordinary weight was converted into a visual mark" );
                }
            } ).ConfigureAwait( false );

        await Test( "Unsupported CSS is reported and important inline formatting retains its effective appearance",
            async () =>
            {
                foreach ( var css in new[]
                         {
                             "span:hover { color: black; }", "@media print { span { color: black; } }", "span { color: var(--ink); }"
                         } )
                {
                    var session = await OptimizationFixture( $"<p><span class='{OptimizationClasses( 1 )}'>word</span><span class='{OptimizationClasses( 1 )}'> tail</span></p>" ).ConfigureAwait( false );
                    var book = session.Project.After!;
                    await book.ReplaceDocumentSourceAsync( "a.xhtml", book.GetDocumentSource( "a.xhtml" ).Replace( "</head>", "<style>" + css + "</style></head>", StringComparison.Ordinal ) ).ConfigureAwait( false );
                    var preview = await OptimizationPreview( session ).ConfigureAwait( false );
                    Check( preview.Files.IsEmpty && preview.Notices.Any() && preview.Summary.Skipped > 0, "Uncertain authored CSS was silently rewritten" );
                }
                var important = await OptimizationFixture( $"<p><span id='kept' style='font-family: serif !important' class='{OptimizationClasses( 1 )}'>word</span></p>" ).ConfigureAwait( false );
                var original = DirectValue( important.Project.After!, "#kept", CssProperties.FontFamily );
                await important.ApplyStyleOptimizationAsync( await OptimizationPreview( important ).ConfigureAwait( false ) ).ConfigureAwait( false );
                Check( DirectValue( important.Project.After!, "#kept", CssProperties.FontFamily ) == original
                       && important.Project.After!.GetDocumentSource( "a.xhtml" ).Contains( "style='font-family: serif !important'", StringComparison.Ordinal ),
                    "Inline priority or author bytes changed during optimization" );
            } ).ConfigureAwait( false );

        await Test( "Refactor proposes frequent complete paragraphs and requires an approved named style without altering imported CSS",
            async () =>
            {
                var session = await OptimizationFixture( $"<p id='one' class='bp-body {OptimizationClasses( 1 )}'>word</p><p id='two' class='bp-body {OptimizationClasses( 1 )}'>Čitanje</p>" ).ConfigureAwait( false );
                var book = session.Project.After!;
                await book.ReplaceDocumentSourceAsync( "a.xhtml", book.GetDocumentSource( "a.xhtml" ).Replace( "</head>",
                    "<style>[lang|='sr'] { white-space: normal; }</style></head>", StringComparison.Ordinal ) ).ConfigureAwait( false );
                var before = await HistoryResourcesAsync( session.Project.After! ).ConfigureAwait( false );
                var preview = await OptimizationPreview( session, StyleOptimizationMode.RefactorSuggestions ).ConfigureAwait( false );
                var suggestion = preview.Suggestions.Single();
                Check( suggestion.Paragraphs == 2 && await HistoryMatchesAsync( session.Project.After!, before ).ConfigureAwait( false ), "Refactor changed the maintenance model before approval" );
                await BookStyleRefusedAsync( session, () => session.ApplyStyleOptimizationAsync( preview, suggestion.Style.Id ) ).ConfigureAwait( false );
                await session.ApplyStyleOptimizationAsync( preview, suggestion.Style.Id, "Čitljiv tekst" ).ConfigureAwait( false );
                var style = BookStyles.Catalog( session.Project.After! ).Single( style => style.Id == suggestion.Style.Id );
                Check( style.Name == "Čitljiv tekst" && style.Properties[ CssProperties.FontFamily ] == CssFontFamilies.Monospace
                                                     && XDocument.Parse( session.Project.After!.GetDocumentSource( "a.xhtml" ) ).Descendants().Count( element => ( ( string? ) element.Attribute( "class" ) )?.Contains( style.ClassName, StringComparison.Ordinal ) == true ) == 2,
                    "The approved named style was not shared by its complete paragraph pattern" );
                await CheckStyleUndoAsync( session, before ).ConfigureAwait( false );
            } ).ConfigureAwait( false );

        // Issue #220 (explicit Optimize Styles): optimization keeps valid draft checkpoints and refuses invalid drafts,
        // stale previews and cancellation.
        await Test( "Optimization retains valid draft checkpoints and refuses invalid drafts stale previews and cancellation",
            async () =>
            {
                var ( session, buffer ) = await OptimizationDraftFixture( $"<p><span class='{OptimizationClasses( 2 )}'>word</span></p>", "reč",
                    duplicateRule: true ).ConfigureAwait( false );
                var preview = await OptimizationPreview( session ).ConfigureAwait( false );
                Check( buffer.Modified && buffer.Draft.Contains( OptimizationClass( 2 ), StringComparison.Ordinal ), "Dry run accepted or changed an existing draft" );
                await session.ApplyStyleOptimizationAsync( preview ).ConfigureAwait( false );
                await session.UndoAsync().ConfigureAwait( false );
                Check( session.Project.After!.GetDocumentSource( "a.xhtml" ).Contains( "reč", StringComparison.Ordinal ), "Undo of optimization lost its preceding valid draft" );
                await session.UndoAsync().ConfigureAwait( false );
                Check( session.Project.After!.GetDocumentSource( "a.xhtml" ).Contains( "word", StringComparison.Ordinal ), "The draft checkpoint did not retain its own Undo step" );
                var current = await OptimizationPreview( session ).ConfigureAwait( false );
                session.UpdateDraft( buffer, buffer.Draft + "<!-- newer -->" );
                await BookStyleRefusedAsync( session, () => session.ApplyStyleOptimizationAsync( current ) ).ConfigureAwait( false );
                session.UpdateDraft( buffer, buffer.Draft + "<" );
                await BookStyleRefusedAsync( session, () => OptimizationPreview( session ) ).ConfigureAwait( false );
                using var cancel = new CancellationTokenSource();
                await cancel.CancelAsync().ConfigureAwait( false );
                var canceled = false;
                buffer.Discard();
                try
                {
                    await session.PreviewStyleOptimizationAsync( new( StyleOptimizationScope.EntireEpub, StyleOptimizationMode.Consolidate ), cancel.Token ).ConfigureAwait( false );
                }
                catch ( OperationCanceledException )
                {
                    canceled = true;
                }
                Check( canceled, "A canceled preview continued analyzing or mutating the revision" );
            } ).ConfigureAwait( false );

        await Test( "Late background results cannot clobber newer drafts and accepted cleanup shares the latest draft Undo",
            async () =>
            {
                var ( session, buffer ) = await OptimizationDraftFixture( $"<p><span class='{OptimizationClasses( 1 )}'>word</span><span class='{OptimizationClasses( 1 )}'> tail</span></p>", "first" ).ConfigureAwait( false );
                var firstTask = session.PreviewDraftStyleOptimizationAsync( buffer );
                var preceding = buffer.Draft;
                session.UpdateDraft( buffer, buffer.Draft.Replace( "first", "newest", StringComparison.Ordinal ) );
                var first = await firstTask.ConfigureAwait( false );
                Check( first is not null && !session.ApplyDraftStyleOptimization( first ), "A stale optimizer result replaced the latest draft" );
                var latest = await session.PreviewDraftStyleOptimizationAsync( buffer ).ConfigureAwait( false );
                Check( latest is not null && session.ApplyDraftStyleOptimization( latest ) && buffer.Draft.Contains( ">newest tail</span>", StringComparison.Ordinal ),
                    "Current background cleanup failed to merge the edited region" );
                var normalized = buffer.Draft;
                Check( session.UndoDraft( buffer ) && buffer.Draft == preceding, "Background cleanup created a separate draft Undo step" );
                Check( session.RedoDraft( buffer ) && buffer.Draft == normalized && !session.CanUndo, "Redo or committed history was polluted by background cleanup" );
            } ).ConfigureAwait( false );

        await Test( "Apply retains newer draft classes when an optional cleanup candidate would have collected their rules",
            async () =>
            {
                var ( session, buffer ) = await OptimizationDraftFixture( $"<p><span class='{OptimizationClasses( 1 )}'>word</span><span class='{OptimizationClasses( 1 )}'> tail</span></p>", "captured",
                    duplicateRule: true ).ConfigureAwait( false );
                var applying = session.ApplyDraftsAsync();
                var newest = buffer.Draft.Replace( "captured", "newest", StringComparison.Ordinal )
                    .Replace( OptimizationClass( 1 ), OptimizationClass( 2 ), StringComparison.Ordinal );
                session.UpdateDraft( buffer, newest );
                await applying.ConfigureAwait( false );
                Check( buffer.Draft == newest && buffer.Modified && buffer.Baseline.Contains( "captured", StringComparison.Ordinal )
                       && session.Project.After!.GetDocumentSource( "a.xhtml" ).Contains( "captured", StringComparison.Ordinal )
                       && OptimizationRuleCount( session.Project.After ) == 2,
                    "Optional cleanup dropped a newer draft or its required class definition" );
            } ).ConfigureAwait( false );

        await Test( "Optimization refuses XML names changed by the HTML proof model",
            async () =>
            {
                ( string Open, string Close, string Css )[] contexts =
                [
                    ( "<DIV>", "</DIV>", "div { font-family: monospace; }" ),
                    ( "<div CLASS='inherited'>", "</div>", ".inherited { font-family: monospace; }" ),
                    ( "<h:div xmlns:h='http://www.w3.org/1999/xhtml'>", "</h:div>", "div { font-family: monospace; }" ),
                    ( "<div xmlns:epub='http://www.idpf.org/2007/ops' epub:type='chapter'>", "</div>",
                        "@namespace epub 'http://www.idpf.org/2007/ops'; [epub|type] { font-family: monospace; }" ),
                    ( "<div xmlns:epub='http://www.idpf.org/2007/ops' epub:type='chapter'>", "</div>",
                        "[*|type] { font-family: monospace; }" )
                ];
                foreach ( var context in contexts )
                {
                    var paragraphs = $"<p class='{OptimizationClasses( 1 )}'>word</p><p class='{OptimizationClasses( 1 )}'>tail</p>";
                    var session = await OptimizationFixture( context.Open + paragraphs + context.Close ).ConfigureAwait( false );
                    var book = session.Project.After!;
                    await book.ReplaceDocumentSourceAsync( "a.xhtml", book.GetDocumentSource( "a.xhtml" ).Replace( "</head>",
                        "<style>" + context.Css + "</style></head>", StringComparison.Ordinal ) ).ConfigureAwait( false );
                    var before = await HistoryResourcesAsync( book ).ConfigureAwait( false );
                    foreach ( var mode in Enum.GetValues<StyleOptimizationMode>() )
                    {
                        var preview = await OptimizationPreview( session, mode, StyleOptimizationScope.CurrentHtml ).ConfigureAwait( false );
                        Check( preview.Files.IsEmpty && preview.Suggestions.IsEmpty
                                                     && ( mode == StyleOptimizationMode.RefactorSuggestions || preview.Summary.Skipped > 0 )
                                                     && await HistoryMatchesAsync( session.Project.After!, before ).ConfigureAwait( false ),
                            "Optimization trusted HTML-normalized XML names or changed the rejected source" );
                    }
                }
            } ).ConfigureAwait( false );

        await Test( "Unknown foreign XML encodings retain uncertain rules without aborting optimization",
            async () =>
            {
                var session = await OptimizationFixture( $"<p class='{OptimizationClasses( 2 )}'>word</p>",
                    [ OptimizationProperties(), OptimizationProperties() ] ).ConfigureAwait( false );
                const string path = "unknown-encoding.xml";
                var bytes = Encoding.UTF8.GetBytes( $"<?xml version='1.0' encoding='bookproof-unknown-encoding'?><foreign class='{OptimizationClass( 2 )}' />" ).ToImmutableArray();
                session.Project.After!.Resources[ path ] = bytes;
                var preview = await OptimizationPreview( session ).ConfigureAwait( false );
                Check( preview.Notices.Any( notice => notice.Path == path && notice.Message == ErrorText.OptimizationUncertainReferences ),
                    "An unsupported resource encoding did not report uncertain class references" );
                await CheckRetainedForeignStylesAsync( session, preview, path, bytes ).ConfigureAwait( false );
            } ).ConfigureAwait( false );

        await Test( "Wide XML resources with unusual extensions keep generated rules and their exact bytes",
            async () =>
            {
                Encoding[] encodings =
                [
                    new UnicodeEncoding( true, false, true ),
                    new UnicodeEncoding( false, false, true ),
                    new UTF32Encoding( true, false, true ),
                    new UTF32Encoding( false, false, true ),
                    new UTF32Encoding( true, true, true )
                ];
                foreach ( var encoding in encodings )
                {
                    foreach ( var leading in new[] { "", " \n\t" } )
                    {
                        var session = await OptimizationFixture( $"<p><span class='{OptimizationClasses( 2 )}'>word</span></p>",
                            [ OptimizationProperties(), OptimizationProperties() ] ).ConfigureAwait( false );
                        var bytes = encoding.GetPreamble().Concat( encoding.GetBytes( leading +
                            $"<svg xmlns='http://www.w3.org/2000/svg'><text class='{OptimizationClass( 2 )}'>Čć Ћ</text></svg>" ) ).ToImmutableArray();
                        const string path = "foreign-markup.data";
                        session.Project.After!.Resources[ path ] = bytes;
                        var preview = await OptimizationPreview( session ).ConfigureAwait( false );
                        await CheckRetainedForeignStylesAsync( session, preview, path, bytes ).ConfigureAwait( false );
                    }
                }
            } ).ConfigureAwait( false );

        await Test( "Class liveness retains foreign SVG references and history invalidates cached counts after a copied resource is removed",
            async () =>
            {
                var session = await OptimizationFixture( $"<p><span class='{OptimizationClasses( 2 )}'>word</span></p>", [ OptimizationProperties(), OptimizationProperties() ] ).ConfigureAwait( false );
                session.Project.After!.Resources[ "sprite.svg" ] = [ .. Encoding.UTF8.GetBytes( $"<svg xmlns='http://www.w3.org/2000/svg'><text class='{OptimizationClasses( 2 )}'>foreign</text></svg>" ) ];
                await session.ApplyStyleOptimizationAsync( await OptimizationPreview( session ).ConfigureAwait( false ) ).ConfigureAwait( false );
                Check( OptimizationRuleCount( session.Project.After! ) == 2, "A class referenced outside XHTML was collected" );
                session.Project.After!.Resources.Remove( "sprite.svg" );
                await session.ApplyStyleOptimizationAsync( await OptimizationPreview( session ).ConfigureAwait( false ) ).ConfigureAwait( false );
                Check( OptimizationRuleCount( session.Project.After! ) == 1, "A removed resource left stale class counts" );
                await session.UndoAsync().ConfigureAwait( false );
                Check( OptimizationRuleCount( session.Project.After! ) == 2, "Undo lost the pre-collection generated catalog" );
            } ).ConfigureAwait( false );

        await Test( "Large multi spine background normalization touches only the edited paragraph and preserves all other resource bytes",
            async () =>
            {
                var body = string.Concat( Enumerable.Range( 0, 120 ).Select( Paragraph ) );
                var additional = Enumerable.Range( 0, 16 ).Select( index => ( $"chapter-{index}.xhtml", Paragraph( index ) ) ).ToArray();
                var session = await OptimizationFixture( body, additional: additional ).ConfigureAwait( false );
                var before = await HistoryResourcesAsync( session.Project.After! ).ConfigureAwait( false );
                var buffer = session.Open( BookSide.Revision, "a.xhtml" );
                session.UpdateDraft( buffer, buffer.Draft.Replace( "word60", "changed60", StringComparison.Ordinal ) );
                var result = await session.PreviewDraftStyleOptimizationAsync( buffer ).ConfigureAwait( false );
                Check( result is not null && session.ApplyDraftStyleOptimization( result ), "The changed paragraph produced no incremental cleanup" );
                Check( buffer.Draft.Contains( Paragraph( 59 ), StringComparison.Ordinal ) && buffer.Draft.Contains( Paragraph( 61 ), StringComparison.Ordinal )
                    && XDocument.Parse( buffer.Draft ).Descendants().Count( element => element.Name.LocalName == "span" ) == 239,
                    "A local edit optimized unrelated paragraphs" );
                Check( session.Project.After!.Documents.Count == 18 && await HistoryMatchesAsync( session.Project.After!, before ).ConfigureAwait( false ),
                    "Background draft cleanup rewrote committed spine resources" );
                await session.ApplyDraftsAsync().ConfigureAwait( false );
                var after = session.Project.After!;
                Check( before.Where( pair => pair.Key != "a.xhtml" ).All( pair => after.Resources[ pair.Key ].SequenceEqual( pair.Value ) ),
                    "Applying one normalized draft changed an unrelated resource" );
                return;
                string Paragraph( int index ) => $"<p id='p{index}'><span class='{OptimizationClasses( 1 )}'>word{index}</span><span class='{OptimizationClasses( 1 )}'> Čć</span></p>";
            } ).ConfigureAwait( false );
    }
}
