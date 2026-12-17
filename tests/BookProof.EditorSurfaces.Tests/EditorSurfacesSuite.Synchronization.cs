using Vipl.BookProof.Core;
using Vipl.BookProof.DocumentNavigation;

namespace Vipl.BookProof.EditorSurfaces.Tests;

internal sealed partial class EditorSurfacesSuite
{
    // #656 and TD-67. Semantic caret moves select a position, scroll-only follow leaves that selection and the live draft intact.
    private Task SynchronizedPositions() => Test( "Following a scroll preserves the peer caret, buffer and active side",
        async () =>
        {
            DocumentLocation peer = new( Side, "second.xhtml" );
            var session = RevisionSession( await ChapterBook( ( First.Path, "<p>A</p>" ), ( peer.Path, "<p>B</p>" ) ) );
            var state = session.Workspace;
            state.ActiveSide = BookSide.Original;
            state.ActiveResources[ Side ] = First.Path;
            state.ViewFor( Side, First.Path ).Editor = EditorView.Code;
            var buffer = session.Open( Side, peer.Path );
            state.ViewFor( Side, peer.Path ).Editor = null;
            var host = new FollowerHost( session );
            var sync = new SynchronizedBooks( host, new(), new(), host.Following, host.Restoring );
            var caret = peer with
            {
                SourceOffset = 12
            };
            List<string> messages = [];
            Check( sync.Apply( [ new NavigationTarget( caret, false ) ], .25, false, messages, CancellationToken.None ).Count == 0 );
            var view = state.ViewFor( Side, peer.Path );
            Check( messages.Count == 0 && state.ActiveSide == BookSide.Original && state.ActiveResources[ Side ] == peer.Path );
            Check( view.Editor == EditorView.Code && view.Position == caret && view.SelectionStart == 12 && view.SelectionEnd == 12 );
            var reading = peer with
            {
                SourceOffset = 20
            };
            Check( sync.Apply( [ new NavigationTarget( reading, false ) ], .75, true, messages, CancellationToken.None ).Count == 0 );
            Check( view.Position == caret && view.SelectionStart == 12 && host.Reading == new ReadingPosition( reading, .75 ) );
            Check( ReferenceEquals( buffer, session.Open( Side, peer.Path ) ) );
            Check( host.Layouts == 2 && !host.Following.Suppressed && !host.Restoring.Suppressed );
            Check( sync.Unavailable( new( Side, "third.xhtml" ) ) is { Length: > 0 } );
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

        public void Rebuild( BookSide side )
        {
        }

        public void StoreReading( ReadingPosition reading ) => Reading = reading;

        public int SourceOffset( SourceBuffer buffer, DocumentLocation location ) => throw new InvalidOperationException();
    }
}
