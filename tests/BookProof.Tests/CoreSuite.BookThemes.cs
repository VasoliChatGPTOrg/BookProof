namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private static async Task BookStyleRefusedAsync( EditingSession session, Func<Task> operation )
    {
        var book = session.Project.After!;
        var bytes = await HistoryResourcesAsync( book ).ConfigureAwait( false );
        var undo = session.CanUndo;
        var refused = false;
        try
        {
            await operation().ConfigureAwait( false );
        }
        catch ( Exception error ) when ( error is BookOperationRefusedException or InvalidDataException )
        {
            refused = true;
        }
        Check( refused && ReferenceEquals( book, session.Project.After ) && session.CanUndo == undo
            && await HistoryMatchesAsync( book, bytes ).ConfigureAwait( false ), "A refused style operation changed the book or history" );
    }

    private async Task BookThemeChecks()
    {
        await Test( "Applying a book theme preserves customized named-style names tags and selectors",
            async () =>
            {
                var session = await DirectFixture().ConfigureAwait( false );
                var role = BookStyles.Copy( BookStyles.Defaults[ 0 ] ) with
                {
                    Name = "Autorski tekst",
                    Tag = "h2",
                    ClassName = "bp-author-body"
                };
                await session.ModifyStyleAsync( role ).ConfigureAwait( false );
                await session.ApplyStyleAsync( PromotionParagraph( session ), role.Id ).ConfigureAwait( false );
                var source = session.Project.After!.GetDocumentSource( "a.xhtml" );
                await session.ChangeBookThemeAsync( new( BookThemeOperation.Apply, BookThemes.Presets.Single( theme => theme.Id == "modern" ) ) ).ConfigureAwait( false );
                var updated = BookStyles.Catalog( session.Project.After! ).Single( style => style.Id == role.Id );
                Check( updated.Name == role.Name && updated.Tag == role.Tag && updated.ClassName == role.ClassName
                       && session.Project.After!.GetDocumentSource( "a.xhtml" ) == source, "A theme changed the authored style identity or its consumers" );
                Check( DirectValue( session.Project.After!, "#one", CssProperties.FontFamily ) == "Arial, sans-serif",
                    "The themed definition stopped matching the customized selector" );
            } ).ConfigureAwait( false );

        await Test( "Book themes update shared definitions across resources while retaining direct overrides author CSS and original bytes",
            async () =>
            {
                var session = await DirectFontFixture( css: "#two { color: #123456 !important; }" ).ConfigureAwait( false );
                var original = session.Project.Before!;
                var originalBytes = await HistoryResourcesAsync( original ).ConfigureAwait( false );
                var before = await HistoryResourcesAsync( session.Project.After! ).ConfigureAwait( false );
                var authorColor = DirectValue( session.Project.After!, "#two", CssProperties.Color );
                var direct = DirectSheet( session.Project.After! );
                var theme = BookThemes.Presets.Single( theme => theme.Id == "modern" );
                await session.ChangeBookThemeAsync( new( BookThemeOperation.Apply, theme ) ).ConfigureAwait( false );
                var after = session.Project.After!;
                Check( DirectValue( after, "#two", CssProperties.FontFamily ) == "Arial, sans-serif"
                       && DirectValue( after, "#three", CssProperties.FontFamily, "b.xhtml" ) == "Arial, sans-serif",
                    "The theme did not update shared consumers in both XHTML resources" );
                Check( DirectValue( after, "#meaning span", CssProperties.FontFamily ) == CssFontFamilies.Monospace
                       && DirectValue( after, "#two", CssProperties.Color ) == authorColor, "Theme application lost direct formatting or an important author declaration" );
                Check( after.Resources[ direct ].SequenceEqual( before[ direct ] )
                       && after.Resources[ "a.xhtml" ].SequenceEqual( before[ "a.xhtml" ] )
                       && after.Resources[ "b.xhtml" ].SequenceEqual( before[ "b.xhtml" ] ),
                    "The theme rewrote authored XHTML or direct CSS" );
                var reopened = await Book.LoadBytesAsync( "themed.epub", await after.ExportBytesAsync().ConfigureAwait( false ) ).ConfigureAwait( false );
                Check( DirectValue( reopened, "#three", CssProperties.FontFamily, "b.xhtml" ) == "Arial, sans-serif", "Export lost the book theme" );
                await session.UndoAsync().ConfigureAwait( false );
                Check( await HistoryMatchesAsync( session.Project.After!, before ).ConfigureAwait( false ), "One Undo did not restore the complete previous book" );
                await session.RedoAsync().ConfigureAwait( false );
                Check( DirectValue( session.Project.After!, "#two", CssProperties.FontFamily ) == "Arial, sans-serif"
                       && await HistoryMatchesAsync( original, originalBytes ).ConfigureAwait( false ), "Redo or theme application changed Original" );
            } ).ConfigureAwait( false );

        await Test( "Saved book themes capture immutable Unicode style sets and retain their library through export history and deletion",
            async () =>
            {
                var session = await DirectFixture().ConfigureAwait( false );
                var custom = BookStyles.CreateUserStyle( BookStyles.Defaults[ 0 ], "Custom" );
                custom.Properties[ CssProperties.Color ] = "#abcdef";
                await session.ModifyStyleAsync( custom ).ConfigureAwait( false );
                var captured = BookThemes.Capture( session.Project.After!, "Tema ćirilice — Ћирилица" );
                custom.Properties[ CssProperties.Color ] = "#ff0000";
                Check( captured.Styles.Single( style => style.Id == custom.Id ).Properties[ CssProperties.Color ] == "#abcdef",
                    "A captured theme retained mutable style input" );
                await session.ChangeBookThemeAsync( new( BookThemeOperation.Save, captured ) ).ConfigureAwait( false );
                var reopened = await Book.LoadBytesAsync( "theme-library.epub", await session.Project.After!.ExportBytesAsync().ConfigureAwait( false ) ).ConfigureAwait( false );
                var saved = BookThemes.Catalog( reopened ).Single( theme => theme.Id == captured.Id );
                Check( saved.Name == captured.Name && saved.Styles.Length == captured.Styles.Length, "Theme metadata did not round-trip" );
                Check( Book.ReadXml( reopened.Resources[ reopened.PackagePath! ] ).Descendants().Any( item =>
                    ( string? ) item.Attribute( "media-type" ) == "application/json" ), "The theme library was not registered in the manifest" );
                await session.ChangeBookThemeAsync( new( BookThemeOperation.Apply, BookThemes.Presets.Single( theme => theme.Id == "modern" ) ) ).ConfigureAwait( false );
                await session.ChangeBookThemeAsync( new( BookThemeOperation.Apply, saved ) ).ConfigureAwait( false );
                Check( BookStyles.Catalog( session.Project.After! ).Single( style => style.Id == custom.Id ).Properties[ CssProperties.Color ] == "#abcdef",
                    "Applying a saved set lost its custom style" );
                var css = session.Project.After!.StylesheetPaths.ToDictionary( path => path, path => session.Project.After.Resources[ path ] );
                await session.ChangeBookThemeAsync( new( BookThemeOperation.Delete, saved ) ).ConfigureAwait( false );
                Check( BookThemes.Catalog( session.Project.After! ).All( theme => theme.Id != saved.Id )
                       && css.All( item => session.Project.After.Resources[ item.Key ].SequenceEqual( item.Value ) ),
                    "Deleting a library entry changed applied CSS" );
                await session.UndoAsync().ConfigureAwait( false );
                Check( BookThemes.Catalog( session.Project.After! ).Any( theme => theme.Id == saved.Id ), "Undo did not restore the saved theme" );
            } ).ConfigureAwait( false );

        // Issue #217 (dedicated book Styles ribbon): book themes keep colliding author JSON, and invalid presets, invalid
        // drafts and cancellation are refused without a partial change. Issue #512 (TD-65): the pre-cancelled token source
        // is scoped to the calls that must observe it.
        await Test( "Book themes preserve colliding author JSON and refuse invalid presets drafts and cancellation atomically",
            async () =>
            {
                var session = new EditingSession( new ReviewProject
                {
                    After = await Sample( "revision.epub" ).ConfigureAwait( false )
                } );
                var book = session.Project.After!;
                const string collision = "Styles/bookproof-themes.json";
                book.Resources[ collision ] = [ .. Encoding.UTF8.GetBytes( "{\"author\":true}" ) ];
                var theme = BookThemes.Capture( book, "Saved styles" );
                await session.ChangeBookThemeAsync( new( BookThemeOperation.Save, theme ) ).ConfigureAwait( false );
                Check( session.Project.After!.Resources[ collision ].SequenceEqual( book.Resources[ collision ] )
                       && BookThemes.Catalog( session.Project.After ).Any( entry => entry.Id == theme.Id ),
                    "Theme saving replaced a foreign JSON resource" );
                var preset = BookThemes.Presets[ 0 ];
                await BookStyleRefusedAsync( session, () => session.ChangeBookThemeAsync( new( BookThemeOperation.Delete, preset ) ) ).ConfigureAwait( false );
                await BookStyleRefusedAsync( session, () => session.ChangeBookThemeAsync( new( BookThemeOperation.Save, theme with
                {
                    Name = ""
                } ) ) ).ConfigureAwait( false );
                var current = session.Project.After;
                var cancellationObserved = false;
                using ( var canceled = new CancellationTokenSource() )
                {
                    await canceled.CancelAsync().ConfigureAwait( false );
                    try
                    {
                        await session.ChangeBookThemeAsync( new( BookThemeOperation.Apply, preset ), canceled.Token ).ConfigureAwait( false );
                    }
                    catch ( OperationCanceledException )
                    {
                        cancellationObserved = true;
                    }
                }

                Check( cancellationObserved && ReferenceEquals( current, session.Project.After ), "A canceled theme application replaced the book or ignored cancellation" );
                var buffer = session.Open( BookSide.Revision, "book.xhtml" );
                session.UpdateDraft( buffer, "<invalid" );
                await BookStyleRefusedAsync( session, () => session.ChangeBookThemeAsync( new( BookThemeOperation.Apply, preset ) ) ).ConfigureAwait( false );
                Check( buffer is { Draft: "<invalid", Modified: true }, "A refused theme lost the invalid source draft" );
            } ).ConfigureAwait( false );

        await Test( "Deleting unused user styles is undoable and refuses built-in imported and used styles without changing text",
            async () =>
            {
                var session = await DirectFixture().ConfigureAwait( false );
                var created = BookStyles.CreateUserStyle( BookStyles.Defaults[ 0 ], "Unused copy" );
                await session.ModifyStyleAsync( created ).ConfigureAwait( false );
                var source = session.Project.After!.GetDocumentSource( "a.xhtml" );
                await session.DeleteStyleAsync( created.Id ).ConfigureAwait( false );
                Check( BookStyles.Catalog( session.Project.After! ).All( style => style.Id != created.Id )
                       && session.Project.After!.GetDocumentSource( "a.xhtml" ) == source, "Deleting an unused style changed document content" );
                await session.UndoAsync().ConfigureAwait( false );
                Check( BookStyles.Catalog( session.Project.After! ).Any( style => style.Id == created.Id ), "Undo lost the deleted style" );
                await BookStyleRefusedAsync( session, () => session.DeleteStyleAsync( BookStyles.BodyId ) ).ConfigureAwait( false );
                await BookStyleRefusedAsync( session, () => session.DeleteStyleAsync( "class:author" ) ).ConfigureAwait( false );
                await session.ApplyStyleAsync( PromotionParagraph( session ), created.Id ).ConfigureAwait( false );
                await BookStyleRefusedAsync( session, () => session.DeleteStyleAsync( created.Id ) ).ConfigureAwait( false );
            } ).ConfigureAwait( false );
    }
}
