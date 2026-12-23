using Vipl.BookProof.DocumentNavigation;
using Vipl.BookProof.EpubNavigation;

namespace Vipl.BookProof.Navigation;

/// <summary>
/// Goes from the place that is being read to the next or the previous heading (#414), in reading order and on through the chapters. The book does not start again:
/// its ends report that there is no further heading.
/// </summary>
public sealed class HeadingNavigator( IBookNavigationHost host, ReadingHistory history, Action<string> report )
{
    public async Task MoveAsync( bool forward )
    {
        var session = host.Session;
        var state = session.Workspace;
        var side = state.ActiveSide;
        if ( session.BookFor( side ) is not { } book )
            return;
        var place = DocumentPosition.Resolve( state, side, state.ActivePath, host.IsReading( side ) );
        var documents = book.Documents.Select( document => document.Path ).ToList();
        var here = documents.IndexOf( place.Path ?? "" );
        if ( ( here >= 0 ? FromPlace() : null ) is { } near )
        {
            await history.GoAsync( near );
            return;
        }

        foreach ( var path in forward ? documents.Skip( here + 1 ) : documents.Take( Math.Max( here, 0 ) ).Reverse() )
        {
            var headings = Headings( path );
            if ( headings.IsEmpty )
                continue;
            await history.GoAsync( Target( headings[ forward ? 0 : ^ 1 ] ) );
            return;
        }

        report( forward ? NavigationText.NoNextHeading : NavigationText.NoPreviousHeading );
        return;

        ExplorerHeading? FromPlace()
        {
            var model = host.Model( session.Open( side, documents[ here ] ) );
            var reached = place.Location is { } location ? model.BlockToRead( location ) ?? 0 : 0;
            var placed = Headings( documents[ here ] ).Select( heading => ( Heading: heading, Block: model.BlockAtAnchor( heading.ElementId, heading.SourceOffset ) ) );
            var found = forward ? placed.FirstOrDefault( heading => heading.Block > reached ) : placed.LastOrDefault( heading => heading.Block < reached );
            return found.Heading is { } entry ? Target( entry ) : null;
        }

        ImmutableArray<ContentsEntry> Headings( string path ) => BookContents.Headings( path, session.FindBuffer( side, path )?.ValidPreview ?? book.GetDocumentSource( path ) );

        ExplorerHeading Target( ContentsEntry heading ) => new( new( side, heading.Path, heading.ElementId )
        {
            SourceOffset = heading.SourceOffset
        }, heading.Label, session.FindBuffer( side, heading.Path )?.Revision ?? 0 );
    }
}
