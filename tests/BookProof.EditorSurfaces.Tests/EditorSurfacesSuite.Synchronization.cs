using Vipl.BookProof.Core;
using Vipl.BookProof.DocumentNavigation;
using Xunit;

namespace Vipl.BookProof.EditorSurfaces.Tests;

public sealed partial class EditorSurfacesSuite
{
    // #654 and #671. The linked view tests from DocumentSurfaces now run with the optional editor adapter.
    // #656 and TD-67. Semantic caret moves select a position, scroll-only follow leaves that selection and the live draft intact.
    [ Fact( DisplayName = "Following a scroll preserves the peer caret, buffer and active side" ) ]
    public async Task SynchronizedPositions()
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
        Assert.Empty( sync.Apply( [ new NavigationTarget( caret, false ) ], null, messages, CancellationToken.None ) );
        var view = state.ViewFor( Side, peer.Path );
        Assert.True( messages.Count == 0 && state.ActiveSide == BookSide.Original && state.ActiveResources[ Side ] == peer.Path );
        Assert.True( view is { Editor: EditorView.Code, SelectionStart: 12, SelectionEnd: 12 } && view.Position == caret );
        var reading = peer with
        {
            SourceOffset = 20
        };
        Assert.Empty( sync.Apply( [ new NavigationTarget( reading, false ) ], new( reading with
        {
            Side = BookSide.Original
        }, .75 ), messages, CancellationToken.None ) );
        Assert.True( view.Position == caret && view.SelectionStart == 12 && host.Reading == new ReadingPosition( reading, .75 ) );
        Assert.True( ReferenceEquals( buffer, session.Open( Side, peer.Path ) ) );
        Assert.True( host is { Layouts: 2, Following.Suppressed: false, Restoring.Suppressed: false } );
        Assert.True( sync.Unavailable( new( Side, "third.xhtml" ) ) is { Length: > 0 } );
    }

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
