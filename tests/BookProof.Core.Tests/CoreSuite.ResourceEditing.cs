namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private async Task ResourceEditing()
    {
        // Issue #13 (CODE-09): resource drafts are validated before they apply; this protects malformed CSS and XML
        // that stay exact drafts and prevent a partial application.
        await Test( "Malformed CSS and XML remain exact drafts and prevent partial resource application",
            async () =>
            {
                var book = await ResourceBook();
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

        // Introduced by commit b4d85035 ("Stage textual resource drafts in named style transactions"), a follow-up to
        // issue #13 (CODE-09); no issue is recorded for it. It protects pending CSS and package drafts in their own
        // Undo checkpoint.
        await Test( "Named style transactions preserve pending CSS and package drafts in a separate Undo checkpoint",
            async () =>
            {
                var book = await ResourceBook();
                var session = new EditingSession();
                session.SetBook( BookSide.Revision, book );
                var css = session.Open( BookSide.Revision, "theme.css" );
                var baseline = css.Baseline;
                var package = session.Open( BookSide.Revision, "book.opf" );
                const string editedCss = "p { font-size: 21px; }";
                session.UpdateDraft( css, editedCss );
                session.UpdateDraft( package, RetitledPackage( package, "Draft metadata retained" ) );
                await session.ModifyStyleAsync( BookStyles.Copy( BookStyles.Defaults[ 0 ] ) );
                Check( session is { HasDrafts: false, HistoryCount: 2 } );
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
}
