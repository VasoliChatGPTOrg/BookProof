using Vipl.BookProof.Core;
using Vipl.BookProof.DocumentNavigation;

namespace Vipl.BookProof.DocumentSurfaces.Tests;

internal sealed partial class DocumentSurfacesSuite
{
    // #656 and TD-67. Semantic caret moves select a position, scroll-only follow leaves that selection and the live draft intact.
    private Task SynchronizedPositions() => Test( "Following a scroll preserves the peer caret, buffer and active side",
        async () =>
        {
            var session = new EditingSession();
            session.SetBook( Side, await ChapterBook( ( First.Path, "<p>A</p>" ), ( Second.Path, "<p>B</p>" ) ) );
            var state = session.Workspace;
            state.ActiveSide = BookSide.Original;
            state.ActiveResources[ Side ] = First.Path;
            state.ViewFor( Side, First.Path ).Editor = EditorView.Code;
            var buffer = session.Open( Side, Second.Path );
            state.ViewFor( Side, Second.Path ).Editor = null;
            var host = new FollowerHost( session );
            var sync = new SynchronizedBooks( host, new(), new(), host.Following, host.Restoring );
            var caret = Second with
            {
                SourceOffset = 12
            };
            List<string> messages = [];
            Check( sync.Apply( [ new NavigationTarget( caret, false ) ], .25, false, messages, CancellationToken.None ).Count == 0 );
            var view = state.ViewFor( Side, Second.Path );
            Check( messages.Count == 0 && state.ActiveSide == BookSide.Original && state.ActiveResources[ Side ] == Second.Path );
            Check( view.Editor == EditorView.Code && view.Position == caret && view.SelectionStart == 12 && view.SelectionEnd == 12 );
            var reading = Second with
            {
                SourceOffset = 20
            };
            Check( sync.Apply( [ new NavigationTarget( reading, false ) ], .75, true, messages, CancellationToken.None ).Count == 0 );
            Check( view.Position == caret && view.SelectionStart == 12 && host.Reading == new ReadingPosition( reading, .75 ) );
            Check( ReferenceEquals( buffer, session.Open( Side, Second.Path ) ) );
            Check( host.Layouts == 2 && !host.Following.Suppressed && !host.Restoring.Suppressed );
            Check( sync.Unavailable( Third ) is { Length: > 0 } );
        } );

    private sealed class FollowerHost( EditingSession session ) : ISynchronizedBookHost
    {
        public EditingSession Session => session;
        public bool PdfFocused => false;
        internal SuppressionScope Following { get; } = new();
        internal SuppressionScope Restoring { get; } = new();
        internal int Layouts { get; private set; }
        internal ReadingPosition? Reading { get; private set; }

        public void UpdateLayout()
        {
            if ( Following.Suppressed && Restoring.Suppressed )
            {
                Layouts ++;
            }
        }

        public void UpdateTabs() => throw new InvalidOperationException();

        public void Rebuild( BookSide side ) { }

        public void StoreReading( ReadingPosition reading ) => Reading = reading;

        public int SourceOffset( SourceBuffer buffer, DocumentLocation location ) => throw new InvalidOperationException();
    }
}
