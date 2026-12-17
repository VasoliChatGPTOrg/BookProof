using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;
using Vipl.BookProof.TestFixtures;

namespace Vipl.BookProof.Reading.Tests;

internal sealed partial class ReadingSuite : BookFixtureSuite
{
    private const string Start = "first.xhtml";
    private const string End = "second.xhtml";
    private const string Passage = "Bookmark here";
    private const BookSide Revision = BookSide.Revision;

    private static Task<Book> Chapters() => ChapterBook( ( Start, "<p>Opening words</p>" ), ( End, $"<p>{Passage}</p>" ) );

    private static async Task<EditingSession> Open( BookSide side = Revision )
    {
        var session = new EditingSession();
        session.SetBook( side, await Chapters() );
        return session;
    }

    private static BookBookmark Mark( BookmarkSession view, SourceBuffer source )
    {
        var offset = OffsetOf( source.Draft, Passage );
        return view.Add( source, source.Draft, offset + Passage.Length, offset )!;
    }

    private static TaskCompletionSource<string?> Dialog() => new( TaskCreationOptions.RunContinuationsAsynchronously );

    internal async Task<int> RunAsync()
    {
        await using var host = ModuleComposition.Build( new ServiceCollection(), [ new ReadingModule() ] );
        var factory = host.GetRequiredService<IServiceScopeFactory>();
        await BookmarkChecks();
        await ReadingToolsWithoutEditor( factory );
        await ReadingSettings();

        // #437 and #655. Preserve CoreSuite.Bookmarks coverage of document offsets and the final percentage.
        await Test( "Reading progress follows the spine and reaches 100 percent only at the end",
            () =>
            {
                ( string Path, int Length )[] spine = [ ( "a.xhtml", 100 ), ( "b.xhtml", 300 ) ];
                Check( ReadingProgress.Fraction( spine, "a.xhtml", 0 ) == 0 && ReadingProgress.Fraction( spine, "b.xhtml", 100 ) == .5 && ReadingProgress.Fraction( spine, "b.xhtml", 900 ) == 1
                       && ReadingProgress.Fraction( spine, "style.css", 0 ) is null && ReadingProgress.Fraction( [], "a.xhtml", 0 ) is null,
                    "Progress is not measured in the documents of the reading order" );
                Check( ReadingProgress.Percent( .999 ) == 99 && ReadingProgress.Percent( 1 ) == 100 && ReadingProgress.Percent( 0 ) == 0, "Only the end of the book may read as one hundred percent" );
                Check( ReadingProgress.Fraction( spine, "b.xhtml", -1 ) == .25 );
                Check( ReadingProgress.Fraction( [ ( Start, 0 ) ], Start, 0 ) is null );
                return Task.CompletedTask;
            } );

        // #655 and #671. The standalone reader accepts only book chapters and releases stale previews.
        await Test( "Reading a chapter preserves the draft and invalidates the view when its source changes", async () =>
        {
            var session = await Open();
            var version = session.ChangeVersion;
            Check( ReadingChapter.Open( session, new( Revision, "missing.xhtml" ) ) is null );
            Check( session.Buffers.Count == 0 );
            using var chapter = ReadingChapter.Open( session, new( Revision, Start ) );
            Check( chapter is { IsCurrent: true, BlockCount: 1 } );
            var source = session.Buffers.Single();
            Check( !source.Modified && session.ChangeVersion == version );
            session.UpdateDraft( source, source.Draft.Replace( "Opening words", "Revised words", StringComparison.Ordinal ) );
            Check( !chapter!.IsCurrent );
            using var revised = ReadingChapter.Open( session, new( Revision, Start ) );
            Check( revised is { IsCurrent: true } && source.Modified );
            source.Discard();
            Check( !revised!.IsCurrent );
            using var restored = ReadingChapter.Open( session, new( Revision, Start ) );
            Check( restored is { IsCurrent: true } );
            session.RemoveBook( Revision );
            Check( !restored!.IsCurrent );
        } );

        // #648 (58d71cb6). A shared editing session can be viewed with or without a reading participant.
        await Test( "Reading is optional and does not require a layout or renderer",
            async () =>
        {
            await using var empty = ModuleComposition.Build( new ServiceCollection(), [] );
            var session = await Open();
            using var absent = new SessionScope<EditingSession>( empty.GetRequiredService<IServiceScopeFactory>(), session );
            using var present = new SessionScope<EditingSession>( factory, session );
            Check( absent.Find<BookmarkSession>() is null && present.Find<BookmarkSession>() is not null );
            Check( session.Buffers.Count == 0 );
        } );

        // #648 and #437 (8ee06a55). The project and its records survive opening another window.
        await Test( "Disposing one view retires its dialog and target while the other can still rename",
            async () =>
        {
            var session = await Open();
            using var first = new SessionScope<EditingSession>( factory, session );
            var old = first.Find<BookmarkSession>()!;
            var buffer = session.Open( Revision, End );
            var mark = Mark( old, buffer );
            var target = old.Locate( mark )!;
            Check( target.Place.State == BookmarkState.Exact && target.IsCurrent() );
            var answer = Dialog();
            var pending = old.RenameAsync( mark, _ => answer.Task );
            var version = session.ChangeVersion;
            first.Dispose();
            using var second = new SessionScope<EditingSession>( factory, session );
            var current = second.Find<BookmarkSession>()!;
            answer.SetResult( "Obsolete label" );
            Check( await pending is null && !target.IsCurrent() );
            Check( !old.Remove( mark ) && old.Add( buffer, buffer.Draft, 0, 0 ) is null );
            Check( session.ChangeVersion == version && ReferenceEquals( mark, session.Workspace.Bookmarks.Single() ) );
            var renamed = await current.RenameAsync( mark, _ => Task.FromResult<string?>( " Updated " ) );
            Check( renamed == mark with
            {
                Label = "Updated"
            } );
            Check( session.ChangeVersion == version + 1 && !session.CanUndo );
        } );

        // #648 (58d71cb6). A second view can replace the record with the very same values.
        await Test( "Renaming back in another window cannot revive a stale answer",
            async () =>
        {
            var session = await Open();
            using var first = new SessionScope<EditingSession>( factory, session );
            using var second = new SessionScope<EditingSession>( factory, session );
            var current = first.Find<BookmarkSession>()!;
            var other = second.Find<BookmarkSession>()!;
            var mark = Mark( current, session.Open( Revision, End ) );
            var answer = Dialog();
            var pending = current.RenameAsync( mark, _ => answer.Task );
            var changed = await other.RenameAsync( mark, _ => Task.FromResult<string?>( "Temporary" ) );
            var restored = await other.RenameAsync( changed!, _ => Task.FromResult<string?>( mark.Label ) );
            Check( restored == mark && !ReferenceEquals( restored, mark ) );
            var version = session.ChangeVersion;
            answer.SetResult( "Too late" );
            Check( await pending is null && current.Locate( mark ) is null && !current.Remove( mark ) );
            Check( session.ChangeVersion == version && ReferenceEquals( restored, session.Workspace.Bookmarks.Single() ) );
        } );

        // #648. The same file opened again in the same side is a different book.
        await CheckView( "Replacing a book retires a pending rename and its resolved range",
            async ( session, view, scope ) =>
        {
            var buffer = session.Open( Revision, End );
            var mark = Mark( view, buffer );
            var target = view.Locate( mark )!;
            var answer = Dialog();
            var pending = view.RenameAsync( mark, _ => answer.Task );
            session.SetBook( Revision, await Chapters() );
            scope.OnChanged();
            var version = session.ChangeVersion;
            answer.SetResult( "Wrong book" );
            Check( await pending is null && !target.IsCurrent() && session.ChangeVersion == version );
            Check( view.Add( buffer, buffer.Draft, 0, 0 ) is null );
            Check( view.Locate( mark )?.Place.State == BookmarkState.Exact );
        } );

        // #437 (8ee06a55). Reading a locked source can change project metadata without editing the text.
        await CheckView( "Cancellation and unchanged labels preserve identity on a read-only original",
            async ( session, view, _ ) =>
        {
            var buffer = session.Open( BookSide.Original, End );
            var version = session.ChangeVersion;
            var mark = Mark( view, buffer );
            Check( mark is { Side: BookSide.Original, Excerpt: Passage } && mark.Book == session.Project.Before!.Name );
            Check( await view.RenameAsync( mark, _ => Task.FromResult<string?>( null ) ) is null );
            Check( await view.RenameAsync( mark, _ => Task.FromResult<string?>( " " + mark.Label + " " ) ) is null );
            Check( session.ChangeVersion == version + 1 && ReferenceEquals( mark, session.Workspace.Bookmarks.Single() ) );
            Check( view.Remove( mark ) && !view.Remove( mark ) );
            Check( session.ChangeVersion == version + 2 && session is { HasDrafts: false, CanUndo: false } );
        },
            BookSide.Original );

        // #437 (8ee06a55). Previewing a relocated row does not move it until the user navigates.
        await CheckView( "Only unique movement updates an anchor and only once",
            ( session, view, _ ) =>
        {
            var buffer = session.Open( Revision, End );
            var mark = Mark( view, buffer );
            var source = buffer.Draft;
            session.UpdateDraft( buffer, source.Replace( Passage, "text " + Passage, StringComparison.Ordinal ) );
            var version = session.ChangeVersion;
            Check( view.Describe( mark ).State == BookmarkState.Moved && session.ChangeVersion == version );
            var target = view.Locate( mark )!;
            var moved = session.Workspace.Bookmarks.Single();
            Check( target.IsCurrent() && moved.Offset == mark.Offset + 5 && moved.Id == mark.Id );
            Check( view.Locate( moved )?.Place.State == BookmarkState.Exact && session.ChangeVersion == version + 1 );
            session.UpdateDraft( buffer, source.Replace( Passage, Passage + " " + Passage, StringComparison.Ordinal ) );
            var ambiguous = session.ChangeVersion;
            Check( view.Locate( moved )?.Place == new BookmarkPlace( BookmarkState.Ambiguous, mark.Offset, mark.Length ) );
            Check( session.ChangeVersion == ambiguous );
            session.UpdateDraft( buffer, source.Replace( Passage, "Gone", StringComparison.Ordinal ) );
            var missing = session.ChangeVersion;
            Check( view.Locate( moved )?.Place.State == BookmarkState.Missing && session.ChangeVersion == missing );
            Check( ReferenceEquals( moved, session.Workspace.Bookmarks.Single() ) );
            return Task.CompletedTask;
        } );

        // #648 and #437. One view can edit an earlier chapter while another is reading a later one.
        await CheckView( "Reading progress uses current chapter lengths without opening other drafts",
            ( session, view, scope ) =>
        {
            var first = session.Project.After!.Documents[ 0 ].OriginalHtml.Length;
            var last = session.Project.After.Documents[ 1 ].OriginalHtml.Length;
            Check( view.Progress( Revision, End, 0 ) == ( double ) first / ( first + last ) );
            Check( session.Buffers.Count == 0 && view.Progress( BookSide.Original, Start, 0 ) is null );
            var buffer = session.Open( Revision, Start );
            session.UpdateDraft( buffer, buffer.Draft + "     " );
            scope.OnChanged();
            Check( view.Progress( Revision, End, 0 ) == ( double ) buffer.Draft.Length / ( buffer.Draft.Length + last ) );
            Check( view.Progress( Revision, End, last ) == 1 && session.Buffers.Count == 1 );
            return Task.CompletedTask;
        } );
        await Annotations( factory );
        await Commands( factory );
        return Complete();

        Task CheckView( string name, Func<EditingSession, BookmarkSession, SessionScope<EditingSession>, Task> run, BookSide side = Revision )
            => Test( name,
                async () =>
        {
            var session = await Open( side );
            using var scope = new SessionScope<EditingSession>( factory, session );
            await run( session, scope.Find<BookmarkSession>()!, scope );
        } );
    }
}
