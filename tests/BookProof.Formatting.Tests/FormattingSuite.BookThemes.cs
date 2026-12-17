using Xunit;

namespace Vipl.BookProof.Formatting.Tests;

public sealed partial class FormattingSuite
{
    // Issue #217 (df476783, book theme management): applying a theme changes the properties of the named styles and
    // keeps the names, tags and selectors the author gave them.
    [ Fact( DisplayName = "Applying a book theme preserves customized named-style names tags and selectors" ) ]
    public async Task ApplyTheme()
    {
        var session = await DirectFixture();
        var role = BookStyles.Copy( BookStyles.Defaults[ 0 ] ) with
        {
            Name = "Autorski tekst",
            Tag = "h2",
            ClassName = "bp-author-body"
        };
        await session.ModifyStyleAsync( role, ct: TestContext.Current.CancellationToken );
        await session.ApplyStyleAsync( PromotionParagraph( session ), role.Id, ct: TestContext.Current.CancellationToken );
        var source = session.Project.After!.GetDocumentSource( "a.xhtml" );
        await session.ChangeBookThemeAsync( new( BookThemeOperation.Apply, BookThemes.Presets.Single( theme => theme.Id == "modern" ) ), ct: TestContext.Current.CancellationToken );
        var updated = BookStyles.Catalog( session.Project.After! ).Single( style => style.Id == role.Id );
        Assert.True( updated.Name == role.Name
            && updated.Tag == role.Tag
            && updated.ClassName == role.ClassName
            && session.Project.After!.GetDocumentSource( "a.xhtml" ) == source, "A theme changed the authored style identity or its consumers" );
        Assert.True( DirectValue( session.Project.After!, "#one", CssProperties.FontFamily ) == "Arial, sans-serif", "The themed definition stopped matching the customized selector" );
    }

    // Issue #217 (df476783): a theme changes the shared definitions once for every document and leaves direct
    // overrides, author CSS and the original's bytes alone.
    [ Fact( DisplayName = "Book themes update shared definitions across resources while retaining direct overrides author CSS and original bytes" ) ]
    public async Task SharedStyles()
    {
        var session = await DirectFontFixture( css: "#two { color: #123456 !important; }" );
        var original = session.Project.Before!;
        var originalBytes = await HistoryResourcesAsync( original );
        var before = await HistoryResourcesAsync( session.Project.After! );
        var authorColor = DirectValue( session.Project.After!, "#two", CssProperties.Color );
        var direct = DirectSheet( session.Project.After! );
        var theme = BookThemes.Presets.Single( theme => theme.Id == "modern" );
        await session.ChangeBookThemeAsync( new( BookThemeOperation.Apply, theme ), ct: TestContext.Current.CancellationToken );
        var after = session.Project.After!;
        Assert.True( DirectValue( after, "#two", CssProperties.FontFamily ) == "Arial, sans-serif"
            && DirectValue( after, "#three", CssProperties.FontFamily, "b.xhtml" ) == "Arial, sans-serif", "The theme did not update shared consumers in both XHTML resources" );
        Assert.True( DirectValue( after, "#meaning span", CssProperties.FontFamily ) == CssFontFamilies.Monospace
            && DirectValue( after, "#two", CssProperties.Color ) == authorColor, "Theme application lost direct formatting or an important author declaration" );
        Assert.True( after.Resources[ direct ].SequenceEqual( before[ direct ] )
            && after.Resources[ "a.xhtml" ].SequenceEqual( before[ "a.xhtml" ] )
            && after.Resources[ "b.xhtml" ].SequenceEqual( before[ "b.xhtml" ] ),
            "The theme rewrote authored XHTML or direct CSS" );
        var reopened = await Book.LoadBytesAsync( "themed.epub", await after.ExportBytesAsync( ct: TestContext.Current.CancellationToken ), ct: TestContext.Current.CancellationToken );
        Assert.True( DirectValue( reopened, "#three", CssProperties.FontFamily, "b.xhtml" ) == "Arial, sans-serif", "Export lost the book theme" );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( await HistoryMatchesAsync( session.Project.After!, before ), "One Undo did not restore the complete previous book" );
        await session.RedoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( DirectValue( session.Project.After!, "#two", CssProperties.FontFamily ) == "Arial, sans-serif"
            && await HistoryMatchesAsync( original, originalBytes ), "Redo or theme application changed Original" );
    }

    // Issue #217 (df476783): a saved theme is an immutable capture that survives export, history and deletion of
    // other themes.
    [ Fact( DisplayName = "Saved book themes capture immutable Unicode style sets and retain their library through export history and deletion" ) ]
    public async Task SavedThemes()
    {
        var session = await DirectFixture();
        var custom = BookStyles.CreateUserStyle( BookStyles.Defaults[ 0 ], "Custom" );
        custom.Properties[ CssProperties.Color ] = "#abcdef";
        await session.ModifyStyleAsync( custom, ct: TestContext.Current.CancellationToken );
        var captured = BookThemes.Capture( session.Project.After!, "Tema ćirilice — Ћирилица" );
        custom.Properties[ CssProperties.Color ] = "#ff0000";
        Assert.True( captured.Styles.Single( style => style.Id == custom.Id ).Properties[ CssProperties.Color ] == "#abcdef", "A captured theme retained mutable style input" );
        await session.ChangeBookThemeAsync( new( BookThemeOperation.Save, captured ), ct: TestContext.Current.CancellationToken );
        var reopened = await Book.LoadBytesAsync( "theme-library.epub", await session.Project.After!.ExportBytesAsync( ct: TestContext.Current.CancellationToken ), ct: TestContext.Current.CancellationToken );
        var saved = BookThemes.Catalog( reopened ).Single( theme => theme.Id == captured.Id );
        Assert.True( saved.Name == captured.Name && saved.Styles.Length == captured.Styles.Length, "Theme metadata did not round-trip" );
        Assert.True( Book.ReadXml( reopened.Resources[ reopened.PackagePath! ] ).Descendants().Any( item => ( string? ) item.Attribute( "media-type" ) == "application/json" ), "The theme library was not registered in the manifest" );
        await session.ChangeBookThemeAsync( new( BookThemeOperation.Apply, BookThemes.Presets.Single( theme => theme.Id == "modern" ) ), ct: TestContext.Current.CancellationToken );
        await session.ChangeBookThemeAsync( new( BookThemeOperation.Apply, saved ), ct: TestContext.Current.CancellationToken );
        Assert.True( BookStyles.Catalog( session.Project.After! ).Single( style => style.Id == custom.Id ).Properties[ CssProperties.Color ] == "#abcdef", "Applying a saved set lost its custom style" );
        var css = session.Project.After!.StylesheetPaths.ToDictionary( path => path, path => session.Project.After.Resources[ path ] );
        await session.ChangeBookThemeAsync( new( BookThemeOperation.Delete, saved ), ct: TestContext.Current.CancellationToken );
        Assert.True( BookThemes.Catalog( session.Project.After! ).All( theme => theme.Id != saved.Id )
            && css.All( item => session.Project.After.Resources[ item.Key ].SequenceEqual( item.Value ) ),
            "Deleting a library entry changed applied CSS" );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( BookThemes.Catalog( session.Project.After! ).Any( theme => theme.Id == saved.Id ), "Undo did not restore the saved theme" );
    }

    // Issue #217 (dedicated book Styles ribbon): book themes keep colliding author JSON, and invalid presets, invalid
    // drafts and cancellation are refused without a partial change. Issue #512 (TD-65): the pre-cancelled token source
    // is scoped to the calls that must observe it.
    [ Fact( DisplayName = "Book themes preserve colliding author JSON and refuse invalid presets drafts and cancellation atomically" ) ]
    public async Task ExistingClasses()
    {
        var session = new EditingSession( new ReviewProject
        {
            After = await Sample( "revision.epub" )
        } );
        var book = session.Project.After!;
        const string collision = "Styles/bookproof-themes.json";
        book.Resources[ collision ] = [ .. "{\"author\":true}"u8 ];
        var theme = BookThemes.Capture( book, "Saved styles" );
        await session.ChangeBookThemeAsync( new( BookThemeOperation.Save, theme ), ct: TestContext.Current.CancellationToken );
        Assert.True( session.Project.After!.Resources[ collision ].SequenceEqual( book.Resources[ collision ] )
            && BookThemes.Catalog( session.Project.After ).Any( entry => entry.Id == theme.Id ),
            "Theme saving replaced a foreign JSON resource" );
        var preset = BookThemes.Presets[ 0 ];
        await BookStyleRefusedAsync( session, () => session.ChangeBookThemeAsync( new( BookThemeOperation.Delete, preset ), ct: TestContext.Current.CancellationToken ) );
        await BookStyleRefusedAsync( session, () => session.ChangeBookThemeAsync( new( BookThemeOperation.Save, theme with
        {
            Name = ""
        } ), ct: TestContext.Current.CancellationToken ) );
        var current = session.Project.After;
        var cancellationObserved = false;
        using ( var canceled = new CancellationTokenSource() )
        {
            await canceled.CancelAsync();
            try
            {
                await session.ChangeBookThemeAsync( new( BookThemeOperation.Apply, preset ), canceled.Token );
            }
            catch ( OperationCanceledException )
            {
                cancellationObserved = true;
            }
        }

        Assert.True( cancellationObserved
            && ReferenceEquals( current, session.Project.After ), "A canceled theme application replaced the book or ignored cancellation" );
        var buffer = session.Open( BookSide.Revision, "book.xhtml" );
        session.UpdateDraft( buffer, "<invalid" );
        await BookStyleRefusedAsync( session, () => session.ChangeBookThemeAsync( new( BookThemeOperation.Apply, preset ), ct: TestContext.Current.CancellationToken ) );
        Assert.True( buffer is { Draft: "<invalid", Modified: true }, "A refused theme lost the invalid source draft" );
    }

    // Issue #217 (df476783): only an unused user style can be deleted, in one undoable step that never changes text.
    [ Fact( DisplayName = "Deleting unused user styles is undoable and refuses built-in imported and used styles without changing text" ) ]
    public async Task DeleteUnusedStyles()
    {
        var session = await DirectFixture();
        var created = BookStyles.CreateUserStyle( BookStyles.Defaults[ 0 ], "Unused copy" );
        await session.ModifyStyleAsync( created, ct: TestContext.Current.CancellationToken );
        var source = session.Project.After!.GetDocumentSource( "a.xhtml" );
        await session.DeleteStyleAsync( created.Id, ct: TestContext.Current.CancellationToken );
        Assert.True( BookStyles.Catalog( session.Project.After! ).All( style => style.Id != created.Id )
            && session.Project.After!.GetDocumentSource( "a.xhtml" ) == source, "Deleting an unused style changed document content" );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( BookStyles.Catalog( session.Project.After! ).Any( style => style.Id == created.Id ), "Undo lost the deleted style" );
        await BookStyleRefusedAsync( session, () => session.DeleteStyleAsync( BookStyles.BodyId, ct: TestContext.Current.CancellationToken ) );
        await BookStyleRefusedAsync( session, () => session.DeleteStyleAsync( "class:author", ct: TestContext.Current.CancellationToken ) );
        await session.ApplyStyleAsync( PromotionParagraph( session ), created.Id, ct: TestContext.Current.CancellationToken );
        await BookStyleRefusedAsync( session, () => session.DeleteStyleAsync( created.Id, ct: TestContext.Current.CancellationToken ) );
    }
}
