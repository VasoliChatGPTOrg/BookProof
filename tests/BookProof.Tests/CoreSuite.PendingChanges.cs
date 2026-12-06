namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private async Task PendingChangeStates()
    {
        await Test( "Pending source edits Apply and project Save have distinct immutable states across both history levels",
            async () =>
            {
                var session = await SourceSession().ConfigureAwait( false );
                session.MarkSaved();
                var buffer = session.Open( BookSide.Revision, "book.xhtml" );
                var clean = session.CaptureChanges();
                Check( clean is { RequiresSave: false, Drafts.IsEmpty: true } );
                session.UpdateDraft( buffer, buffer.Draft.Replace( "Alpha", "Typed", StringComparison.Ordinal ) );
                var draft = session.CaptureChanges();
                Check( draft is { RequiresSave: true, ProjectDirty: true } && draft.Drafts.Single() is { Modified: true, SyntaxValid: true, CanUndo: true } );
                Check( clean.Drafts.IsEmpty && !clean.RequiresSave, "An immutable earlier change overview followed a live draft" );
                await session.ApplyDraftsAsync().ConfigureAwait( false );
                var applied = session.CaptureChanges();
                Check( applied.Drafts.IsEmpty && applied is { ProjectDirty: true, RequiresSave: true } && !buffer.CaptureEditState().Modified );
                Check( draft.Drafts.Single().Modified && session.DescribeHistory( buffer, false ).Scope == HistoryScope.Revision );
                Check( session.MarkSaved( session.ChangeVersion ) && !session.CaptureChanges().RequiresSave );
                await session.StepHistoryAsync( buffer, false ).ConfigureAwait( false );
                Check( session.CaptureChanges() is { ProjectDirty: true, RequiresSave: true, Drafts.IsEmpty: true },
                    "Undo of a committed transaction was confused with an unapplied draft" );
            } ).ConfigureAwait( false );

        await Test( "CSS inactive and read-only source states use one fact snapshot without treating syntax as completed profile validation",
            async () =>
            {
                var session = await SourceSession().ConfigureAwait( false );
                session.SetBook( BookSide.Original, await Sample( "original.html" ).ConfigureAwait( false ) );
                session.Project.After!.Resources[ "state.css" ] = [ .. Encoding.UTF8.GetBytes( "p { color: black }" ) ];
                var first = session.Open( BookSide.Revision, "book.xhtml" );
                var css = session.Open( BookSide.Revision, "state.css" );
                var original = session.Open( BookSide.Original, session.Project.Before!.Documents[ 0 ].Path );
                session.UpdateDraft( first, first.Draft + "<!-- pending XHTML -->" );
                session.UpdateDraft( css, "p {\ncontent: \"unfinished\n}" );
                var changes = session.CaptureChanges();
                Check( changes.Drafts.Length == 2 && changes.InvalidDrafts == 1 && changes.Drafts.All( draft => draft is { Side: BookSide.Revision, ReadOnly: false } ) );
                var invalid = changes.Drafts.Single( draft => draft.Path == css.Path );
                Check( invalid is { SyntaxValid: false, Error: not null, Line: >= 1, Column: >= 1 } );
                Check( session.CaptureHistory( first ).Drafts.Single( draft => draft.Path == css.Path ) == invalid );
                Check( original.CaptureEditState() is { ReadOnly: true, Modified: false, CanUndo: false, CanRedo: false } );
                session.UpdateDraft( css, css.Baseline );
                Check( changes.InvalidDrafts == 1 && !session.CaptureChanges().Drafts.Any( draft => draft.Path == css.Path ),
                    "A source-state snapshot was mutated by a later correction" );
            } ).ConfigureAwait( false );
    }
}
