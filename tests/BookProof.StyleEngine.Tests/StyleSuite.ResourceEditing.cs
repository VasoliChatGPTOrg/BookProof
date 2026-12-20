using Xunit;

namespace Vipl.BookProof.StyleEngine.Tests;

public sealed partial class StyleSuite
{

    // Introduced by commit b4d85035 ("Stage textual resource drafts in named style transactions"), a follow-up to
    // issue #13 (CODE-09); no issue is recorded for it. It protects pending CSS and package drafts in their own
    // Undo checkpoint.
    [ Fact( DisplayName = "Named style transactions preserve pending CSS and package drafts in a separate Undo checkpoint" ) ]
    public async Task NamedStyleTransaction()
    {
        var ( book, session ) = await ResourceSessionAsync();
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
