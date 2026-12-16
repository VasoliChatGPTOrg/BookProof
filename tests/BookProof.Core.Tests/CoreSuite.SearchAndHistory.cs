using Vipl.BookProof.Core.Localization;

namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private async Task SearchAndHistory()
    {
        // Issue #159 (FIND-06): replacement preserves structure and produces clear errors; this protects the
        // tokenization it relies on, which keeps supplementary scalars and never normalizes isolated surrogate halves.
        await Test( "Projection tokenization retains supplementary scalars and never normalizes isolated surrogate halves",
            async () =>
            {
                const string raw = "Čaj 😀 𐐀 e\u0301";
                var tokens = TextProjection.Tokenize( raw, new() );
                Check( tokens is [ _, { Value: "😀" }, { Value: "𐐀" }, { Key: "é" } ] );
                Check( tokens.All( token => raw.Substring( token.Start, token.Length ) == token.Value ) && tokens[ 1 ].Length == 2 && tokens[ 2 ].Length == 2 );
                var malformed = TextProjection.Tokenize( "bad\uD83D", new() );
                Check( malformed.Last().Value == "\uD83D" && malformed.Last().Key == "\uD83D" );
                Check( Compare( await Html( "<p>Čaj 😀</p>" ), await Html( "<p>Čaj 😃</p>" ) ).Changes.Count == 1 );
            } );
        // Introduced by b6e06da8 "Share document draft undo history between Code Design and Split" (no issue cited): shared
        // draft history restores valid previews through invalid edits and clears Redo only on a new branch.
        await Test( "Shared draft history restores valid previews through invalid edits and clears redo only on a new branch",
            async () =>
            {
                var book = await Sample( "revision.epub" );
                var original = await Sample( "original.html" );
                var session = new EditingSession( new ReviewProject
                {
                    Before = original
                } );
                session.SetBook( BookSide.Revision, book );
                var buffer = session.Open( BookSide.Revision, "book.xhtml" );
                var baseline = buffer.Draft;
                var other = session.Open( BookSide.Revision, "nav.xhtml" );
                session.UpdateDraft( other, "<html" );
                var a = baseline.Replace( "OCR error", "First" );
                var b = baseline.Replace( "OCR error", "Second" );
                session.UpdateDraft( buffer, a );
                session.UpdateDraft( buffer, "<html" );
                session.UpdateDraft( buffer, b );
                var revision = buffer.Revision;
                Check( session.UndoDraft( buffer ) && buffer is { Draft: "<html", Error: not null } && buffer.ValidPreview == a && buffer.Revision > revision );
                Check( session.UndoDraft( buffer ) && buffer.Draft == a && buffer.Error is null && buffer.ValidPreview == a );
                Check( session.UndoDraft( buffer ) && buffer.Draft == baseline && buffer is { Modified: false, CanUndo: false, CanRedo: true } && other.Draft == "<html" );
                Check( session.RedoDraft( buffer ) && buffer.Draft == a );
                session.UpdateDraft( buffer, a );
                Check( buffer.CanRedo );
                session.UpdateDraft( buffer, b );
                Check( !buffer.CanRedo );
                Check( session.UndoDraft( buffer ) && buffer.Draft == a );
                buffer.Discard();
                Check( buffer.Draft == baseline && buffer is { CanUndo: false, CanRedo: false } );
                Check( !session.UndoDraft( buffer ) );
                var readOnly = session.Open( BookSide.Original, original.Documents[ 0 ].Path );
                try
                {
                    session.UndoDraft( readOnly );
                    throw new CheckFailedException( "Original draft history was writable" );
                }
                catch ( InvalidOperationException )
                {
                }
                Check( readOnly is { CanUndo: false, CanRedo: false } );
                var foreign = new EditingSession();
                try
                {
                    foreign.UndoDraft( buffer );
                    throw new CheckFailedException( "Foreign buffer accepted" );
                }
                catch ( InvalidOperationException )
                {
                }
            } );
        // Issue #160 (MODE-08): Code, Design and Split share one document session and one dirty/Undo model; this protects
        // Apply as a boundary of the draft history that keeps only the text typed while the drafts were applied.
        await Test( "Draft history forms a commit boundary and retains only unapplied concurrent text after Apply",
            async () =>
            {
                var ( _, session, buffer ) = await RevisionDocumentSession();
                var baseline = buffer.Draft;
                session.UpdateDraft( buffer, baseline.Replace( "OCR error", "Committed edit" ) );
                await session.ApplyDraftsAsync();
                Check( buffer is { CanUndo: false, CanRedo: false, Modified: false } && session.CanUndo );
                await session.UndoAsync();
                Check( buffer.Draft == baseline && !buffer.CanUndo );
                await session.RedoAsync();
                Check( buffer.Draft.Contains( "Committed edit" ) && !buffer.CanUndo );
                session.UpdateDraft( buffer, buffer.Draft.Replace( "Committed edit", "Staged edit" ) );
                var staged = buffer.Draft;
                var ( pending, resume ) = await StartWithDeferredContinuation( () => session.ApplyDraftsAsync() );
                session.UpdateDraft( buffer, staged.Replace( "Staged edit", "Later typing" ) );
                resume();
                await pending;
                Check( buffer.Baseline == staged && buffer.Draft.Contains( "Later typing" ) && buffer is { Modified: true, CanUndo: true } );
                Check( session.UndoDraft( buffer ) && buffer.Draft == staged && !buffer.Modified );
                Check( buffer is { CanUndo: false, CanRedo: true } );
                Check( session.RedoDraft( buffer ) && buffer.Draft.Contains( "Later typing" ) );
            } );
        // Introduced by 40987858 "Reject stale book transactions and stage drafts off the UI thread" (no issue cited):
        // applying drafts to a book that changed after staging is refused and keeps both the draft and the newer resource.
        await Test( "Apply rejects a stale staged book and retains both the draft and the newer resource",
            async () =>
            {
                var book = await Sample( "revision.epub" );
                var session = new EditingSession( new ReviewProject
                {
                    After = book
                } );
                var buffer = session.Open( BookSide.Revision, "book.xhtml" );
                var draft = buffer.Draft.Replace( "OCR error", "Pending edit" );
                session.UpdateDraft( buffer, draft );

                var ( apply, resume ) = await StartWithDeferredContinuation( () => session.ApplyDraftsAsync() );
                book.Resources[ "updated.txt" ] = [ 1, 2, 3 ];
                resume();
                try
                {
                    await apply;
                    throw new CheckFailedException( "Apply replaced the newer committed book." );
                }
                catch ( InvalidOperationException error )
                {
                    Check( error.Message == ErrorText.TheRevisionChangedWhileApplyingDraftsRetryWithThe );
                }

                Check( ReferenceEquals( session.Project.After, book ) && book.Resources.ContainsKey( "updated.txt" ) );
                Check( buffer.Draft == draft && buffer.Modified && !session.CanUndo );
                await session.ApplyDraftsAsync();
                Check( session.Project.After!.Resources.ContainsKey( "updated.txt" ) && !buffer.Modified && session.CanUndo );
            } );
        // Issue #160 (MODE-08): each source buffer owns a bounded minimal-patch draft history shared by Code, Design and
        // Split; this protects the bound on retained edits, kept without whole document snapshots.
        await Test( "Shared draft history bounds retained edits without retaining whole valid document snapshots",
            async () =>
            {
                var ( _, session, buffer ) = await RevisionDocumentSession();
                var baseline = buffer.Draft;
                for ( var i = 0; i < 300; i ++ )
                {
                    session.UpdateDraft( buffer, baseline + $"<!-- {i} -->" );
                }

                var count = 0;
                while ( session.UndoDraft( buffer ) )
                {
                    count ++;
                }

                Check( count == 256 && buffer is { CanUndo: false, CanRedo: true, Modified: true } );
                while ( session.RedoDraft( buffer ) )
                {
                }
                Check( buffer.Draft == baseline + "<!-- 299 -->" );
            } );
    }

    /// <summary>A session over the revision sample with its book.xhtml open, where the replacement and history checks start.</summary>
    private static readonly TimeSpan DeferredContinuationTimeout = TimeSpan.FromSeconds( 10 );

    /// <summary>Holds the continuation after the worker stage so a test acts as the owner thread between staging and commit.</summary>
    private static async Task<( Task Operation, Action Resume )> StartWithDeferredContinuation( Func<Task> start )
    {
        var context = new DeferredContinuation();
        var previous = SynchronizationContext.Current;
        Task operation;
        try
        {
            SynchronizationContext.SetSynchronizationContext( context );
            operation = start();
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext( previous );
        }

        return ( operation, await context.Pending.Task.WaitAsync( DeferredContinuationTimeout ) );
    }

    private sealed class DeferredContinuation : SynchronizationContext
    {
        internal TaskCompletionSource<Action> Pending { get; } = new( TaskCreationOptions.RunContinuationsAsynchronously );

        public override void Post( SendOrPostCallback callback, object? state ) => Pending.SetResult( () => callback( state ) );
    }
}
