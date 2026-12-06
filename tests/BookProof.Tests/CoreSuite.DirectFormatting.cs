using AngleSharp.Dom;

namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private static async Task<EditingSession> DirectFixture( string? body = null, string css = "", ( string Path, string Body )[]? additional = null )
    {
        var book = await ChapterBook( [
            ( "a.xhtml", body ?? "<p id='one' class='bp-body'>Alpha <strong id='meaning'>word</strong> tail.</p><p id='two' class='bp-body'>Other paragraph.</p>" ),
            ( "b.xhtml", "<p id='three' class='bp-body'>Other file.</p>" ), .. ( additional ?? [] ) ] );
        if ( css.Length > 0 )
        {
            await book.ReplaceDocumentSourceAsync( "a.xhtml", book.GetDocumentSource( "a.xhtml" ).Replace( "</head>", "<style>" + css + "</style></head>", StringComparison.Ordinal ) );
        }

        var setup = new EditingSession( new ReviewProject
        {
            After = book
        } );
        await setup.ModifyStyleAsync( BookStyles.Copy( BookStyles.Defaults.Single( style => style.Id == BookStyles.BodyId ) ) );
        var ready = await Book.LoadBytesAsync( "direct.epub", await setup.Project.After!.ExportBytesAsync() );
        return new( new ReviewProject
        {
            Before = ready,
            After = ready
        } );
    }

    private static async Task<EditingSession> DirectFontFixture( string? body = null, string css = "" )
    {
        var session = await DirectFixture( body, css );
        await session.ApplyCharacterStyleAsync( DirectTarget( session ), CssProperties.FontFamily, CssFontFamilies.Monospace );
        return session;
    }

    private static CharacterTarget DirectTarget( EditingSession session, string path = "a.xhtml", string text = "word" )
    {
        var source = session.Project.After!.GetDocumentSource( path );
        var start = source.IndexOf( text + "<", StringComparison.Ordinal );
        return new( path, source, start, start + text.Length );
    }

    private static string DirectSheet( Book book ) => book.StylesheetPaths.Single( path =>
        Book.Decode( book.Resources[ path ] ).StartsWith( "/* BookProof direct formatting v1\n", StringComparison.Ordinal ) );

    private static string? DirectValue( Book book, string selector, string property, string path = "a.xhtml" )
    {
        using var model = new DesignDocument( book.GetDocumentSource( path ), book, path );
        var target = model.Body!.QuerySelector( selector )!;
        return DesignDocument.ComputedValue( target, property );
    }

    private static async Task StyleHistoryRoundtripAsync( EditingSession session, Dictionary<string, byte[]> before, string selector, bool onlyEdit = false )
    {
        await session.UndoAsync();
        Check( await HistoryMatchesAsync( session.Project.After!, before ) && ( !onlyEdit || !session.CanUndo ), "One Undo did not restore the complete preceding book" );
        await session.RedoAsync();
        CheckDirectValue( session.Project.After!, selector, CssProperties.FontFamily, CssFontFamilies.Monospace, "Redo lost the requested font" );
    }

    private static void CheckDirectValue( Book book, string selector, string property, string expected, string message )
        => Check( DirectValue( book, selector, property ) == expected, message );

    private static bool HasUnapprovedClass( Book book, ValidationProfile profile, string? value = null ) => EditConformance.Findings( book, profile ).Profile.Keys
        .Any( finding => finding.Rule == "UnapprovedClass" && ( value is null || finding.Value == "." + value ) );

    private async Task DirectFormattingChecks()
    {
        await Test( "Direct text formatting keeps named CSS other paragraphs and other XHTML bytes unchanged through export and history",
            async () =>
            {
                var session = await DirectFixture();
                var original = session.Project.Before!;
                var before = await HistoryResourcesAsync( original );
                var named = original.StylesheetPaths.Single();
                var target = DirectTarget( session );
                var result = await session.ApplyCharacterStyleAsync( target, CssProperties.FontFamily, CssFontFamilies.Monospace );
                var after = session.Project.After!;
                Check( after.Resources[ named ].SequenceEqual( before[ named ] ), "A local font edit changed the named stylesheet" );
                Check( after.Resources[ "b.xhtml" ].SequenceEqual( before[ "b.xhtml" ] ), "A local font edit rewrote an unrelated XHTML resource" );
                Check( after.GetDocumentSource( "a.xhtml" ) == result.Text && result.Text[ result.Anchor .. result.Active ] == "word", "The selected text or its source range changed" );
                Check( DirectValue( after, "#meaning span", CssProperties.FontFamily ) == CssFontFamilies.Monospace, "The selected text did not receive its font" );
                Check( DirectValue( after, "#two", CssProperties.FontFamily ) == DirectValue( original, "#two", CssProperties.FontFamily ), "The shared style's other consumer changed" );
                var sheet = DirectSheet( after );
                Check( !Book.Decode( after.Resources[ sheet ] ).Contains( "!important", StringComparison.Ordinal ), "The generated CSS forced every declaration important" );
                var reopened = await Book.LoadBytesAsync( "roundtrip.epub", await after.ExportBytesAsync() );
                Check( DirectValue( reopened, "#meaning span", CssProperties.FontFamily ) == CssFontFamilies.Monospace, "Export lost the selected font" );
                Check( await HistoryMatchesAsync( original, before ), "Formatting changed the Original book" );
                await StyleHistoryRoundtripAsync( session, before, "#meaning span", onlyEdit: true );
            } );

        await Test( "A shared direct layer links each edited XHTML and round trips both files while Undo isolates the last edit",
            async () =>
            {
                var session = await DirectFontFixture();
                var firstSource = session.Project.After!.GetDocumentSource( "a.xhtml" );
                var secondTarget = DirectTarget( session, "b.xhtml", "Other file." );
                await session.ApplyCharacterStyleAsync( secondTarget, CssProperties.FontFamily, CssFontFamilies.Monospace );
                var formatted = session.Project.After!;
                var ownedPath = DirectSheet( formatted );
                Check( formatted.GetDocumentSource( "a.xhtml" ) == firstSource, "Formatting a second file rewrote the first file" );
                Check( formatted.StylesheetPaths.Count( path => path == ownedPath ) == 1, "Formatting another file duplicated the direct layer" );
                var reopened = await Book.LoadBytesAsync( "multiple.epub", await formatted.ExportBytesAsync() );
                foreach ( var ( path, selector ) in new[] { ( "a.xhtml", "#meaning span" ), ( "b.xhtml", "#three span" ) } )
                {
                    Check( DirectValue( reopened, selector, CssProperties.FontFamily, path ) == CssFontFamilies.Monospace, "Export lost a resource's direct stylesheet link" );
                }

                await session.UndoAsync();
                Check( session.Project.After!.GetDocumentSource( "b.xhtml" ) == secondTarget.Source, "Undo retained the second file's direct formatting" );
                Check( session.Project.After.GetDocumentSource( "a.xhtml" ) == firstSource, "Undo removed the preceding file's formatting" );
            } );

        await Test( "Local paragraph spacing and alignment override normal named rules without changing their other consumers",
            async () =>
            {
                var session = await DirectFixture();
                var before = await HistoryResourcesAsync( session.Project.After! );
                var buffer = session.Open( BookSide.Revision, "a.xhtml" );
                var selected = new ParagraphSelection( BookSide.Revision, buffer.Path, 0, buffer.Revision );
                await session.ApplyParagraphPropertiesAsync( selected, [ 0 ], new Dictionary<string, string>
                {
                    [ CssProperties.LineHeight ] = "1.5",
                    [ CssProperties.MarginTop ] = "12px",
                    [ CssProperties.TextAlign ] = "justify"
                } );
                var after = session.Project.After!;
                Check( DirectValue( after, "#one", CssProperties.TextAlign ) == "justify", "The named style overruled the selected paragraph's alignment" );
                Check( DirectValue( after, "#one", CssProperties.MarginTop ) == "12px", "The selected paragraph did not receive its spacing" );
                Check( DirectValue( after, "#two", CssProperties.MarginTop ) == DirectValue( session.Project.Before!, "#two", CssProperties.MarginTop ), "Spacing propagated to another paragraph" );
                Check( XDocument.Parse( after.GetDocumentSource( "a.xhtml" ) ).Descendants().Single( element => ( string? ) element.Attribute( "id" ) == "meaning" ).Name.LocalName == "strong",
                    "Paragraph formatting removed author semantics" );
                await CheckStyleUndoAsync( session, before );
            } );

        await Test( "Replacing one local property retains independent properties classes IDs and author attributes on the same span",
            async () =>
            {
                var session = await DirectFixture( "<p class='bp-body'><span id='word' class='keep' title='author'>word</span></p>" );
                await session.ApplyCharacterPropertiesAsync( DirectTarget( session ), new Dictionary<string, string>
                {
                    [ CssProperties.FontFamily ] = CssFontFamilies.Monospace,
                    [ CssProperties.Color ] = "#123456"
                } );
                var color = DirectValue( session.Project.After!, "#word", CssProperties.Color );
                await session.ApplyCharacterStyleAsync( DirectTarget( session ), CssProperties.FontSize, "24px" );
                await session.ApplyCharacterStyleAsync( DirectTarget( session ), CssProperties.FontFamily, CssFontFamilies.Serif );
                var after = session.Project.After!;
                Check( DirectValue( after, "#word", CssProperties.FontFamily ) == CssFontFamilies.Serif, "The font family did not change" );
                Check( DirectValue( after, "#word", CssProperties.Color ) == color && DirectValue( after, "#word", CssProperties.FontSize ) == "24px", "Replacing a font discarded independent local color or size" );
                var span = XDocument.Parse( after.GetDocumentSource( "a.xhtml" ) ).Descendants().Single( element => ( string? ) element.Attribute( "id" ) == "word" );
                Check( span.Attribute( "class" )!.Value.Split( ' ' ).Contains( "keep" ) && span.Attribute( "title" )?.Value == "author", "A local edit discarded author attributes or classes" );
                Check( span.Value == "word", "A local edit changed the selected text" );
            } );

        await Test( "Stronger author selectors important declarations and inline styles refuse direct formatting atomically",
            async () =>
            {
                foreach ( var ( css, attribute ) in new[]
                         {
                             ( "#word { font-family: serif; }", "" ),
                             ( ".keep { font-family: serif !important; }", "" ),
                             ( "", " style='font-family: serif'" )
                         } )
                {
                    var session = await DirectFixture( "<p class='bp-body'><span id='word' class='keep'" + attribute + ">word</span></p>", css );
                    var revision = session.Project.After!;
                    var before = await HistoryResourcesAsync( revision );
                    var refused = false;
                    try
                    {
                        await session.ApplyCharacterStyleAsync( DirectTarget( session ), CssProperties.FontFamily, CssFontFamilies.Monospace );
                    }
                    catch ( InvalidDataException )
                    {
                        refused = true;
                    }

                    Check( refused, "A stronger author declaration became a silent direct-formatting no-op" );
                    Check( ReferenceEquals( revision, session.Project.After ) && !session.CanUndo, "A refused style changed the live book or its history" );
                    Check( await HistoryMatchesAsync( revision, before ), "A refused style partially changed resources" );
                }
            } );

        await Test( "An inherited important declaration does not prevent a normal local declaration on the selected child",
            async () =>
            {
                var session = await DirectFontFixture( css: "#one { font-family: serif !important; }" );
                Check( DirectValue( session.Project.After!, "#meaning span", CssProperties.FontFamily ) == CssFontFamilies.Monospace, "Inherited importance was mistaken for a child-level cascade conflict" );
                Check( DirectValue( session.Project.After!, "#one", CssProperties.FontFamily ) == CssFontFamilies.Serif, "The local style changed the ancestor" );
            } );

        await Test( "Generated class approval requires intact owned metadata allowed properties and the explicit profile setting",
            async () =>
            {
                var session = await DirectFontFixture();
                var after = session.Project.After!;
                var profile = session.Project.Profile;
                Check( !HasUnapprovedClass( after, profile ), "Verified generated classes were rejected by the default profile" );
                var restricted = profile with
                {
                    AllowGeneratedStyleClasses = false
                };
                Check( HasUnapprovedClass( after, restricted ), "The profile could not forbid generated classes" );
                var forbiddenFont = profile with
                {
                    AllowedCssProperties = ValidationProfile.Set( profile.AllowedCssProperties.Where( property => property != CssProperties.FontFamily ) )
                };
                Check( HasUnapprovedClass( after, forbiddenFont ), "Owned metadata bypassed a forbidden CSS property" );
                var source = after.GetDocumentSource( "a.xhtml" ).Replace( "word</span>", "word</span><span class='bp-d-forged-1'>forged</span>", StringComparison.Ordinal );
                await after.ReplaceDocumentSourceAsync( "a.xhtml", source );
                Check( HasUnapprovedClass( after, profile, "bp-d-forged-1" ), "A class prefix bypassed profile validation" );

                var blocked = await DirectFixture();
                blocked.ChangeValidationProfile( blocked.Project.Profile with
                {
                    AllowGeneratedStyleClasses = false
                } );
                var revision = blocked.Project.After;
                try
                {
                    await blocked.ApplyCharacterStyleAsync( DirectTarget( blocked ), CssProperties.FontFamily, CssFontFamilies.Monospace );
                    Check( false, "Direct formatting ignored a profile that forbids generated classes" );
                }
                catch ( InvalidOperationException )
                {
                }
                Check( ReferenceEquals( revision, blocked.Project.After ) && !blocked.CanUndo, "A profile refusal committed a style" );
            } );

        // Issue #218 (direct formatting apart from named styles): edited generated CSS and cancelled formatting keep the
        // existing resources and history.
        await Test( "Edited generated CSS and canceled formatting preserve the existing resources and history",
            async () =>
            {
                var session = await DirectFontFixture();
                var revision = session.Project.After!;
                var sheet = DirectSheet( revision );
                revision.Resources[ sheet ] = [ .. Encoding.UTF8.GetBytes( Book.Decode( revision.Resources[ sheet ] ) + "/* author edit */" ) ];
                var before = await HistoryResourcesAsync( revision );
                var history = session.HistoryCount;
                try
                {
                    await session.ApplyCharacterStyleAsync( DirectTarget( session ), CssProperties.FontSize, "24px" );
                    Check( false, "An externally edited direct stylesheet was overwritten" );
                }
                catch ( InvalidDataException )
                {
                }
                using var cancellation = new CancellationTokenSource();
                await cancellation.CancelAsync();
                try
                {
                    await session.ApplyCharacterStyleAsync( DirectTarget( session ), CssProperties.FontSize, "24px", cancellation.Token );
                    Check( false, "A canceled direct edit completed" );
                }
                catch ( OperationCanceledException )
                {
                }
                Check( ReferenceEquals( revision, session.Project.After ) && session.HistoryCount == history, "A refused edit changed the book or history" );
                Check( await HistoryMatchesAsync( revision, before ), "A refused edit changed resources" );
            } );

        await Test( "Visual bold and italic author b and i while preserving semantic strong em links languages and IDs",
            () =>
            {
                var source = XhtmlSource( "<p><strong id='importance'>word</strong> <em id='emphasis' lang='sr'>other</em> <a id='link' href='#importance'>plain</a></p>" );
                var selection = InlineTextSelection( source, "word", "plain" );
                var bold = SourceInlineFormatting.Toggle( source, selection.Anchor, selection.Active, InlineFormat.Bold );
                var italic = SourceInlineFormatting.Toggle( bold.Text, bold.Anchor, bold.Active, InlineFormat.Italic );
                var xml = XDocument.Parse( italic.Text );
                Check( xml.Descendants().Any( element => element.Name.LocalName == "b" ), "Visual bold did not use b" );
                Check( xml.Descendants().Any( element => element.Name.LocalName == "i" ), "Visual italic did not use i" );
                var cleared = SourceInlineFormatting.Clear( italic.Text, italic.Anchor, italic.Active );
                xml = XDocument.Parse( cleared.Text );
                Check( ListElement( xml, "importance" ).Name.LocalName == "strong", "Clearing visual formatting removed semantic importance" );
                Check( ListElement( xml, "emphasis" ).Name.LocalName == "em" && ListElement( xml, "emphasis" ).Attribute( "lang" )?.Value == "sr", "Clearing visual formatting removed emphasis or language" );
                Check( ListElement( xml, "link" ).Attribute( "href" )?.Value == "#importance", "Formatting changed the link" );
                Check( xml.Root!.Value == XDocument.Parse( source ).Root!.Value, "Formatting changed text" );
                return Task.CompletedTask;
            } );
    }
}
