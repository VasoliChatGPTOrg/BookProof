using Vipl.BookProof.Core.Localization;
using Xunit;

namespace Vipl.BookProof.Tests;

public sealed partial class CoreSuite
{
    // Issue #159 (FIND-06): replacement preserves structure and produces clear errors; this protects the
    // tokenization it relies on, which keeps supplementary scalars and never normalizes isolated surrogate halves.
    [ Fact( DisplayName = "Projection tokenization retains supplementary scalars and never normalizes isolated surrogate halves" ) ]
    public async Task ProjectionTokens()
    {
        const string raw = "Čaj 😀 𐐀 e\u0301";
        var tokens = TextProjection.Tokenize( raw, new(), cancellationToken: TestContext.Current.CancellationToken );
        Assert.True( tokens is [ _, { Value: "😀" }, { Value: "𐐀" }, { Key: "é" } ] );
        Assert.True( tokens.All( token => raw.Substring( token.Start, token.Length ) == token.Value ) && tokens[ 1 ].Length == 2 && tokens[ 2 ].Length == 2 );
        var malformed = TextProjection.Tokenize( "bad\uD83D", new(), cancellationToken: TestContext.Current.CancellationToken );
        Assert.True( malformed.Last().Value == "\uD83D" && malformed.Last().Key == "\uD83D" );
        Assert.Single( Compare( await Html( "<p>Čaj 😀</p>" ), await Html( "<p>Čaj 😃</p>" ) ).Changes );
    }

    // Introduced by b6e06da8 "Share document draft undo history between Code Design and Split" (no issue cited): shared
    // draft history restores valid previews through invalid edits and clears Redo only on a new branch.
    [ Fact( DisplayName = "Shared draft history restores valid previews through invalid edits and clears redo only on a new branch" ) ]
    public async Task SharedDraftHistory()
    {
        var book = await LoadSourceSample( "revision.epub", TestContext.Current.CancellationToken );
        var original = await LoadSourceSample( "original.html", TestContext.Current.CancellationToken );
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
        Assert.True( session.UndoDraft( buffer ) && buffer is { Draft: "<html", Error: not null } && buffer.ValidPreview == a && buffer.Revision > revision );
        Assert.True( session.UndoDraft( buffer ) && buffer.Draft == a && buffer.Error is null && buffer.ValidPreview == a );
        Assert.True( session.UndoDraft( buffer )
            && buffer.Draft == baseline
            && buffer is { Modified: false, CanUndo: false, CanRedo: true }
            && other.Draft == "<html" );
        Assert.True( session.RedoDraft( buffer ) && buffer.Draft == a );
        session.UpdateDraft( buffer, a );
        Assert.True( buffer.CanRedo );
        session.UpdateDraft( buffer, b );
        Assert.False( buffer.CanRedo );
        Assert.True( session.UndoDraft( buffer ) && buffer.Draft == a );
        buffer.Discard();
        Assert.True( buffer.Draft == baseline && buffer is { CanUndo: false, CanRedo: false } );
        Assert.False( session.UndoDraft( buffer ) );
        var readOnly = session.Open( BookSide.Original, original.Documents[ 0 ].Path );
        try
        {
            session.UndoDraft( readOnly );
            throw new CheckFailedException( "Original draft history was writable" );
        }
        catch ( InvalidOperationException )
        {
        }

        Assert.True( readOnly is { CanUndo: false, CanRedo: false } );
        var foreign = new EditingSession();
        try
        {
            foreign.UndoDraft( buffer );
            throw new CheckFailedException( "Foreign buffer accepted" );
        }
        catch ( InvalidOperationException )
        {
        }
    }

    // Issue #160 (MODE-08): Code, Design and Split share one document session and one dirty/Undo model; this protects
    // Apply as a boundary of the draft history that keeps only the text typed while the drafts were applied.
    [ Fact( DisplayName = "Draft history forms a commit boundary and retains only unapplied concurrent text after Apply" ) ]
    public async Task DraftHistoryScope()
    {
        var ( _, session, buffer ) = await RevisionDocumentSession();
        var baseline = buffer.Draft;
        session.UpdateDraft( buffer, baseline.Replace( "OCR error", "Committed edit" ) );
        await session.ApplyDraftsAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( buffer is { CanUndo: false, CanRedo: false, Modified: false } && session.CanUndo );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( buffer.Draft == baseline && !buffer.CanUndo );
        await session.RedoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( buffer.Draft.Contains( "Committed edit" ) && !buffer.CanUndo );
        session.UpdateDraft( buffer, buffer.Draft.Replace( "Committed edit", "Staged edit" ) );
        var staged = buffer.Draft;
        var ( pending, resume ) = await StartWithDeferredContinuation( () => session.ApplyDraftsAsync( ct: TestContext.Current.CancellationToken ) );
        session.UpdateDraft( buffer, staged.Replace( "Staged edit", "Later typing" ) );
        resume();
        await pending;
        Assert.True( buffer.Baseline == staged && buffer.Draft.Contains( "Later typing" ) && buffer is { Modified: true, CanUndo: true } );
        Assert.True( session.UndoDraft( buffer ) && buffer.Draft == staged && !buffer.Modified );
        Assert.True( buffer is { CanUndo: false, CanRedo: true } );
        Assert.True( session.RedoDraft( buffer ) && buffer.Draft.Contains( "Later typing" ) );
    }

    // Introduced by 40987858 "Reject stale book transactions and stage drafts off the UI thread" (no issue cited):
    // applying drafts to a book that changed after staging is refused and keeps both the draft and the newer resource.
    [ Fact( DisplayName = "Apply rejects a stale staged book and retains both the draft and the newer resource" ) ]
    public async Task InvalidApply()
    {
        var book = await LoadSourceSample( "revision.epub", TestContext.Current.CancellationToken );
        var session = new EditingSession( new ReviewProject
        {
            After = book
        } );
        var buffer = session.Open( BookSide.Revision, "book.xhtml" );
        var draft = buffer.Draft.Replace( "OCR error", "Pending edit" );
        session.UpdateDraft( buffer, draft );
        var ( apply, resume ) = await StartWithDeferredContinuation( () => session.ApplyDraftsAsync( ct: TestContext.Current.CancellationToken ) );
        book.Resources[ "updated.txt" ] = [ 1, 2, 3 ];
        resume();
        try
        {
            await apply;
            throw new CheckFailedException( "Apply replaced the newer committed book." );
        }
        catch ( InvalidOperationException error )
        {
            Assert.True( error.Message == ErrorText.TheRevisionChangedWhileApplyingDraftsRetryWithThe );
        }

        Assert.True( ReferenceEquals( session.Project.After, book ) && book.Resources.ContainsKey( "updated.txt" ) );
        Assert.True( buffer.Draft == draft && buffer.Modified && !session.CanUndo );
        await session.ApplyDraftsAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( session.Project.After!.Resources.ContainsKey( "updated.txt" ) && !buffer.Modified && session.CanUndo );
    }

    // Issue #160 (MODE-08): each source buffer owns a bounded minimal-patch draft history shared by Code, Design and
    // Split; this protects the bound on retained edits, kept without whole document snapshots.
    [ Fact( DisplayName = "Shared draft history bounds retained edits without retaining whole valid document snapshots" ) ]
    public async Task SharedHistoryIsolation()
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

        Assert.True( count == 256 && buffer is { CanUndo: false, CanRedo: true, Modified: true } );
        while ( session.RedoDraft( buffer ) )
        {
        }

        Assert.True( buffer.Draft == baseline + "<!-- 299 -->" );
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
