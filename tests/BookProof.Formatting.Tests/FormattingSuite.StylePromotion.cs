using Xunit;

namespace Vipl.BookProof.Formatting.Tests;

// Promoting local formatting to a named style. Issue #219 ("Promote selected local formatting into named styles",
// introduced with c13e97b4): the user chooses which offered local properties a style takes, the consumers of the style
// receive them, declarations that stay needed remain local, and a stale or conflicting update is refused whole. The
// checks moved here from the Core suite (CoreSuite.StylePromotion.cs) with the promotion itself when the Formatting
// module took over the style domain (#677); their assertions are unchanged.
public sealed partial class FormattingSuite
{
    /// <summary>A current selection of one paragraph of the fixture's first chapter.</summary>
    private static ParagraphSelection PromotionParagraph( EditingSession session, int index = 0 )
    {
        var buffer = session.Open( BookSide.Revision, "a.xhtml" );
        return new( buffer.Side, buffer.Path, index, buffer.Revision );
    }

    // #667. Dialog and direct promotion both start with an explicit font and independent color.
    private static async Task<EditingSession> LocallyFormattedParagraphAsync()
    {
        var session = await DirectFixture();
        await session.ApplyParagraphPropertiesAsync( PromotionParagraph( session ), [ 0 ], PromotedFont.Add( CssProperties.Color, "#123456" ), ct: TestContext.Current.CancellationToken );
        return session;
    }

    private static StyleUpdatePreview PromotionPreview( EditingSession session, DocumentSelection? range = null ) => session.PreviewStyleUpdate( PromotionParagraph( session ), BookStyles.BodyId, range, ct: TestContext.Current.CancellationToken );

    private static readonly ImmutableDictionary<string, string> PromotedFont = new Dictionary<string, string>
    {
        [ CssProperties.FontFamily ] = CssFontFamilies.Monospace,
        [ CssProperties.FontSize ] = "14pt"
    }.ToImmutableDictionary( StringComparer.Ordinal );

    [ Fact( DisplayName = "Explicit named style promotion propagates chosen local properties and keeps independent color with one complete Undo" ) ]
    public async Task NamedStylePromotion()
    {
        var session = await LocallyFormattedParagraphAsync();
        var locallyFormatted = session.Project.After!;
        var localColor = DirectValue( locallyFormatted, "#one", CssProperties.Color );
        Assert.True( DirectValue( locallyFormatted, "#two", CssProperties.FontFamily ) != CssFontFamilies.Monospace, "A local edit already changed another style consumer" );
        var beforePromotion = await HistoryResourcesAsync( locallyFormatted );
        var preview = PromotionPreview( session );
        Assert.True( preview is { Consumers: 3, Properties.Length: 3 }, "The preview copied incidental computed CSS or omitted style consumers" );
        await session.UpdateStyleFromSelectionAsync( preview, PromotedFont, ct: TestContext.Current.CancellationToken );
        var after = session.Project.After!;
        var named = BookStyles.Catalog( after ).Single( style => style.Id == BookStyles.BodyId );
        Assert.True( named.Properties[ CssProperties.FontFamily ] == CssFontFamilies.Monospace
            && named.Properties[ CssProperties.FontSize ] == "14pt", "The named rule did not receive the chosen delta" );
        Assert.False( named.Properties.ContainsKey( CssProperties.Color ), "An unchecked local color became global" );
        Assert.True( DirectValue( after, "#two", CssProperties.FontFamily ) == CssFontFamilies.Monospace, "Another named-style consumer did not acquire the font" );
        Assert.True( DirectValue( after, "#one", CssProperties.Color ) == localColor, "Promotion lost an independent local color" );
        using ( var model = new DesignDocument( after.GetDocumentSource( "a.xhtml" ), after, "a.xhtml" ) )
        {
            var font = CssInspection.Inspect( model, model.Body!.QuerySelector( "#one" )!, "a.xhtml" ).Single( value => value.Property == CssProperties.FontFamily );
            Assert.True( font.Declarations.Single( declaration => declaration.Applied ).Selector == named.Selector, "A redundant local font still hides the named rule" );
        }

        var reopened = await ReloadExportAsync( "promoted.epub", after, TestContext.Current.CancellationToken );
        Assert.True( DirectValue( reopened, "#three", CssProperties.FontFamily, "b.xhtml" ) == CssFontFamilies.Monospace, "Export lost the shared style in another resource" );
        await StyleHistoryRoundtripAsync( session, beforePromotion, "#two" );
    }

    [ Fact( DisplayName = "A text selection promotes its generated font without consuming unrelated local size or semantic owners" ) ]
    public async Task GeneratedFont()
    {
        var session = await DirectFontFixture();
        await session.ApplyCharacterStyleAsync( DirectTarget( session ), CssProperties.FontSize, "24px", ct: TestContext.Current.CancellationToken );
        var target = DirectTarget( session );
        using var model = new DesignDocument( target.Source, session.Project.After, target.Path );
        var range = new DocumentSelection( model.LocationAtSource( BookSide.Revision, target.Path, target.Active ), model.LocationAtSource( BookSide.Revision, target.Path, target.Anchor ) );
        var preview = PromotionPreview( session, range );
        await session.UpdateStyleFromSelectionAsync( preview, new Dictionary<string, string>
        {
            [ CssProperties.FontFamily ] = CssFontFamilies.Monospace
        }, ct: TestContext.Current.CancellationToken );
        var after = session.Project.After!;
        Assert.True( DirectValue( after, "#meaning span", CssProperties.FontSize ) == "24px", "A text promotion consumed independent local size" );
        Assert.True( DirectValue( after, "#two", CssProperties.FontFamily ) == CssFontFamilies.Monospace, "A text promotion did not update the shared rule" );
        Assert.True( ListElement( XDocument.Parse( after.GetDocumentSource( target.Path ) ), "meaning" ).Name.LocalName == "strong", "Promotion removed the semantic text owner" );
    }

    [ Fact( DisplayName = "Mixed local values are explicit choices and properties absent from the local delta cannot be promoted" ) ]
    public async Task MixedValues()
    {
        var session = await DirectFixture();
        await session.ApplyParagraphPropertiesAsync( PromotionParagraph( session ), [ 0 ], PromotedFont, ct: TestContext.Current.CancellationToken );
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
        Assert.True( preview.Properties.All( property => property.Mixed
            && property.Values.Contains( null ) ), "Missing local values were silently taken from computed defaults" );
        var revision = session.Project.After;
        try
        {
            await session.UpdateStyleFromSelectionAsync( preview, new Dictionary<string, string>
            {
                [ CssProperties.MarginTop ] = "12px"
            }, ct: TestContext.Current.CancellationToken );
            Assert.Fail( "An incidental computed property was promoted" );
        }
        catch ( InvalidDataException )
        {
        }

        Assert.True( ReferenceEquals( revision, session.Project.After ), "An unsupported promotion replaced the book" );
        await session.UpdateStyleFromSelectionAsync( preview, PromotedFont, ct: TestContext.Current.CancellationToken );
        Assert.Equal( CssFontFamilies.Monospace, DirectValue( session.Project.After!, "#two", CssProperties.FontFamily ) );
    }

    [ Fact( DisplayName = "A relative declaration remains local when removing it would change inherited computed appearance" ) ]
    public async Task RelativeDeclaration()
    {
        var session = await DirectFixture();
        await session.ApplyCharacterStyleAsync( DirectTarget( session ), CssProperties.FontSize, "1.5em", ct: TestContext.Current.CancellationToken );
        await session.UpdateStyleFromSelectionAsync( PromotionPreview( session ), new Dictionary<string, string>
        {
            [ CssProperties.FontSize ] = "1.5em"
        }, ct: TestContext.Current.CancellationToken );
        var after = session.Project.After!;
        var span = XDocument.Parse( after.GetDocumentSource( "a.xhtml" ) ).Descendants().Single( element => element.Name.LocalName == "span" );
        Assert.True( span.Attribute( "class" ) is not null, "Declaration-text equality incorrectly removed an inheritance-dependent local override" );
        Assert.True( DirectValue( after, "#meaning span", CssProperties.FontSize ) != DirectValue( after, "#one", CssProperties.FontSize ), "The relative child context was flattened" );
    }

    [ Fact( DisplayName = "A stronger author rule in a named-style consumer refuses the whole update without overwriting author CSS" ) ]
    public async Task AuthorPriority()
    {
        var session = await DirectFontFixture( css: "#two { font-family: serif !important; }" );
        var revision = session.Project.After!;
        var resources = await HistoryResourcesAsync( revision );
        var history = session.HistoryCount;
        try
        {
            await session.UpdateStyleFromSelectionAsync( PromotionPreview( session ), new Dictionary<string, string>
            {
                [ CssProperties.FontFamily ] = CssFontFamilies.Monospace
            }, ct: TestContext.Current.CancellationToken );
            Assert.Fail( "The update silently lost to stronger author CSS" );
        }
        catch ( InvalidDataException )
        {
        }

        Assert.True( ReferenceEquals( revision, session.Project.After ) && session.HistoryCount == history, "A conflicted promotion changed live state" );
        Assert.True( await HistoryMatchesAsync( revision, resources ), "A conflicted promotion rewrote author or generated resources" );
    }

    [ Fact( DisplayName = "Style preview rejects stale drafts while a fresh preview keeps a valid preceding draft as its own Undo checkpoint" ) ]
    public async Task StalePreview()
    {
        var session = await DirectFontFixture();
        var stale = PromotionPreview( session );
        var buffer = session.Open( BookSide.Revision, "a.xhtml" );
        session.UpdateDraft( buffer, buffer.Draft.Replace( "Other paragraph.", "Updated paragraph.", StringComparison.Ordinal ) );
        try
        {
            await session.UpdateStyleFromSelectionAsync( stale, new Dictionary<string, string>
            {
                [ CssProperties.FontFamily ] = CssFontFamilies.Monospace
            }, ct: TestContext.Current.CancellationToken );
            Assert.Fail( "An old preview consumed a newer draft" );
        }
        catch ( InvalidOperationException )
        {
        }

        var draft = buffer.Draft;
        await session.UpdateStyleFromSelectionAsync( PromotionPreview( session ), new Dictionary<string, string>
        {
            [ CssProperties.FontFamily ] = CssFontFamilies.Monospace
        }, ct: TestContext.Current.CancellationToken );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( session.Project.After!.GetDocumentSource( "a.xhtml" ) == draft, "Undo discarded the valid draft checkpoint" );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( session.Project.After!.GetDocumentSource( "a.xhtml" ).Contains( "Other paragraph.", StringComparison.Ordinal ), "The preceding draft was not separately undoable" );
    }
}
