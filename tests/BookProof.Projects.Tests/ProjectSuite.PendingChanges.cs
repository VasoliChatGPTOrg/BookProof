using Xunit;

namespace Vipl.BookProof.Projects.Tests;

public sealed partial class ProjectSuite
{
    [ Fact( DisplayName = "Pending source edits Apply and project Save have distinct immutable states across both history levels" ) ]
    public async Task PendingSource()
    {
        var session = await SourceSession();
        session.MarkSaved();
        var buffer = session.Open( BookSide.Revision, "book.xhtml" );
        var clean = session.CaptureChanges();
        Assert.True( clean is { RequiresSave: false, Drafts.IsEmpty: true } );
        session.UpdateDraft( buffer, buffer.Draft.Replace( "Alpha", "Typed", StringComparison.Ordinal ) );
        var draft = session.CaptureChanges();
        Assert.True( draft is { RequiresSave: true, ProjectDirty: true } && draft.Drafts.Single() is { Modified: true, SyntaxValid: true, CanUndo: true } );
        Assert.True( clean.Drafts.IsEmpty && !clean.RequiresSave, "An immutable earlier change overview followed a live draft" );
        await session.ApplyDraftsAsync( ct: TestContext.Current.CancellationToken );
        var applied = session.CaptureChanges();
        Assert.True( applied.Drafts.IsEmpty && applied is { ProjectDirty: true, RequiresSave: true } && !buffer.CaptureEditState().Modified );
        Assert.True( draft.Drafts.Single().Modified && session.DescribeHistory( buffer, false ).Scope == HistoryScope.Revision );
        Assert.True( session.MarkSaved( session.ChangeVersion ) && !session.CaptureChanges().RequiresSave );
        await session.StepHistoryAsync( buffer, false, ct: TestContext.Current.CancellationToken );
        Assert.True( session.CaptureChanges() is { ProjectDirty: true, RequiresSave: true, Drafts.IsEmpty: true }, "Undo of a committed transaction was confused with an unapplied draft" );
    }

    [ Fact( DisplayName = "CSS inactive and read-only source states use one fact snapshot without treating syntax as completed profile validation" ) ]
    public async Task CssPendingState()
    {
        var session = await SourceSession();
        session.SetBook( BookSide.Original, await LoadSourceSample( "original.html", TestContext.Current.CancellationToken ) );
        session.Project.After!.Resources[ "state.css" ] = [ .. "p { color: black }"u8 ];
        var first = session.Open( BookSide.Revision, "book.xhtml" );
        var css = session.Open( BookSide.Revision, "state.css" );
        var original = session.Open( BookSide.Original, session.Project.Before!.Documents[ 0 ].Path );
        session.UpdateDraft( first, first.Draft + "<!-- pending XHTML -->" );
        session.UpdateDraft( css, "p {\ncontent: \"unfinished\n}" );
        var changes = session.CaptureChanges();
        Assert.True( changes.Drafts.Length == 2
            && changes.InvalidDrafts == 1
            && changes.Drafts.All( draft => draft is { Side: BookSide.Revision, ReadOnly: false } ) );
        var invalid = changes.Drafts.Single( draft => draft.Path == css.Path );
        Assert.True( invalid is { SyntaxValid: false, Error: not null, Line: >= 1, Column: >= 1 } );
        Assert.True( session.CaptureHistory( first ).Drafts.Single( draft => draft.Path == css.Path ) == invalid );
        Assert.True( original.CaptureEditState() is { ReadOnly: true, Modified: false, CanUndo: false, CanRedo: false } );
        session.UpdateDraft( css, css.Baseline );
        Assert.True( changes.InvalidDrafts == 1
            && !session.CaptureChanges().Drafts.Any( draft => draft.Path == css.Path ), "A source-state snapshot was mutated by a later correction" );
    }
}
