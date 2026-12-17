using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;
using Xunit;

namespace Vipl.BookProof.Reading.Tests;

public sealed partial class ReadingSuite
{
    private static Task<ReadingAnnotation?> Annotate( AnnotationSession view, SourceBuffer source, AnnotationKind kind, Task<AnnotationNoteChoice?>? answer = null )
    {
        var start = OffsetOf( source.Draft, Passage );
        return view.AddAsync( kind, source, source.Draft, start, start + Passage.Length, _ => answer ?? throw new InvalidOperationException() );
    }

    private static TaskCompletionSource<AnnotationNoteChoice?> NotePrompt() => new( TaskCreationOptions.RunContinuationsAsynchronously );
    // #648 and #438 (bff53c85). Closing a view retires its prompt even if an empty project is shared.
    [ Fact( DisplayName = "A note cannot reach another view or add an undo step after disposal" ) ]
    public async Task StaleNote()
    {
        await using var provider = ModuleComposition.Build( new ServiceCollection(), [ new ReadingModule() ] );
        var factory = provider.GetRequiredService<IServiceScopeFactory>();
        var session = await Open();
        using var first = new SessionScope<EditingSession>( factory, session );
        var source = session.Open( Revision, End );
        var answer = NotePrompt();
        var pending = Annotate( first.Find<AnnotationSession>()!, source, AnnotationKind.Note, answer.Task );
        first.Dispose();
        using var second = new SessionScope<EditingSession>( factory, session );
        var version = session.ChangeVersion;
        answer.SetResult( new( "Obsolete", "green" ) );
        Assert.True( await pending is null && session.Workspace.Annotations.IsEmpty );
        Assert.True( session.ChangeVersion == version && !session.CanUndo );
        var mark = await Annotate( second.Find<AnnotationSession>()!, source, AnnotationKind.Highlight );
        Assert.True( mark is { Kind: AnnotationKind.Highlight, Color: "yellow", Excerpt: Passage } && session.HistoryCount == 1 );
    }

    // #648. A delayed dispatcher notification must not permit even a transient draft change at the same offsets.
    [ Fact( DisplayName = "A pending note cannot reuse an earlier draft after reverting the text" ) ]
    public async Task RevertedDraft()
    {
        await using var provider = ModuleComposition.Build( new ServiceCollection(), [ new ReadingModule() ] );
        var factory = provider.GetRequiredService<IServiceScopeFactory>();
        await CheckStaleNote( factory,
            ( session, source ) =>
        {
            var draft = source.Draft;
            session.UpdateDraft( source, draft.Replace( Passage, "Elsewhere", StringComparison.Ordinal ) );
            session.UpdateDraft( source, draft );
            return Task.CompletedTask;
        } );
    }

    // #648. Identity of the owning book matters even when no annotations or drafts exist yet.
    [ Fact( DisplayName = "Replacing an identical book retires a pending note before notification" ) ]
    public async Task ReplacedBook()
    {
        await using var provider = ModuleComposition.Build( new ServiceCollection(), [ new ReadingModule() ] );
        var factory = provider.GetRequiredService<IServiceScopeFactory>();
        await CheckStaleNote( factory, async ( session, _ ) => session.SetBook( Revision, await Chapters() ) );
    }

    // #438 and #648 (58d71cb6). An intervening edit retires the prompt even if Undo restores its original list.
    [ Fact( DisplayName = "Undo in a second view cannot revive a stale note editor" ) ]
    public async Task StaleNoteEditor()
    {
        await using var provider = ModuleComposition.Build( new ServiceCollection(), [ new ReadingModule() ] );
        var factory = provider.GetRequiredService<IServiceScopeFactory>();
        await WithSource( factory,
            async ( session, source, view, scope ) =>
        {
            var mark = await Annotate( view, source, AnnotationKind.Highlight );
            var answer = NotePrompt();
            var pending = view.EditAsync( mark!, _ => answer.Task );
            using var peer = new SessionScope<EditingSession>( factory, session );
            Assert.True( peer.Find<AnnotationSession>()!.Remove( mark! ) );
            scope.OnChanged();
            await session.UndoAsync( ct: TestContext.Current.CancellationToken );
            scope.OnChanged();
            Assert.True( view.Owns( mark! ) );
            var version = session.ChangeVersion;
            answer.SetResult( new( "Reverted", "pink" ) );
            Assert.True( await pending is null && session.ChangeVersion == version && session.CanRedo );
        } );
    }

    // #438 (bff53c85). Changes are project-only undo transactions. A different chapter can keep an invalid draft.
    [ Fact( DisplayName = "An unrelated draft survives adding editing removing and undoing a note" ) ]
    public async Task OtherDraft()
    {
        await using var provider = ModuleComposition.Build( new ServiceCollection(), [ new ReadingModule() ] );
        var factory = provider.GetRequiredService<IServiceScopeFactory>();
        await WithSource( factory,
            async ( session, source, view, scope ) =>
        {
            var answer = NotePrompt();
            var pending = Annotate( view, source, AnnotationKind.Note, answer.Task );
            var other = session.Open( Revision, Start );
            session.UpdateDraft( other, "<html" );
            scope.OnChanged();
            answer.SetResult( new( " First note ", "green" ) );
            var added = await pending;
            Assert.True( added is { Kind: AnnotationKind.Note, Note: "First note", Color: "green" } && session.HistoryCount == 1 );
            var edited = await view.EditAsync( added!, _ => Task.FromResult<AnnotationNoteChoice?>( new( "Revised", "pink" ) ) );
            Assert.True( edited is { Note: "Revised", Color: "pink" } && session.HistoryCount == 2 );
            Assert.True( !view.Remove( added! ) && view.Remove( edited! ) && session.HistoryCount == 3 );
            await session.UndoAsync( ct: TestContext.Current.CancellationToken );
            Assert.True( view.Owns( edited! ) && other.Draft == "<html" && !source.Modified );
        } );
    }

    private static async Task CheckStaleNote( IServiceScopeFactory factory, Func<EditingSession, SourceBuffer, Task> change )
    {
        await WithSource( factory,
            async ( session, source, view, _ ) =>
        {
            var draft = source.Draft;
            var answer = NotePrompt();
            var pending = Annotate( view, source, AnnotationKind.Note, answer.Task );
            await change( session, source );
            var version = session.ChangeVersion;
            answer.SetResult( new( "Obsolete", "blue" ) );
            Assert.True( await pending is null && session.Workspace.Annotations.IsEmpty && !session.CanUndo );
            Assert.True( session.ChangeVersion == version && source.Draft == draft );
            if ( !ReferenceEquals( source, session.FindBuffer( Revision, End ) ) )
            {
                Assert.True( await Annotate( view, source, AnnotationKind.Underline ) is null && !session.CanUndo );
            }
        } );
    }

    private static async Task WithSource( IServiceScopeFactory factory, Func<EditingSession, SourceBuffer, AnnotationSession, SessionScope<EditingSession>, Task> body )
    {
        var session = await Open();
        using var scope = new SessionScope<EditingSession>( factory, session );
        await body( session, session.Open( Revision, End ), scope.Find<AnnotationSession>()!, scope );
    }
}
