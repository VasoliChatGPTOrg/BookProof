using Xunit;

namespace Vipl.BookProof.Tests;

public sealed partial class CoreSuite
{
    private static bool HasUnapprovedClass( Book book, ValidationProfile profile, string? value = null ) => EditConformance.Findings( book, profile, cancellationToken: TestContext.Current.CancellationToken ).Profile.Keys.Any( finding => finding.Rule == "UnapprovedClass"
        && ( value is null
        || finding.Value == "." + value ) );

    [ Fact( DisplayName = "Direct text formatting keeps named CSS other paragraphs and other XHTML bytes unchanged through export and history" ) ]
    public async Task DirectFormattingScope()
    {
        var session = await DirectFixture();
        var original = session.Project.Before!;
        var before = await HistoryResourcesAsync( original );
        var named = original.StylesheetPaths.Single();
        var target = DirectTarget( session );
        var result = await session.ApplyCharacterStyleAsync( target, CssProperties.FontFamily, CssFontFamilies.Monospace, ct: TestContext.Current.CancellationToken );
        var after = session.Project.After!;
        Assert.True( after.Resources[ named ].SequenceEqual( before[ named ] ), "A local font edit changed the named stylesheet" );
        Assert.True( after.Resources[ "b.xhtml" ].SequenceEqual( before[ "b.xhtml" ] ), "A local font edit rewrote an unrelated XHTML resource" );
        Assert.True( after.GetDocumentSource( "a.xhtml" ) == result.Text
            && result.Text[ result.Anchor .. result.Active ] == "word", "The selected text or its source range changed" );
        Assert.True( DirectValue( after, "#meaning span", CssProperties.FontFamily ) == CssFontFamilies.Monospace, "The selected text did not receive its font" );
        Assert.True( DirectValue( after, "#two", CssProperties.FontFamily ) == DirectValue( original, "#two", CssProperties.FontFamily ), "The shared style's other consumer changed" );
        var sheet = DirectSheet( after );
        Assert.False( Book.Decode( after.Resources[ sheet ] ).Contains( "!important", StringComparison.Ordinal ), "The generated CSS forced every declaration important" );
        var reopened = await Book.LoadBytesAsync( "roundtrip.epub", await after.ExportBytesAsync( ct: TestContext.Current.CancellationToken ), ct: TestContext.Current.CancellationToken );
        Assert.True( DirectValue( reopened, "#meaning span", CssProperties.FontFamily ) == CssFontFamilies.Monospace, "Export lost the selected font" );
        Assert.True( await HistoryMatchesAsync( original, before ), "Formatting changed the Original book" );
        await StyleHistoryRoundtripAsync( session, before, "#meaning span", onlyEdit: true );
    }

    [ Fact( DisplayName = "A shared direct layer links each edited XHTML and round trips both files while Undo isolates the last edit" ) ]
    public async Task SharedDirectStyle()
    {
        var session = await DirectFontFixture();
        var firstSource = session.Project.After!.GetDocumentSource( "a.xhtml" );
        var secondTarget = DirectTarget( session, "b.xhtml", "Other file." );
        await session.ApplyCharacterStyleAsync( secondTarget, CssProperties.FontFamily, CssFontFamilies.Monospace, ct: TestContext.Current.CancellationToken );
        var formatted = session.Project.After!;
        var ownedPath = DirectSheet( formatted );
        Assert.True( formatted.GetDocumentSource( "a.xhtml" ) == firstSource, "Formatting a second file rewrote the first file" );
        Assert.True( formatted.StylesheetPaths.Count( path => path == ownedPath ) == 1, "Formatting another file duplicated the direct layer" );
        var reopened = await Book.LoadBytesAsync( "multiple.epub", await formatted.ExportBytesAsync( ct: TestContext.Current.CancellationToken ), ct: TestContext.Current.CancellationToken );
        foreach ( var ( path, selector ) in new[] { ( "a.xhtml", "#meaning span" ), ( "b.xhtml", "#three span" ) }

        )
        {
            Assert.True( DirectValue( reopened, selector, CssProperties.FontFamily, path ) == CssFontFamilies.Monospace, "Export lost a resource's direct stylesheet link" );
        }

        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( session.Project.After!.GetDocumentSource( "b.xhtml" ) == secondTarget.Source, "Undo retained the second file's direct formatting" );
        Assert.True( session.Project.After.GetDocumentSource( "a.xhtml" ) == firstSource, "Undo removed the preceding file's formatting" );
    }

    [ Fact( DisplayName = "Local paragraph spacing and alignment override normal named rules without changing their other consumers" ) ]
    public async Task LocalParagraphStyle()
    {
        var session = await DirectFixture();
        var before = await HistoryResourcesAsync( session.Project.After! );
        var buffer = session.Open( BookSide.Revision, "a.xhtml" );
        var selected = new ParagraphSelection( BookSide.Revision, buffer.Path, 0, buffer.Revision );
        await session.ApplyParagraphPropertiesAsync( selected,
            [ 0 ],
            new Dictionary<string, string>
            {
                [ CssProperties.LineHeight ] = "1.5",
                [ CssProperties.MarginTop ] = "12px",
                [ CssProperties.TextAlign ] = "justify"
            },
            ct: TestContext.Current.CancellationToken );
        var after = session.Project.After!;
        Assert.True( DirectValue( after, "#one", CssProperties.TextAlign ) == "justify", "The named style overruled the selected paragraph's alignment" );
        Assert.True( DirectValue( after, "#one", CssProperties.MarginTop ) == "12px", "The selected paragraph did not receive its spacing" );
        Assert.True( DirectValue( after, "#two", CssProperties.MarginTop ) == DirectValue( session.Project.Before!, "#two", CssProperties.MarginTop ), "Spacing propagated to another paragraph" );
        Assert.True( XDocument.Parse( after.GetDocumentSource( "a.xhtml" ) ).Descendants().Single( element => ( string? ) element.Attribute( "id" ) == "meaning" ).Name.LocalName == "strong",
            "Paragraph formatting removed author semantics" );
        await CheckStyleUndoAsync( session, before );
    }

    [ Fact( DisplayName = "Replacing one local property retains independent properties classes IDs and author attributes on the same span" ) ]
    public async Task ReplaceLocalStyle()
    {
        var session = await DirectFixture( "<p class='bp-body'><span id='word' class='keep' title='author'>word</span></p>" );
        await session.ApplyCharacterPropertiesAsync( DirectTarget( session ), new Dictionary<string, string>
        {
            [ CssProperties.FontFamily ] = CssFontFamilies.Monospace,
            [ CssProperties.Color ] = "#123456"
        }, ct: TestContext.Current.CancellationToken );
        var color = DirectValue( session.Project.After!, "#word", CssProperties.Color );
        await session.ApplyCharacterStyleAsync( DirectTarget( session ), CssProperties.FontSize, "24px", ct: TestContext.Current.CancellationToken );
        await session.ApplyCharacterStyleAsync( DirectTarget( session ), CssProperties.FontFamily, CssFontFamilies.Serif, ct: TestContext.Current.CancellationToken );
        var after = session.Project.After!;
        Assert.True( DirectValue( after, "#word", CssProperties.FontFamily ) == CssFontFamilies.Serif, "The font family did not change" );
        Assert.True( DirectValue( after, "#word", CssProperties.Color ) == color
            && DirectValue( after, "#word", CssProperties.FontSize ) == "24px", "Replacing a font discarded independent local color or size" );
        var span = XDocument.Parse( after.GetDocumentSource( "a.xhtml" ) ).Descendants().Single( element => ( string? ) element.Attribute( "id" ) == "word" );
        Assert.True( span.Attribute( "class" )!.Value.Split( ' ' ).Contains( "keep" )
            && span.Attribute( "title" )?.Value == "author", "A local edit discarded author attributes or classes" );
        Assert.True( span.Value == "word", "A local edit changed the selected text" );
    }

    [ Fact( DisplayName = "Stronger author selectors important declarations and inline styles refuse direct formatting atomically" ) ]
    public async Task StrongerAuthorStyle()
    {
        foreach ( var ( css, attribute ) in new[]
        {
            ( "#word { font-family: serif; }", "" ),
            ( ".keep { font-family: serif !important; }", "" ),
            ( "", " style='font-family: serif'" )
        }

        )
        {
            var session = await DirectFixture( "<p class='bp-body'><span id='word' class='keep'" + attribute + ">word</span></p>", css );
            var revision = session.Project.After!;
            var before = await HistoryResourcesAsync( revision );
            var refused = false;
            try
            {
                await session.ApplyCharacterStyleAsync( DirectTarget( session ), CssProperties.FontFamily, CssFontFamilies.Monospace, ct: TestContext.Current.CancellationToken );
            }
            catch ( InvalidDataException )
            {
                refused = true;
            }

            Assert.True( refused, "A stronger author declaration became a silent direct-formatting no-op" );
            Assert.True( ReferenceEquals( revision, session.Project.After ) && !session.CanUndo, "A refused style changed the live book or its history" );
            Assert.True( await HistoryMatchesAsync( revision, before ), "A refused style partially changed resources" );
        }
    }

    [ Fact( DisplayName = "An inherited important declaration does not prevent a normal local declaration on the selected child" ) ]
    public async Task InheritedPriority()
    {
        var session = await DirectFontFixture( css: "#one { font-family: serif !important; }" );
        Assert.True( DirectValue( session.Project.After!, "#meaning span", CssProperties.FontFamily ) == CssFontFamilies.Monospace, "Inherited importance was mistaken for a child-level cascade conflict" );
        Assert.True( DirectValue( session.Project.After!, "#one", CssProperties.FontFamily ) == CssFontFamilies.Serif, "The local style changed the ancestor" );
    }

    [ Fact( DisplayName = "Generated class approval requires intact owned metadata allowed properties and the explicit profile setting" ) ]
    public async Task GeneratedClassIdentity()
    {
        var session = await DirectFontFixture();
        var after = session.Project.After!;
        var profile = session.Project.Profile;
        Assert.False( HasUnapprovedClass( after, profile ), "Verified generated classes were rejected by the default profile" );
        var restricted = profile with
        {
            AllowGeneratedStyleClasses = false
        };
        Assert.True( HasUnapprovedClass( after, restricted ), "The profile could not forbid generated classes" );
        var forbiddenFont = profile with
        {
            AllowedCssProperties = ValidationProfile.Set( profile.AllowedCssProperties.Where( property => property != CssProperties.FontFamily ) )
        };
        Assert.True( HasUnapprovedClass( after, forbiddenFont ), "Owned metadata bypassed a forbidden CSS property" );
        var source = after.GetDocumentSource( "a.xhtml" ).Replace( "word</span>", "word</span><span class='bp-d-forged-1'>forged</span>", StringComparison.Ordinal );
        await after.ReplaceDocumentSourceAsync( "a.xhtml", source, ct: TestContext.Current.CancellationToken );
        Assert.True( HasUnapprovedClass( after, profile, "bp-d-forged-1" ), "A class prefix bypassed profile validation" );
        var blocked = await DirectFixture();
        blocked.ChangeValidationProfile( blocked.Project.Profile with
        {
            AllowGeneratedStyleClasses = false
        } );
        var revision = blocked.Project.After;
        try
        {
            await blocked.ApplyCharacterStyleAsync( DirectTarget( blocked ), CssProperties.FontFamily, CssFontFamilies.Monospace, ct: TestContext.Current.CancellationToken );
            Assert.Fail( "Direct formatting ignored a profile that forbids generated classes" );
        }
        catch ( InvalidOperationException )
        {
        }

        Assert.True( ReferenceEquals( revision, blocked.Project.After ) && !blocked.CanUndo, "A profile refusal committed a style" );
    }

    // Issue #218 (direct formatting apart from named styles): edited generated CSS and cancelled formatting keep the
    // existing resources and history.
    [ Fact( DisplayName = "Edited generated CSS and canceled formatting preserve the existing resources and history" ) ]
    public async Task EditedGeneratedStyles()
    {
        var session = await DirectFontFixture();
        var revision = session.Project.After!;
        var sheet = DirectSheet( revision );
        revision.Resources[ sheet ] = [ .. Encoding.UTF8.GetBytes( Book.Decode( revision.Resources[ sheet ] ) + "/* author edit */" ) ];
        var before = await HistoryResourcesAsync( revision );
        var history = session.HistoryCount;
        try
        {
            await session.ApplyCharacterStyleAsync( DirectTarget( session ), CssProperties.FontSize, "24px", ct: TestContext.Current.CancellationToken );
            Assert.Fail( "An externally edited direct stylesheet was overwritten" );
        }
        catch ( InvalidDataException )
        {
        }

        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        try
        {
            await session.ApplyCharacterStyleAsync( DirectTarget( session ), CssProperties.FontSize, "24px", cancellation.Token );
            Assert.Fail( "A canceled direct edit completed" );
        }
        catch ( OperationCanceledException )
        {
        }

        Assert.True( ReferenceEquals( revision, session.Project.After ) && session.HistoryCount == history, "A refused edit changed the book or history" );
        Assert.True( await HistoryMatchesAsync( revision, before ), "A refused edit changed resources" );
    }

    [ Fact( DisplayName = "Visual bold and italic author b and i while preserving semantic strong em links languages and IDs" ) ]
    public void VisualBold()
    {
        var source = XhtmlSource( "<p><strong id='importance'>word</strong> <em id='emphasis' lang='sr'>other</em> <a id='link' href='#importance'>plain</a></p>" );
        var selection = InlineTextSelection( source, "word", "plain" );
        var bold = SourceInlineFormatting.Toggle( source, selection.Anchor, selection.Active, InlineFormat.Bold, ct: TestContext.Current.CancellationToken );
        var italic = SourceInlineFormatting.Toggle( bold.Text, bold.Anchor, bold.Active, InlineFormat.Italic, ct: TestContext.Current.CancellationToken );
        var xml = XDocument.Parse( italic.Text );
        Assert.True( xml.Descendants().Any( element => element.Name.LocalName == "b" ), "Visual bold did not use b" );
        Assert.True( xml.Descendants().Any( element => element.Name.LocalName == "i" ), "Visual italic did not use i" );
        var cleared = SourceInlineFormatting.Clear( italic.Text, italic.Anchor, italic.Active, ct: TestContext.Current.CancellationToken );
        xml = XDocument.Parse( cleared.Text );
        Assert.True( ListElement( xml, "importance" ).Name.LocalName == "strong", "Clearing visual formatting removed semantic importance" );
        Assert.True( ListElement( xml, "emphasis" ).Name.LocalName == "em"
            && ListElement( xml, "emphasis" ).Attribute( "lang" )?.Value == "sr", "Clearing visual formatting removed emphasis or language" );
        Assert.True( ListElement( xml, "link" ).Attribute( "href" )?.Value == "#importance", "Formatting changed the link" );
        Assert.True( xml.Root!.Value == XDocument.Parse( source ).Root!.Value, "Formatting changed text" );
    }
}
