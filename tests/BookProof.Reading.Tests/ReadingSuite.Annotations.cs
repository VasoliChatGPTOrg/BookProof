using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Reading.Tests;

internal sealed partial class ReadingSuite
{
    private static Task<ReadingAnnotation?> Annotate( AnnotationSession view, SourceBuffer source, AnnotationKind kind,
        Task<AnnotationNoteChoice?>? answer = null )
    {
        var start = OffsetOf( source.Draft, Passage );
        return view.AddAsync( kind, source, source.Draft, start, start + Passage.Length, _ => answer ?? throw new InvalidOperationException() );
    }

    private static TaskCompletionSource<AnnotationNoteChoice?> NotePrompt() => new( TaskCreationOptions.RunContinuationsAsynchronously );

    private async Task Annotations( IServiceScopeFactory factory )
    {
        // #648 and #438 (bff53c85). Closing a view retires its prompt even if an empty project is shared.
        await Test( "A note cannot reach another view or add an undo step after disposal",
            async () =>
        {
            var session = await Open();
            using var first = new SessionScope<EditingSession>( factory, session );
            var source = session.Open( Revision, End );
            var answer = NotePrompt();
            var pending = Annotate( first.Find<AnnotationSession>()!, source, AnnotationKind.Note, answer.Task );
            first.Dispose();
            using var second = new SessionScope<EditingSession>( factory, session );
            var version = session.ChangeVersion;
            answer.SetResult( new( "Obsolete", "green" ) );
            Check( await pending is null && session.Workspace.Annotations.IsEmpty );
            Check( session.ChangeVersion == version && !session.CanUndo );
            var mark = await Annotate( second.Find<AnnotationSession>()!, source, AnnotationKind.Highlight );
            Check( mark is { Kind: AnnotationKind.Highlight, Color: "yellow", Excerpt: Passage } && session.HistoryCount == 1 );
        } );

        // #648. A delayed dispatcher notification must not permit even a transient draft change at the same offsets.
        await CheckStaleNote( "A pending note cannot reuse an earlier draft after reverting the text",
            ( session, source ) =>
        {
            var draft = source.Draft;
            session.UpdateDraft( source, draft.Replace( Passage, "Elsewhere", StringComparison.Ordinal ) );
            session.UpdateDraft( source, draft );
            return Task.CompletedTask;
        } );

        // #648. Identity of the owning book matters even when no annotations or drafts exist yet.
        await CheckStaleNote( "Replacing an identical book retires a pending note before notification",
            async ( session, _ ) => session.SetBook( Revision, await Chapters() ) );

        // #438 and #648 (58d71cb6). An intervening edit retires the prompt even if Undo restores its original list.
        await WithSource( "Undo in a second view cannot revive a stale note editor",
            async ( session, source, view, scope ) =>
        {
            var mark = await Annotate( view, source, AnnotationKind.Highlight );
            var answer = NotePrompt();
            var pending = view.EditAsync( mark!, _ => answer.Task );
            using var peer = new SessionScope<EditingSession>( factory, session );
            Check( peer.Find<AnnotationSession>()!.Remove( mark! ) );
            scope.OnChanged();
            await session.UndoAsync();
            scope.OnChanged();
            Check( view.Owns( mark! ) );
            var version = session.ChangeVersion;
            answer.SetResult( new( "Reverted", "pink" ) );
            Check( await pending is null && session.ChangeVersion == version && session.CanRedo );
        } );

        // #438 (bff53c85). Changes are project-only undo transactions. A different chapter can keep an invalid draft.
        await WithSource( "An unrelated draft survives adding editing removing and undoing a note",
            async ( session, source, view, scope ) =>
        {
            var answer = NotePrompt();
            var pending = Annotate( view, source, AnnotationKind.Note, answer.Task );
            var other = session.Open( Revision, Start );
            session.UpdateDraft( other, "<html" );
            scope.OnChanged();
            answer.SetResult( new( " First note ", "green" ) );
            var added = await pending;
            Check( added is { Kind: AnnotationKind.Note, Note: "First note", Color: "green" } && session.HistoryCount == 1 );
            var edited = await view.EditAsync( added!, _ => Task.FromResult<AnnotationNoteChoice?>( new( "Revised", "pink" ) ) );
            Check( edited is { Note: "Revised", Color: "pink" } && session.HistoryCount == 2 );
            Check( !view.Remove( added! ) && view.Remove( edited! ) && session.HistoryCount == 3 );
            await session.UndoAsync();
            Check( view.Owns( edited! ) && other.Draft == "<html" && !source.Modified );
        } );

        return;

        Task CheckStaleNote( string name, Func<EditingSession, SourceBuffer, Task> change ) =>
            WithSource( name,
                async ( session, source, view, _ ) =>
        {
            var draft = source.Draft;
            var answer = NotePrompt();
            var pending = Annotate( view, source, AnnotationKind.Note, answer.Task );
            await change( session, source );
            var version = session.ChangeVersion;
            answer.SetResult( new( "Obsolete", "blue" ) );
            Check( await pending is null && session.Workspace.Annotations.IsEmpty && !session.CanUndo );
            Check( session.ChangeVersion == version && source.Draft == draft );
            if ( !ReferenceEquals( source, session.FindBuffer( Revision, End ) ) )
            {
                Check( await Annotate( view, source, AnnotationKind.Underline ) is null && !session.CanUndo );
            }
        } );

        Task WithSource( string name, Func<EditingSession, SourceBuffer, AnnotationSession, SessionScope<EditingSession>, Task> body ) =>
            Test( name,
                async () =>
        {
            var session = await Open();
            using var scope = new SessionScope<EditingSession>( factory, session );
            await body( session, session.Open( Revision, End ), scope.Find<AnnotationSession>()!, scope );
        } );
    }
}
