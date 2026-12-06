namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private static ParagraphSelection PromotionParagraph( EditingSession session, int index = 0 )
    {
        var buffer = session.Open( BookSide.Revision, "a.xhtml" );
        return new( buffer.Side, buffer.Path, index, buffer.Revision );
    }

    private static StyleUpdatePreview PromotionPreview( EditingSession session, DocumentSelection? range = null )
        => session.PreviewStyleUpdate( PromotionParagraph( session ), BookStyles.BodyId, range );

    private static readonly ImmutableDictionary<string, string> PromotedFont = new Dictionary<string, string>
    {
        [ CssProperties.FontFamily ] = CssFontFamilies.Monospace,
        [ CssProperties.FontSize ] = "14pt"
    }.ToImmutableDictionary( StringComparer.Ordinal );

    private async Task StylePromotionChecks()
    {
        await Test( "Explicit named style promotion propagates chosen local properties and keeps independent color with one complete Undo",
            async () =>
            {
                var session = await DirectFixture().ConfigureAwait( false );
                await session.ApplyParagraphPropertiesAsync( PromotionParagraph( session ), [ 0 ], PromotedFont.Add( CssProperties.Color, "#123456" ) ).ConfigureAwait( false );
                var locallyFormatted = session.Project.After!;
                var localColor = DirectValue( locallyFormatted, "#one", CssProperties.Color );
                Check( DirectValue( locallyFormatted, "#two", CssProperties.FontFamily ) != CssFontFamilies.Monospace, "A local edit already changed another style consumer" );
                var beforePromotion = await HistoryResourcesAsync( locallyFormatted ).ConfigureAwait( false );
                var preview = PromotionPreview( session );
                Check( preview is { Consumers: 3, Properties.Length: 3 }, "The preview copied incidental computed CSS or omitted style consumers" );
                await session.UpdateStyleFromSelectionAsync( preview, PromotedFont ).ConfigureAwait( false );
                var after = session.Project.After!;
                var named = BookStyles.Catalog( after ).Single( style => style.Id == BookStyles.BodyId );
                Check( named.Properties[ CssProperties.FontFamily ] == CssFontFamilies.Monospace && named.Properties[ CssProperties.FontSize ] == "14pt", "The named rule did not receive the chosen delta" );
                Check( !named.Properties.ContainsKey( CssProperties.Color ), "An unchecked local color became global" );
                Check( DirectValue( after, "#two", CssProperties.FontFamily ) == CssFontFamilies.Monospace, "Another named-style consumer did not acquire the font" );
                Check( DirectValue( after, "#one", CssProperties.Color ) == localColor, "Promotion lost an independent local color" );
                using ( var model = new DesignDocument( after.GetDocumentSource( "a.xhtml" ), after, "a.xhtml" ) )
                {
                    var font = CssInspection.Inspect( model, model.Body!.QuerySelector( "#one" )!, "a.xhtml" ).Single( value => value.Property == CssProperties.FontFamily );
                    Check( font.Declarations.Single( declaration => declaration.Applied ).Selector == named.Selector, "A redundant local font still hides the named rule" );
                }

                var reopened = await Book.LoadBytesAsync( "promoted.epub", await after.ExportBytesAsync().ConfigureAwait( false ) ).ConfigureAwait( false );
                Check( DirectValue( reopened, "#three", CssProperties.FontFamily, "b.xhtml" ) == CssFontFamilies.Monospace, "Export lost the shared style in another resource" );
                await StyleHistoryRoundtripAsync( session, beforePromotion, "#two" ).ConfigureAwait( false );
            } ).ConfigureAwait( false );

        await Test( "A text selection promotes its generated font without consuming unrelated local size or semantic owners",
            async () =>
            {
                var session = await DirectFontFixture().ConfigureAwait( false );
                await session.ApplyCharacterStyleAsync( DirectTarget( session ), CssProperties.FontSize, "24px" ).ConfigureAwait( false );
                var target = DirectTarget( session );
                using var model = new DesignDocument( target.Source, session.Project.After, target.Path );
                var range = new DocumentSelection( model.LocationAtSource( BookSide.Revision, target.Path, target.Active ),
                    model.LocationAtSource( BookSide.Revision, target.Path, target.Anchor ) );
                var preview = PromotionPreview( session, range );
                await session.UpdateStyleFromSelectionAsync( preview, new Dictionary<string, string>
                {
                    [ CssProperties.FontFamily ] = CssFontFamilies.Monospace
                } ).ConfigureAwait( false );
                var after = session.Project.After!;
                Check( DirectValue( after, "#meaning span", CssProperties.FontSize ) == "24px", "A text promotion consumed independent local size" );
                Check( DirectValue( after, "#two", CssProperties.FontFamily ) == CssFontFamilies.Monospace, "A text promotion did not update the shared rule" );
                Check( ListElement( XDocument.Parse( after.GetDocumentSource( target.Path ) ), "meaning" ).Name.LocalName == "strong", "Promotion removed the semantic text owner" );
            } ).ConfigureAwait( false );

        await Test( "Mixed local values are explicit choices and properties absent from the local delta cannot be promoted",
            async () =>
            {
                var session = await DirectFixture().ConfigureAwait( false );
                await session.ApplyParagraphPropertiesAsync( PromotionParagraph( session ), [ 0 ], PromotedFont ).ConfigureAwait( false );
                using var model = new DesignDocument( session.Project.After!.GetDocumentSource( "a.xhtml" ), session.Project.After, "a.xhtml" );
                var first = new DocumentLocation( BookSide.Revision, "a.xhtml", "one" )
                {
                    BlockIndex = 0
                };
                var last = new DocumentLocation( BookSide.Revision, "a.xhtml", "two", model.Blocks[ 1 ].TextContent.Length )
                {
                    BlockIndex = 1
                };
                var preview = PromotionPreview( session, new( first, last ) );
                Check( preview.Properties.All( property => property.Mixed && property.Values.Contains( null ) ), "Missing local values were silently taken from computed defaults" );
                var revision = session.Project.After;
                try
                {
                    await session.UpdateStyleFromSelectionAsync( preview, new Dictionary<string, string>
                    {
                        [ CssProperties.MarginTop ] = "12px"
                    } ).ConfigureAwait( false );
                    Check( false, "An incidental computed property was promoted" );
                }
                catch ( InvalidDataException )
                {
                }

                Check( ReferenceEquals( revision, session.Project.After ), "An unsupported promotion replaced the book" );
                await session.UpdateStyleFromSelectionAsync( preview, PromotedFont ).ConfigureAwait( false );
                CheckDirectValue( session.Project.After!, "#two", CssProperties.FontFamily, CssFontFamilies.Monospace, "The explicit choice for a mixed value was not honored" );
            } ).ConfigureAwait( false );

        await Test( "A relative declaration remains local when removing it would change inherited computed appearance",
            async () =>
            {
                var session = await DirectFixture().ConfigureAwait( false );
                await session.ApplyCharacterStyleAsync( DirectTarget( session ), CssProperties.FontSize, "1.5em" ).ConfigureAwait( false );
                await session.UpdateStyleFromSelectionAsync( PromotionPreview( session ), new Dictionary<string, string>
                {
                    [ CssProperties.FontSize ] = "1.5em"
                } ).ConfigureAwait( false );
                var after = session.Project.After!;
                var span = XDocument.Parse( after.GetDocumentSource( "a.xhtml" ) ).Descendants().Single( element => element.Name.LocalName == "span" );
                Check( span.Attribute( "class" ) is not null, "Declaration-text equality incorrectly removed an inheritance-dependent local override" );
                Check( DirectValue( after, "#meaning span", CssProperties.FontSize ) != DirectValue( after, "#one", CssProperties.FontSize ), "The relative child context was flattened" );
            } ).ConfigureAwait( false );

        await Test( "A stronger author rule in a named-style consumer refuses the whole update without overwriting author CSS",
            async () =>
            {
                var session = await DirectFontFixture( css: "#two { font-family: serif !important; }" ).ConfigureAwait( false );
                var revision = session.Project.After!;
                var resources = await HistoryResourcesAsync( revision ).ConfigureAwait( false );
                var history = session.HistoryCount;
                try
                {
                    await session.UpdateStyleFromSelectionAsync( PromotionPreview( session ), new Dictionary<string, string>
                    {
                        [ CssProperties.FontFamily ] = CssFontFamilies.Monospace
                    } ).ConfigureAwait( false );
                    Check( false, "The update silently lost to stronger author CSS" );
                }
                catch ( InvalidDataException )
                {
                }

                Check( ReferenceEquals( revision, session.Project.After ) && session.HistoryCount == history, "A conflicted promotion changed live state" );
                Check( await HistoryMatchesAsync( revision, resources ).ConfigureAwait( false ), "A conflicted promotion rewrote author or generated resources" );
            } ).ConfigureAwait( false );

        await Test( "Style preview rejects stale drafts while a fresh preview keeps a valid preceding draft as its own Undo checkpoint",
            async () =>
            {
                var session = await DirectFontFixture().ConfigureAwait( false );
                var stale = PromotionPreview( session );
                var buffer = session.Open( BookSide.Revision, "a.xhtml" );
                session.UpdateDraft( buffer, buffer.Draft.Replace( "Other paragraph.", "Updated paragraph.", StringComparison.Ordinal ) );
                try
                {
                    await session.UpdateStyleFromSelectionAsync( stale, new Dictionary<string, string>
                    {
                        [ CssProperties.FontFamily ] = CssFontFamilies.Monospace
                    } ).ConfigureAwait( false );
                    Check( false, "An old preview consumed a newer draft" );
                }
                catch ( InvalidOperationException )
                {
                }

                var draft = buffer.Draft;
                await session.UpdateStyleFromSelectionAsync( PromotionPreview( session ), new Dictionary<string, string>
                {
                    [ CssProperties.FontFamily ] = CssFontFamilies.Monospace
                } ).ConfigureAwait( false );
                await session.UndoAsync().ConfigureAwait( false );
                Check( session.Project.After!.GetDocumentSource( "a.xhtml" ) == draft, "Undo discarded the valid draft checkpoint" );
                await session.UndoAsync().ConfigureAwait( false );
                Check( session.Project.After!.GetDocumentSource( "a.xhtml" ).Contains( "Other paragraph.", StringComparison.Ordinal ), "The preceding draft was not separately undoable" );
            } ).ConfigureAwait( false );
    }
}
