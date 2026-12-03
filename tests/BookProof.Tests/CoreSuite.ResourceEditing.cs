namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private async Task ResourceEditing()
    {
        await Test( "CSS package XML and XHTML drafts apply together and restore through book history",
            async () =>
        {
            var book = await ResourceBook();
            var original = book.Resources.ToDictionary( item => item.Key, item => item.Value );
            var session = new EditingSession();
            session.SetBook( BookSide.Revision, book );
            var css = session.Open( BookSide.Revision, "theme.css" );
            var package = session.Open( BookSide.Revision, "book.opf" );
            var content = session.Open( BookSide.Revision, "book.xhtml" );
            var packageXml = XDocument.Parse( package.Draft );
            packageXml.Descendants().Single( element => element.Name.LocalName == "title" ).Value = "Edited package";
            var editedCss = "/* Č exact source */\r\np { color: #123456; font-size: 22px; -vendor-rule: retained; }\r\n";
            session.UpdateDraft( css, editedCss );
            session.UpdateDraft( package, "<?xml version='1.0' encoding='windows-1252'?>\n" + packageXml.ToString( SaveOptions.DisableFormatting ) );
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
            Check( await analysis.PreviewDraftsAsync( session ) is not null );
            Check( previewTitle == "Edited package" && previewCss == editedCss );
            Check( book.Title != previewTitle && book.GetResourceSource( css.Path ) == css.Baseline );

            await session.ApplyDraftsAsync();
            var applied = session.Project.After!;
            Check( applied.Title == "Edited package" && applied.GetResourceSource( css.Path ) == editedCss );
            Check( package.Draft.StartsWith( "<?xml version='1.0' encoding='utf-8'?>", StringComparison.Ordinal ) );
            Check( !session.HasDrafts && session.HistoryCount == 1 );
            using ( var design = new DesignDocument( applied.GetDocumentSource( content.Path ), applied, content.Path ) )
            {
                var paragraph = design.Blocks.First( element => element.LocalName == "p" );
                Check( design.Formatting( paragraph )[ "font-size" ] == "22px", "Applied CSS was absent from Design" );
            }
            var reloaded = await Book.LoadBytesAsync( "edited.epub", await applied.ExportBytesAsync() );
            Check( reloaded.Title == "Edited package" && reloaded.GetResourceSource( css.Path ) == editedCss );
            Check( reloaded.GetDocumentSource( content.Path ).Contains( "Staged paragraph", StringComparison.Ordinal ) );
            Check( original.Where( item => item.Key is not ( "theme.css" or "book.opf" or "book.xhtml" ) )
                .All( item => reloaded.Resources[ item.Key ].SequenceEqual( item.Value ) ) );
            Check( applied.OriginalContent.SequenceEqual( book.OriginalContent ), "Source editing changed imported archive bytes" );

            await session.UndoAsync();
            Check( session.Project.After!.Title == book.Title && css.Draft == Book.Decode( original[ css.Path ] ) );
            await session.RedoAsync();
            Check( session.Project.After!.Title == "Edited package" && css.Draft == editedCss );
        } );

        await Test( "Malformed CSS and XML remain exact drafts and prevent partial resource application",
            async () =>
        {
            var book = await ResourceBook();
            var session = new EditingSession();
            session.SetBook( BookSide.Revision, book );
            var css = session.Open( BookSide.Revision, "theme.css" );
            var package = session.Open( BookSide.Revision, "book.opf" );
            var validCss = "p { color: blue; }";
            session.UpdateDraft( css, validCss );
            var malformed = "p {\ncontent: \"unfinished\n}";
            session.UpdateDraft( css, malformed );
            Check( css.Draft == malformed && css.ValidPreview == validCss && css.Diagnostic is { Line: >= 2 } );
            Check( session.UndoDraft( css ) && css.Draft == validCss && css.Error is null );
            Check( session.RedoDraft( css ) && css.Draft == malformed && css.Error is not null );
            session.UpdateDraft( css, validCss );
            var invalidXml = "<package>\n<metadata></package>";
            session.UpdateDraft( package, invalidXml );
            Check( package.Draft == invalidXml && package.ValidPreview == package.Baseline && package.Diagnostic is { Line: 2 } );
            var rejected = false;
            try
            {
                await session.ApplyDraftsAsync();
            }
            catch ( InvalidDataException )
            {
                rejected = true;
            }
            Check( rejected && ReferenceEquals( session.Project.After, book ) && session.HistoryCount == 0 );
            Check( css.Draft == validCss && package.Draft == invalidXml && book.GetResourceSource( css.Path ) == css.Baseline );
            package.Discard();
            await session.ApplyDraftsAsync();
            Check( session.Project.After!.GetResourceSource( css.Path ) == validCss );
        } );

        await Test( "Well-formed package edits cannot replace a valid book with an unreadable EPUB",
            async () =>
        {
            var book = await ResourceBook();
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
                await session.ApplyDraftsAsync();
            }
            catch ( InvalidDataException )
            {
                rejected = true;
            }
            Check( rejected && ReferenceEquals( session.Project.After, book ) && container.Modified && !session.CanUndo );
            Check( book.GetResourceSource( container.Path ) == container.Baseline );
        } );

        await Test( "Named style transactions preserve pending CSS and package drafts in a separate Undo checkpoint",
            async () =>
        {
            var book = await ResourceBook();
            var session = new EditingSession();
            session.SetBook( BookSide.Revision, book );
            var css = session.Open( BookSide.Revision, "theme.css" );
            var baseline = css.Baseline;
            var package = session.Open( BookSide.Revision, "book.opf" );
            var xml = XDocument.Parse( package.Draft );
            xml.Descendants().Single( element => element.Name.LocalName == "title" ).Value = "Draft metadata retained";
            var editedCss = "p { font-size: 21px; }";
            session.UpdateDraft( css, editedCss );
            session.UpdateDraft( package, xml.ToString( SaveOptions.DisableFormatting ) );
            await session.ModifyStyleAsync( BookStyles.Copy( BookStyles.Defaults[ 0 ] ) );
            Check( !session.HasDrafts && session.HistoryCount == 2 );
            Check( session.Project.After!.Title == "Draft metadata retained" && css.Draft == editedCss );
            await session.UndoAsync();
            Check( session.Project.After!.Title == "Draft metadata retained" && css.Draft == editedCss );
            await session.UndoAsync();
            Check( session.Project.After!.Title == book.Title && css.Draft == baseline );
        } );

        await Test( "Raw CSS replacement validates resource syntax and originals and binary assets remain read only",
            async () =>
        {
            var book = await ResourceBook();
            var session = new EditingSession();
            session.SetBook( BookSide.Revision, book );
            session.SetBook( BookSide.Original, await ResourceBook() );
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
        } );
    }

    private async Task<Book> ResourceBook()
    {
        var book = await Sample( "revision.epub" );
        var package = Book.ReadXml( book.Resources[ "book.opf" ] );
        var ns = package.Root!.Name.Namespace;
        package.Descendants( ns + "manifest" ).Single().Add( new XElement( ns + "item",
            new XAttribute( "id", "theme" ), new XAttribute( "href", "theme.css" ), new XAttribute( "media-type", "text/css" ) ) );
        book.Resources[ "book.opf" ] = [ .. Encoding.UTF8.GetBytes( package.ToString() ) ];
        book.Resources[ "theme.css" ] = [ .. Encoding.UTF8.GetBytes( "p { font-size: 18px; }\n" ) ];
        book.Resources[ "asset.bin" ] = [ 0, 127, 255 ];
        await book.ReplaceDocumentSourceAsync( "book.xhtml", book.GetDocumentSource( "book.xhtml" )
            .Replace( "</head>", "<link rel='stylesheet' href='theme.css'/></head>", StringComparison.Ordinal ) );
        return await Book.LoadBytesAsync( "resources.epub", await book.ExportBytesAsync() );
    }
}
