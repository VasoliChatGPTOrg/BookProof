using Vipl.BookProof.EpubNavigation;

namespace Vipl.BookProof.Reading;

/// <summary>Follow the printed page list or markers in the active EPUB, including valid draft previews.</summary>
/// <param name="current">The session that is being read.</param>
/// <param name="place">The document that is being read and the source offset in it (#414).</param>
/// <param name="choose">Asks for one of the pages.</param>
/// <param name="open">Goes to the beginning of a page while the request holds.</param>
/// <param name="report">Tells the reader where a move led.</param>
public sealed class SourcePageCommands( Func<EditingSession?> current,
    Func<( SourceBuffer Buffer, int Offset )?> place,
    Func<SourcePageRequest, Task<int?>> choose,
    Func<DocumentLocation, Func<bool>, Task> open,
    Action<string> report )
{
    private const string Previous = "source-page-previous";
    private const string Next = "source-page-next";
    private const string GoToPage = "source-page-go";

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Definitions { get; } = [
        ( Previous, nameof( ReadingText.PreviousSourcePage ), "previous" ),
        ( Next, nameof( ReadingText.NextSourcePage ), "next" ),
        ( GoToPage, nameof( ReadingText.GoToSourcePage ), "page-anchor" )
    ];

    private sealed record ReachedPage( WeakReference<SourceBuffer> Buffer, SourcePage Page, int? Seen );

    private ReachedPage? _reached;

    public void Register<T>( CommandRegistry<T> router, Func<string?> unavailable ) where T : ICommandDeclaration
    {
        router.Register( Next, () => NavigateAsync( true ), unavailable );
        router.Register( Previous, () => NavigateAsync( false ), unavailable );
        router.Register( GoToPage, () => NavigateAsync( null ), unavailable );
    }

    private async Task NavigateAsync( bool? forward )
    {
        if ( current() is not { ActiveBuffer: { } buffer } session || session.BookFor( buffer.Side ) is not { } book )
            return;
        var side = buffer.Side;
        var set = Read();
        if ( set.Pages.IsEmpty )
        {
            report( ReadingText.NoSourcePages );
            return;
        }

        var ( document, offset ) = Place( book, buffer );
        int index;
        if ( forward is { } direction )
        {
            index = SourcePages.Neighbour( set.Pages, document, offset, direction );
            if ( index < 0 )
            {
                report( direction ? ReadingText.NoNextSourcePage : ReadingText.NoPreviousSourcePage );
                return;
            }
        }
        else
        {
            if ( await choose( new( set, SourcePages.Current( set.Pages, document, offset ) ) ) is not { } chosen || current() is null )
                return;
            if ( !StillCurrent() || !ReferenceEquals( session.ActiveBuffer, buffer ) || chosen < 0 || chosen >= set.Pages.Length )
            {
                report( ReadingText.SourcePagesChanged );
                return;
            }

            var updated = Read();
            if ( chosen >= updated.Pages.Length || updated.Pages[ chosen ] != set.Pages[ chosen ] )
            {
                report( ReadingText.SourcePagesChanged );
                return;
            }
            set = updated;
            index = chosen;
        }

        var page = set.Pages[ index ];
        await open( new( side, page.Path, page.ElementId )
        {
            SourceOffset = page.Offset
        }, StillCurrent );
        if ( !StillCurrent() || session.ActiveBuffer is not { } reached || reached.Side != side || reached.Path != page.Path )
            return;
        _reached = new( new( reached ), page, place()?.Offset );
        var status = ControlsText.Format( ReadingText.SourcePagePlace, page.Label, index + 1, set.Pages.Length );
        var same = SourcePages.Find( set.Pages, page.Label ).Length;
        report( same > 1 ? ControlsText.Format( ControlsText.TwoPartDetail, status, ControlsText.Format( ReadingText.SourcePageLabelShared, same, page.Label ) ) : status );
        return;

        bool StillCurrent() => ReferenceEquals( current(), session ) && ReferenceEquals( session.BookFor( side ), book );

        SourcePageSet Read() => SourcePages.Read( book, path => session.FindBuffer( side, path )?.ValidPreview ?? book.GetDocumentSource( path ) );
    }

    /// <summary>Keep the exact marker until the reader moves. Several markers can share a viewport offset.</summary>
    private ( int Document, int Offset ) Place( Book book, SourceBuffer active )
    {
        var ( buffer, offset ) = place() ?? ( active, 0 );
        if ( _reached is { } reached && reached.Buffer.TryGetTarget( out var target ) && ReferenceEquals( target, buffer ) && reached.Seen == offset )
            return ( reached.Page.Document, reached.Page.Offset );
        var document = book.Documents.Select( item => item.Path ).ToList().IndexOf( buffer.Path );
        return ( document, document < 0 ? - 1 : offset );
    }
}
