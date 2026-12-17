using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;
using Vipl.BookProof.TestFixtures;
using Xunit;

namespace Vipl.BookProof.Reading.Tests;

public sealed partial class ReadingSuite : BookFixtureSuite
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
    // #437 and #655. Preserve CoreSuite.Bookmarks coverage of document offsets and the final percentage.
    [ Fact( DisplayName = "Reading progress follows the spine and reaches 100 percent only at the end" ) ]
    public void SpineProgress()
    {
        ( string Path, int Length )[] spine = [ ( "a.xhtml", 100 ), ( "b.xhtml", 300 ) ];
        Assert.True( ReadingProgress.Fraction( spine, "a.xhtml", 0 ) == 0
            && ReadingProgress.Fraction( spine, "b.xhtml", 100 ) == .5
            && ReadingProgress.Fraction( spine, "b.xhtml", 900 ) == 1
            && ReadingProgress.Fraction( spine, "style.css", 0 ) is null
            && ReadingProgress.Fraction( [], "a.xhtml", 0 ) is null,
            "Progress is not measured in the documents of the reading order" );
        Assert.True( ReadingProgress.Percent( .999 ) == 99
            && ReadingProgress.Percent( 1 ) == 100
            && ReadingProgress.Percent( 0 ) == 0, "Only the end of the book may read as one hundred percent" );
        Assert.True( ReadingProgress.Fraction( spine, "b.xhtml", - 1 ) == .25 );
        Assert.True( ReadingProgress.Fraction( [ ( Start, 0 ) ], Start, 0 ) is null );
    }

    // #655 and #671. The standalone reader accepts only book chapters and releases stale previews.
    [ Fact( DisplayName = "Reading a chapter preserves the draft and invalidates the view when its source changes" ) ]
    public async Task ChapterView()
    {
        var session = await Open();
        var version = session.ChangeVersion;
        Assert.True( ReadingChapter.Open( session, new( Revision, "missing.xhtml" ) ) is null );
        Assert.True( session.Buffers.Count == 0 );
        using var chapter = ReadingChapter.Open( session, new( Revision, Start ) );
        Assert.True( chapter is { IsCurrent: true, BlockCount: 1 } );
        var source = session.Buffers.Single();
        Assert.True( !source.Modified && session.ChangeVersion == version );
        session.UpdateDraft( source, source.Draft.Replace( "Opening words", "Revised words", StringComparison.Ordinal ) );
        Assert.True( !chapter!.IsCurrent );
        using var revised = ReadingChapter.Open( session, new( Revision, Start ) );
        Assert.True( revised is { IsCurrent: true } && source.Modified );
        source.Discard();
        Assert.True( !revised!.IsCurrent );
        using var restored = ReadingChapter.Open( session, new( Revision, Start ) );
        Assert.True( restored is { IsCurrent: true } );
        session.RemoveBook( Revision );
        Assert.True( !restored!.IsCurrent );
    }

    // #648 (58d71cb6). A shared editing session can be viewed with or without a reading participant.
    [ Fact( DisplayName = "Reading is optional and does not require a layout or renderer" ) ]
    public async Task OptionalReading()
    {
        await using var host = ModuleComposition.Build( new ServiceCollection(), [ new ReadingModule() ] );
        var factory = host.GetRequiredService<IServiceScopeFactory>();
        await using var empty = ModuleComposition.Build( new ServiceCollection(), [] );
        var session = await Open();
        using var absent = new SessionScope<EditingSession>( empty.GetRequiredService<IServiceScopeFactory>(), session );
        using var present = new SessionScope<EditingSession>( factory, session );
        Assert.True( absent.Find<BookmarkSession>() is null && present.Find<BookmarkSession>() is not null );
        Assert.True( session.Buffers.Count == 0 );
    }

    // #648 and #437 (8ee06a55). The project and its records survive opening another window.
    [ Fact( DisplayName = "Disposing one view retires its dialog and target while the other can still rename" ) ]
    public async Task ViewDisposal()
    {
        await using var host = ModuleComposition.Build( new ServiceCollection(), [ new ReadingModule() ] );
        var factory = host.GetRequiredService<IServiceScopeFactory>();
        var session = await Open();
        using var first = new SessionScope<EditingSession>( factory, session );
        var old = first.Find<BookmarkSession>()!;
        var buffer = session.Open( Revision, End );
        var mark = Mark( old, buffer );
        var target = old.Locate( mark )!;
        Assert.True( target.Place.State == BookmarkState.Exact && target.IsCurrent() );
        var answer = Dialog();
        var pending = old.RenameAsync( mark, _ => answer.Task );
        var version = session.ChangeVersion;
        first.Dispose();
        using var second = new SessionScope<EditingSession>( factory, session );
        var current = second.Find<BookmarkSession>()!;
        answer.SetResult( "Obsolete label" );
        Assert.True( await pending is null && !target.IsCurrent() );
        Assert.True( !old.Remove( mark ) && old.Add( buffer, buffer.Draft, 0, 0 ) is null );
        Assert.True( session.ChangeVersion == version && ReferenceEquals( mark, session.Workspace.Bookmarks.Single() ) );
        var renamed = await current.RenameAsync( mark, _ => Task.FromResult<string?>( " Updated " ) );
        Assert.True( renamed == mark with
        {
            Label = "Updated"
        } );
        Assert.True( session.ChangeVersion == version + 1 && !session.CanUndo );
    }

    // #648 (58d71cb6). A second view can replace the record with the very same values.
    [ Fact( DisplayName = "Renaming back in another window cannot revive a stale answer" ) ]
    public async Task StaleRename()
    {
        await using var host = ModuleComposition.Build( new ServiceCollection(), [ new ReadingModule() ] );
        var factory = host.GetRequiredService<IServiceScopeFactory>();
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
        Assert.True( restored == mark && !ReferenceEquals( restored, mark ) );
        var version = session.ChangeVersion;
        answer.SetResult( "Too late" );
        Assert.True( await pending is null && current.Locate( mark ) is null && !current.Remove( mark ) );
        Assert.True( session.ChangeVersion == version && ReferenceEquals( restored, session.Workspace.Bookmarks.Single() ) );
    }

    // #648. The same file opened again in the same side is a different book.
    [ Fact( DisplayName = "Replacing a book retires a pending rename and its resolved range" ) ]
    public async Task BookReplacement()
    {
        await using var host = ModuleComposition.Build( new ServiceCollection(), [ new ReadingModule() ] );
        var factory = host.GetRequiredService<IServiceScopeFactory>();
        await CheckView( factory,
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
            Assert.True( await pending is null && !target.IsCurrent() && session.ChangeVersion == version );
            Assert.True( view.Add( buffer, buffer.Draft, 0, 0 ) is null );
            Assert.True( view.Locate( mark )?.Place.State == BookmarkState.Exact );
        } );
    }

    // #437 (8ee06a55). Reading a locked source can change project metadata without editing the text.
    [ Fact( DisplayName = "Cancellation and unchanged labels preserve identity on a read-only original" ) ]
    public async Task CancelRename()
    {
        await using var host = ModuleComposition.Build( new ServiceCollection(), [ new ReadingModule() ] );
        var factory = host.GetRequiredService<IServiceScopeFactory>();
        await CheckView( factory,
            async ( session, view, _ ) =>
        {
            var buffer = session.Open( BookSide.Original, End );
            var version = session.ChangeVersion;
            var mark = Mark( view, buffer );
            Assert.True( mark is { Side: BookSide.Original, Excerpt: Passage } && mark.Book == session.Project.Before!.Name );
            Assert.True( await view.RenameAsync( mark, _ => Task.FromResult<string?>( null ) ) is null );
            Assert.True( await view.RenameAsync( mark, _ => Task.FromResult<string?>( " " + mark.Label + " " ) ) is null );
            Assert.True( session.ChangeVersion == version + 1 && ReferenceEquals( mark, session.Workspace.Bookmarks.Single() ) );
            Assert.True( view.Remove( mark ) && !view.Remove( mark ) );
            Assert.True( session.ChangeVersion == version + 2 && session is { HasDrafts: false, CanUndo: false } );
        },
            BookSide.Original );
    }

    // #437 (8ee06a55). Previewing a relocated row does not move it until the user navigates.
    [ Fact( DisplayName = "Only unique movement updates an anchor and only once" ) ]
    public async Task UniqueMovement()
    {
        await using var host = ModuleComposition.Build( new ServiceCollection(), [ new ReadingModule() ] );
        var factory = host.GetRequiredService<IServiceScopeFactory>();
        await CheckView( factory,
            ( session, view, _ ) =>
        {
            var buffer = session.Open( Revision, End );
            var mark = Mark( view, buffer );
            var source = buffer.Draft;
            session.UpdateDraft( buffer, source.Replace( Passage, "text " + Passage, StringComparison.Ordinal ) );
            var version = session.ChangeVersion;
            Assert.True( view.Describe( mark ).State == BookmarkState.Moved && session.ChangeVersion == version );
            var target = view.Locate( mark )!;
            var moved = session.Workspace.Bookmarks.Single();
            Assert.True( target.IsCurrent() && moved.Offset == mark.Offset + 5 && moved.Id == mark.Id );
            Assert.True( view.Locate( moved )?.Place.State == BookmarkState.Exact && session.ChangeVersion == version + 1 );
            session.UpdateDraft( buffer, source.Replace( Passage, Passage + " " + Passage, StringComparison.Ordinal ) );
            var ambiguous = session.ChangeVersion;
            Assert.True( view.Locate( moved )?.Place == new BookmarkPlace( BookmarkState.Ambiguous, mark.Offset, mark.Length ) );
            Assert.True( session.ChangeVersion == ambiguous );
            session.UpdateDraft( buffer, source.Replace( Passage, "Gone", StringComparison.Ordinal ) );
            var missing = session.ChangeVersion;
            Assert.True( view.Locate( moved )?.Place.State == BookmarkState.Missing && session.ChangeVersion == missing );
            Assert.True( ReferenceEquals( moved, session.Workspace.Bookmarks.Single() ) );
            return Task.CompletedTask;
        } );
    }

    // #648 and #437. One view can edit an earlier chapter while another is reading a later one.
    [ Fact( DisplayName = "Reading progress uses current chapter lengths without opening other drafts" ) ]
    public async Task CurrentChapterLengths()
    {
        await using var host = ModuleComposition.Build( new ServiceCollection(), [ new ReadingModule() ] );
        var factory = host.GetRequiredService<IServiceScopeFactory>();
        await CheckView( factory,
            ( session, view, scope ) =>
        {
            var first = session.Project.After!.Documents[ 0 ].OriginalHtml.Length;
            var last = session.Project.After.Documents[ 1 ].OriginalHtml.Length;
            Assert.True( view.Progress( Revision, End, 0 ) == ( double ) first / ( first + last ) );
            Assert.True( session.Buffers.Count == 0 && view.Progress( BookSide.Original, Start, 0 ) is null );
            var buffer = session.Open( Revision, Start );
            session.UpdateDraft( buffer, buffer.Draft + "     " );
            scope.OnChanged();
            Assert.True( view.Progress( Revision, End, 0 ) == ( double ) buffer.Draft.Length / ( buffer.Draft.Length + last ) );
            Assert.True( view.Progress( Revision, End, last ) == 1 && session.Buffers.Count == 1 );
            return Task.CompletedTask;
        } );
    }

    private static async Task CheckView( IServiceScopeFactory factory, Func<EditingSession, BookmarkSession, SessionScope<EditingSession>, Task> run, BookSide side = Revision )
    {
        var session = await Open( side );
        using var scope = new SessionScope<EditingSession>( factory, session );
        await run( session, scope.Find<BookmarkSession>()!, scope );
    }
}
