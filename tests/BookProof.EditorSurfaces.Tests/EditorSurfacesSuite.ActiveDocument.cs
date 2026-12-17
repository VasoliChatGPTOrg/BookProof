using Vipl.BookProof.Core;
using Xunit;

namespace Vipl.BookProof.EditorSurfaces.Tests;

public sealed partial class EditorSurfacesSuite
{
    // #636: opening an original must not overwrite the remembered revision even when both books share a path.
    [ Fact ]
    public async Task ResumesRevisionAfterComparing()
    {
        var book = await ChapterBook( ( First.Path, "<p>First</p>" ), ( "last.xhtml", "<p>Last</p>" ) );
        var session = RevisionSession( book );
        var state = session.Workspace;
        state.Mode = WorkMode.Edit;
        state.PdfFocused = true;
        ActiveDocument active = new( () => session );
        active.SelectForRebuild( Side, "last.xhtml" );
        active.Activate( BookSide.Original, book, First.Path, () => state.Mode = WorkMode.Compare );
        Assert.Equal( WorkMode.Compare, state.Mode );
        Assert.False( state.PdfFocused );
        Assert.Equal( First.Path, state.ActiveResources[ BookSide.Original ] );
        active.ResumeRevision( book );
        Assert.Equal( Side, state.ActiveSide );
        Assert.Equal( "last.xhtml", state.ActivePath );
    }

    // #654: the window may replace the whole session while retaining its editor surfaces.
    [ Fact ]
    public async Task ReconcilesTheCurrentSession()
    {
        var session = RevisionSession( await ChapterBook( ( First.Path, "<p>First</p>" ) ) );
        ActiveDocument active = new( () => session );
        active.SelectForRebuild( Side, First.Path );
        session = RevisionSession( await ChapterBook( ( "next.xhtml", "<p>Next</p>" ) ) );
        session.Workspace.ViewFor( Side, "next.xhtml" ).Editor = EditorView.Code;
        active.SelectSideForRebuild( BookSide.Original );
        active.Reconcile();
        Assert.Equal( Side, session.Workspace.ActiveSide );
        Assert.Equal( "next.xhtml", session.Workspace.ActivePath );
        Assert.Equal( EditorView.Code, session.Workspace.Editor );
    }
}
