namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private async Task ResourceEditing()
    {
        // Issue #13 (CODE-09): CSS and textual EPUB resources are editable with validation; this protects drafts of
        // CSS, the package and XHTML that apply together and restore through the book history.
        await Test( "CSS package XML and XHTML drafts apply together and restore through book history",
            async () =>
            {
                var book = await ResourceBook().ConfigureAwait( false );
                var original = book.Resources.ToDictionary( item => item.Key, item => item.Value );
                var session = new EditingSession();
                session.SetBook( BookSide.Revision, book );
                var css = session.Open( BookSide.Revision, "theme.css" );
                var package = session.Open( BookSide.Revision, "book.opf" );
                var content = session.Open( BookSide.Revision, "book.xhtml" );
                const string editedCss = "/* Č exact source */\r\np { color: #123456; font-size: 22px; -vendor-rule: retained; }\r\n";
                session.UpdateDraft( css, editedCss );
                session.UpdateDraft( package, "<?xml version='1.0' encoding='windows-1252'?>\n" + RetitledPackage( package, "Edited package" ) );
                session.UpdateDraft( content, content.Draft.Replace( "OCR error", "Staged paragraph", StringComparison.Ordinal ) );
                Check( !css.ReadOnly && !package.ReadOnly && css.Error is null && package.Error is null );

                var previewTitle = "";
                var previewCss = "";
                var analysis = new ReviewAnalysis( project =>
                {
                    previewTitle = project.After!.Title;
                    previewCss = project.After.GetResourceSource( css.Path );
                    return ReviewAnalysis.Inspect( project );
                } );
                Check( await analysis.PreviewDraftsAsync( session ).ConfigureAwait( false ) is not null );
                Check( previewTitle == "Edited package" && previewCss == editedCss );
                Check( book.Title != previewTitle && book.GetResourceSource( css.Path ) == css.Baseline );

                await session.ApplyDraftsAsync().ConfigureAwait( false );
                var applied = session.Project.After!;
                Check( applied.Title == "Edited package" && applied.GetResourceSource( css.Path ) == editedCss );
                Check( package.Draft.StartsWith( "<?xml version='1.0' encoding='utf-8'?>", StringComparison.Ordinal ) );
                Check( session is { HasDrafts: false, HistoryCount: 1 } );
                using ( var design = new DesignDocument( applied.GetDocumentSource( content.Path ), applied, content.Path ) )
                {
                    var paragraph = design.Blocks.First( element => element.LocalName == "p" );
                    Check( DesignDocument.Formatting( paragraph )[ "font-size" ] == "22px", "Applied CSS was absent from Design" );
                }
                var reloaded = await Book.LoadBytesAsync( "edited.epub", await applied.ExportBytesAsync().ConfigureAwait( false ) ).ConfigureAwait( false );
                Check( reloaded.Title == "Edited package" && reloaded.GetResourceSource( css.Path ) == editedCss );
                Check( reloaded.GetDocumentSource( content.Path ).Contains( "Staged paragraph", StringComparison.Ordinal ) );
                Check( original.Where( item => item.Key is not ( "theme.css" or "book.opf" or "book.xhtml" ) )
                    .All( item => reloaded.Resources[ item.Key ].SequenceEqual( item.Value ) ) );
                Check( applied.OriginalContent.SequenceEqual( book.OriginalContent ), "Source editing changed imported archive bytes" );

                await session.UndoAsync().ConfigureAwait( false );
                Check( session.Project.After!.Title == book.Title && css.Draft == Book.Decode( original[ css.Path ] ) );
                await session.RedoAsync().ConfigureAwait( false );
                Check( session.Project.After!.Title == "Edited package" && css.Draft == editedCss );
            } ).ConfigureAwait( false );

        // Issue #13 (CODE-09): resource drafts are validated before they apply; this protects malformed CSS and XML
        // that stay exact drafts and prevent a partial application.
        await Test( "Malformed CSS and XML remain exact drafts and prevent partial resource application",
            async () =>
            {
                var book = await ResourceBook().ConfigureAwait( false );
                var session = new EditingSession();
                session.SetBook( BookSide.Revision, book );
                var css = session.Open( BookSide.Revision, "theme.css" );
                var package = session.Open( BookSide.Revision, "book.opf" );
                const string validCss = "p { color: blue; }";
                session.UpdateDraft( css, validCss );
                const string malformed = "p {\ncontent: \"unfinished\n}";
                session.UpdateDraft( css, malformed );
                Check( css is { Draft: malformed, ValidPreview: validCss, Diagnostic.Line: >= 2 } );
                Check( session.UndoDraft( css ) && css is { Draft: validCss, Error: null } );
                Check( session.RedoDraft( css ) && css is { Draft: malformed, Error: not null } );
                session.UpdateDraft( css, validCss );
                const string invalidXml = "<package>\n<metadata></package>";
                session.UpdateDraft( package, invalidXml );
                Check( package.Draft == invalidXml && package.ValidPreview == package.Baseline && package.Diagnostic is { Line: 2 } );
                var rejected = false;
                try
                {
                    await session.ApplyDraftsAsync().ConfigureAwait( false );
                }
                catch ( InvalidDataException )
                {
                    rejected = true;
                }
                Check( rejected && ReferenceEquals( session.Project.After, book ) && session.HistoryCount == 0 );
                Check( css.Draft == validCss && package.Draft == invalidXml && book.GetResourceSource( css.Path ) == css.Baseline );
                package.Discard();
                await session.ApplyDraftsAsync().ConfigureAwait( false );
                Check( session.Project.After!.GetResourceSource( css.Path ) == validCss );
            } ).ConfigureAwait( false );

        await Test( "Well-formed package edits cannot replace a valid book with an unreadable EPUB",
            async () =>
            {
                var book = await ResourceBook().ConfigureAwait( false );
                var session = new EditingSession();
                session.SetBook( BookSide.Revision, book );
                var container = session.Open( BookSide.Revision, "META-INF/container.xml" );
                var xml = XDocument.Parse( container.Draft );
                xml.Descendants().Single( element => element.Name.LocalName == "rootfile" ).SetAttributeValue( "full-path", "missing.opf" );
                session.UpdateDraft( container, xml.ToString( SaveOptions.DisableFormatting ) );
                Check( container.Error is null );
                var rejected = false;
                try
                {
                    await session.ApplyDraftsAsync().ConfigureAwait( false );
                }
                catch ( InvalidDataException )
                {
                    rejected = true;
                }
                Check( rejected && ReferenceEquals( session.Project.After, book ) && container.Modified && !session.CanUndo );
                Check( book.GetResourceSource( container.Path ) == container.Baseline );
            } ).ConfigureAwait( false );

        // Introduced by commit b4d85035 ("Stage textual resource drafts in named style transactions"), a follow-up to
        // issue #13 (CODE-09); no issue is recorded for it. It protects pending CSS and package drafts in their own
        // Undo checkpoint.
        await Test( "Named style transactions preserve pending CSS and package drafts in a separate Undo checkpoint",
            async () =>
            {
                var book = await ResourceBook().ConfigureAwait( false );
                var session = new EditingSession();
                session.SetBook( BookSide.Revision, book );
                var css = session.Open( BookSide.Revision, "theme.css" );
                var baseline = css.Baseline;
                var package = session.Open( BookSide.Revision, "book.opf" );
                const string editedCss = "p { font-size: 21px; }";
                session.UpdateDraft( css, editedCss );
                session.UpdateDraft( package, RetitledPackage( package, "Draft metadata retained" ) );
                await session.ModifyStyleAsync( BookStyles.Copy( BookStyles.Defaults[ 0 ] ) ).ConfigureAwait( false );
                Check( session is { HasDrafts: false, HistoryCount: 2 } );
                Check( session.Project.After!.Title == "Draft metadata retained" && css.Draft == editedCss );
                await session.UndoAsync().ConfigureAwait( false );
                Check( session.Project.After!.Title == "Draft metadata retained" && css.Draft == editedCss );
                await session.UndoAsync().ConfigureAwait( false );
                Check( session.Project.After!.Title == book.Title && css.Draft == baseline );
            } ).ConfigureAwait( false );

        await Test( "Raw CSS replacement validates resource syntax and originals and binary assets remain read only",
            async () =>
            {
                var book = await ResourceBook().ConfigureAwait( false );
                var session = new EditingSession();
                session.SetBook( BookSide.Revision, book );
                session.SetBook( BookSide.Original, await ResourceBook().ConfigureAwait( false ) );
                var css = session.Open( BookSide.Revision, "theme.css" );
                var input = new SourceSearchInput( BookSide.Revision, css.Path, css.Draft, css.ReadOnly )
                {
                    RequireXhtml = false
                };
                var matches = SourceSearch.Find( [ input ], "18px" ).Matches;
                var plan = session.PreviewReplacement( matches, "24px" );
                session.ApplyReplacement( plan );
                Check( css.Draft.Contains( "24px", StringComparison.Ordinal ) && css.Error is null );
                Check( session.UndoDraft( css ) && css.Draft == css.Baseline );
                Check( session.Open( BookSide.Original, css.Path ).ReadOnly );
                Check( session.Open( BookSide.Original, "book.opf" ).ReadOnly );
                Check( !session.CanEditSource( BookSide.Revision, "asset.bin" ) );
            } ).ConfigureAwait( false );
    }

    private static async Task<Book> ResourceBook()
    {
        var book = await Sample( "revision.epub" ).ConfigureAwait( false );
        var package = Book.ReadXml( book.Resources[ "book.opf" ] );
        var ns = package.Root!.Name.Namespace;
        package.Descendants( ns + "manifest" ).Single().Add( new XElement( ns + "item",
            new XAttribute( "id", "theme" ), new XAttribute( "href", "theme.css" ), new XAttribute( "media-type", "text/css" ) ) );
        book.Resources[ "book.opf" ] = [ .. Encoding.UTF8.GetBytes( package.ToString() ) ];
        book.Resources[ "theme.css" ] = [ .. Encoding.UTF8.GetBytes( "p { font-size: 18px; }\n" ) ];
        book.Resources[ "asset.bin" ] = [ 0, 127, 255 ];
        await book.ReplaceDocumentSourceAsync( "book.xhtml", book.GetDocumentSource( "book.xhtml" )
            .Replace( "</head>", "<link rel='stylesheet' href='theme.css'/></head>", StringComparison.Ordinal ) ).ConfigureAwait( false );
        return await Book.LoadBytesAsync( "resources.epub", await book.ExportBytesAsync().ConfigureAwait( false ) ).ConfigureAwait( false );
    }

    // The package draft with its title set to title, serialized without reformatting the rest of the package.
    private static string RetitledPackage( SourceBuffer package, string title )
    {
        var xml = XDocument.Parse( package.Draft );
        xml.Descendants().Single( element => element.Name.LocalName == "title" ).Value = title;
        return xml.ToString( SaveOptions.DisableFormatting );
    }
}
