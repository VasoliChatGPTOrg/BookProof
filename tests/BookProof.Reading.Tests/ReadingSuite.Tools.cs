using Avalonia.Controls;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;
using Xunit;

namespace Vipl.BookProof.Reading.Tests;

public sealed partial class ReadingSuite
{
    // #655, #437 and #438. The reading module can act on a reverse selection in a read-only book with no editor installed.
    [ Fact( DisplayName = "A read-only reader bookmarks and highlights the same range without changing the original" ) ]
    public async Task ReadingToolsWithoutEditor()
    {
        var session = await Open( BookSide.Original );
        using var scope = new SessionScope<EditingSession>( Factory, session );
        var buffer = session.Open( BookSide.Original, End );
        var text = buffer.Draft;
        var start = OffsetOf( text, Passage );
        var host = new ReaderHost( session, scope, new( buffer, text, start + Passage.Length, start ) );
        var tools = new ReadingTools( host );
        var router = ReadingRouter();
        tools.RegisterCommands( router, key => key );
        var active = new DocumentLocation( buffer.Side, buffer.Path )
        {
            SourceOffset = start
        };
        session.Workspace.ViewFor( buffer.Side, buffer.Path ).Selection = new( active with
        {
            SourceOffset = start + Passage.Length
        }, active );
        Assert.True( await router.ExecuteAsync( BookmarkCommands.Add ) is null );
        Assert.True( await router.ExecuteAsync( AnnotationCommands.Highlight ) is null );
        Assert.True( router.HasHandler( AnnotationDisplayCommands.Show ) );
        var bookmark = session.Workspace.Bookmarks.Single();
        var mark = session.Workspace.Annotations.Single();
        Assert.True( bookmark.Side == BookSide.Original && bookmark.Offset == start && bookmark.Excerpt == Passage );
        Assert.True( mark.Side == bookmark.Side && mark.Offset == bookmark.Offset && mark.Length == bookmark.Length && mark.Excerpt == Passage );
        Assert.True( buffer.ReadOnly );
        Assert.False( buffer.Modified );
        Assert.Equal( text, buffer.Draft );
        Assert.Equal( 1, host.Redraws );
    }

    // #414 and #437 ("progress based on actual document"). A reader turns pages without a caret, so a bookmark and the progress take the page on the screen. Marked text counts while the reader sees it.
    [ Fact( DisplayName = "A bookmark keeps the page on the screen unless marked text is in sight, and the last page is the whole of the book" ) ]
    public async Task BookmarksThePage()
    {
        var session = await Open();
        using var scope = new SessionScope<EditingSession>( Factory, session );
        var active = session.Open( Revision, Start );
        var shown = session.Open( Revision, End );
        const string word = "Opening";
        var start = OffsetOf( active.Draft, word );
        session.Workspace.ViewFor( Revision, Start ).Selection = new( new( Revision, Start ), new( Revision, Start ) );
        var place = OffsetOf( shown.Draft, Passage );
        ReaderHost host = new( session, scope, new( active, active.Draft, start, start + word.Length ) )
        {
            Place = ( shown, place ),
            Marked = false
        };
        ReadingTools tools = new( host );
        var router = ReadingRouter();
        tools.RegisterCommands( router, key => key );
        Assert.True( await router.ExecuteAsync( BookmarkCommands.Add ) is null );
        Assert.True( session.Workspace.Bookmarks is [ { Path: End, Length: 0 } page ] && page.Offset == place && page.Excerpt.StartsWith( Passage, StringComparison.Ordinal ) );
        var fraction = ( double ) ( active.Draft.Length + place ) / ( active.Draft.Length + shown.Draft.Length );
        Assert.Equal( ( ReadingProgress.Percent( fraction ), End ), tools.Progress() );
        host.ShowsEnd = true;
        Assert.Equal( ( 100, End ), tools.Progress() );

        host.Marked = true;
        Assert.True( await router.ExecuteAsync( BookmarkCommands.Add ) is null );
        Assert.True( session.Workspace.Bookmarks is [ _, { Path: Start, Excerpt: word } ] );

        // Without a text on the screen there is nothing to bookmark or to measure.
        host.Marked = false;
        host.Place = null;
        Assert.True( await router.ExecuteAsync( BookmarkCommands.Add ) is null );
        Assert.True( session.Workspace.Bookmarks.Count == 2 && tools.Progress() is null );
    }

    private class ReaderHost( EditingSession session, SessionScope<EditingSession> scope, ReadingSelection selection ) : IReadingToolsHost
    {
        public EditingSession Session => session;

        public SessionScope<EditingSession> Scope => scope;

        public SourceBuffer ActiveBuffer => selection.Buffer;

        public bool Closed => false;

        public bool UsesCode => false;

        public virtual INameScope Names => throw new InvalidOperationException();

        public int Redraws { get; private set; }

        public ( SourceBuffer Buffer, int Offset )? Place { get; set; }

        public bool ShowsEnd { get; set; }

        public bool Marked { get; set; } = true;

        public ReadingSelection Peek() => selection;

        public bool Shows( ReadingSelection marked ) => Marked && marked == selection;

        public bool HasEditor( SourceBuffer buffer ) => false;

        public Task RefreshAnnotationsAsync() => Task.CompletedTask;

        public void RedrawAnnotations() => Redraws ++;

        public virtual void ShowStatus( string message ) => Assert.False( string.IsNullOrWhiteSpace( message ) );

        public void UpdateContentCommands()
        {
            // This reader has no command controls.
        }

        public virtual Button Command( string id, string caption, string icon ) => throw new InvalidOperationException();

        public void StartCommand( string id ) => throw new InvalidOperationException();

        public Task<string?> RenameAsync( BookBookmark bookmark ) => throw new InvalidOperationException();

        public Task<AnnotationNoteChoice?> PromptForNoteAsync( ReadingAnnotation annotation ) => throw new InvalidOperationException();

        public virtual Task<bool> RevealSourceRangeAsync( DocumentLocation location, int length, Func<bool> current ) => throw new InvalidOperationException();

        public void UpdateAnnotationToggles() => throw new InvalidOperationException();

        public virtual Control InkTools() => throw new InvalidOperationException();
    }
}
