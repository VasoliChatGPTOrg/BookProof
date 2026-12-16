using Avalonia.Controls;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Reading.Tests;

internal sealed partial class ReadingSuite
{
    // #655, #437 and #438. The reading module can act on a reverse selection in a read-only book with no editor installed.
    private Task ReadingToolsWithoutEditor( IServiceScopeFactory factory ) =>
        Test( "A read-only reader bookmarks and highlights the same range without changing the original",
            async () =>
        {
            var session = await Open( BookSide.Original );
            using var scope = new SessionScope<EditingSession>( factory, session );
            var buffer = session.Open( BookSide.Original, End );
            var text = buffer.Draft;
            var start = OffsetOf( text, Passage );
            var host = new ReaderHost( session, scope, new( buffer, text, start + Passage.Length, start ) );
            var tools = new ReadingTools( host );
            tools.AddBookmark();
            await tools.AnnotateAsync( AnnotationKind.Highlight );

            var bookmark = session.Workspace.Bookmarks.Single();
            var mark = session.Workspace.Annotations.Single();
            Check( bookmark.Side == BookSide.Original && bookmark.Offset == start && bookmark.Excerpt == Passage );
            Check( mark.Side == bookmark.Side && mark.Offset == bookmark.Offset && mark.Length == bookmark.Length && mark.Excerpt == Passage );
            Check( buffer.ReadOnly && !buffer.Modified && buffer.Draft == text && host.Redraws == 1 );
        } );

    private sealed class ReaderHost( EditingSession session, SessionScope<EditingSession> scope, ReadingSelection selection ) : IReadingToolsHost
    {
        public EditingSession Session => session;
        public SessionScope<EditingSession> Scope => scope;
        public SourceBuffer ActiveBuffer => selection.Buffer;
        public bool Closed => false;
        public bool UsesCode => false;
        public INameScope Names => throw new InvalidOperationException();
        public int Redraws { get; private set; }

        public ReadingSelection Peek() => selection;
        public bool HasEditor( SourceBuffer buffer ) => false;
        public Task RefreshAnnotationsAsync() => Task.CompletedTask;
        public void RedrawAnnotations() => Redraws ++;
        public void ShowStatus( string message ) => Check( !string.IsNullOrWhiteSpace( message ) );

        public void UpdateContentCommands()
        {
            // This reader has no command controls.
        }

        public Button Command( string id, string caption, string icon ) => throw new InvalidOperationException();
        public void StartCommand( string id ) => throw new InvalidOperationException();
        public Task<string?> RenameAsync( BookBookmark bookmark ) => throw new InvalidOperationException();
        public Task<AnnotationNoteChoice?> PromptForNoteAsync( ReadingAnnotation annotation ) => throw new InvalidOperationException();
        public Task<bool> RevealSourceRangeAsync( DocumentLocation location, int length, Func<bool> current ) => throw new InvalidOperationException();
        public void UpdateAnnotationToggles() => throw new InvalidOperationException();
        public Control InkTools() => throw new InvalidOperationException();
    }
}
