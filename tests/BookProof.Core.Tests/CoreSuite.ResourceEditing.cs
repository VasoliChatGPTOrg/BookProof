using Xunit;

namespace Vipl.BookProof.Tests;

public sealed partial class CoreSuite
{
    // Issue #13 (CODE-09): resource drafts are validated before they apply; this protects malformed CSS and XML
    // that stay exact drafts and prevent a partial application.
    [ Fact( DisplayName = "Malformed CSS and XML remain exact drafts and prevent partial resource application" ) ]
    public async Task MalformedCss()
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
        Assert.True( css is { Draft: malformed, ValidPreview: validCss, Diagnostic.Line: >= 2 } );
        Assert.True( session.UndoDraft( css ) && css is { Draft: validCss, Error: null } );
        Assert.True( session.RedoDraft( css ) && css is { Draft: malformed, Error: not null } );
        session.UpdateDraft( css, validCss );
        const string invalidXml = "<package>\n<metadata></package>";
        session.UpdateDraft( package, invalidXml );
        Assert.True( package.Draft == invalidXml && package.ValidPreview == package.Baseline && package.Diagnostic is { Line: 2 } );
        var rejected = false;
        try
        {
            await session.ApplyDraftsAsync( ct: TestContext.Current.CancellationToken );
        }
        catch ( InvalidDataException )
        {
            rejected = true;
        }

        Assert.True( rejected && ReferenceEquals( session.Project.After, book ) && session.HistoryCount == 0 );
        Assert.True( css.Draft == validCss && package.Draft == invalidXml && book.GetResourceSource( css.Path ) == css.Baseline );
        package.Discard();
        await session.ApplyDraftsAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( session.Project.After!.GetResourceSource( css.Path ) == validCss );
    }

    [ Fact( DisplayName = "Well-formed package edits cannot replace a valid book with an unreadable EPUB" ) ]
    public async Task ValidPackage()
    {
        var book = await ResourceBook();
        var session = new EditingSession();
        session.SetBook( BookSide.Revision, book );
        var container = session.Open( BookSide.Revision, "META-INF/container.xml" );
        var xml = XDocument.Parse( container.Draft );
        xml.Descendants().Single( element => element.Name.LocalName == "rootfile" ).SetAttributeValue( "full-path", "missing.opf" );
        session.UpdateDraft( container, xml.ToString( SaveOptions.DisableFormatting ) );
        Assert.True( container.Error is null );
        var rejected = false;
        try
        {
            await session.ApplyDraftsAsync( ct: TestContext.Current.CancellationToken );
        }
        catch ( InvalidDataException )
        {
            rejected = true;
        }

        Assert.True( rejected && ReferenceEquals( session.Project.After, book ) && container.Modified && !session.CanUndo );
        Assert.True( book.GetResourceSource( container.Path ) == container.Baseline );
    }

    // Introduced by commit b4d85035 ("Stage textual resource drafts in named style transactions"), a follow-up to
    // issue #13 (CODE-09); no issue is recorded for it. It protects pending CSS and package drafts in their own
    // Undo checkpoint.
    [ Fact( DisplayName = "Named style transactions preserve pending CSS and package drafts in a separate Undo checkpoint" ) ]
    public async Task NamedStyleTransaction()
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
        await session.ModifyStyleAsync( BookStyles.Copy( BookStyles.Defaults[ 0 ] ), ct: TestContext.Current.CancellationToken );
        Assert.True( session is { HasDrafts: false, HistoryCount: 2 } );
        Assert.True( session.Project.After!.Title == "Draft metadata retained" && css.Draft == editedCss );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( session.Project.After!.Title == "Draft metadata retained" && css.Draft == editedCss );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( session.Project.After!.Title == book.Title && css.Draft == baseline );
    }
}
