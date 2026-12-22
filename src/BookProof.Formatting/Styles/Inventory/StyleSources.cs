using System.Runtime.InteropServices;
using System.Text;

namespace Vipl.BookProof.Formatting;

/// <summary>
/// What the book's styles are read from at one moment (#599): the style catalog, and the documents and resources of the
/// revision with the text of a valid draft in place of the committed one. They never change afterwards, so they can be read
/// away from the editor thread. A place found in them may be opened while its document or stylesheet still holds the text
/// that was read; a change elsewhere in the book does not move it.
/// </summary>
public sealed class StyleSources
{
    private readonly EditingSession _session;
    private readonly Book _book;
    private readonly ImmutableDictionary<string, string> _drafts;

    public StyleSources( EditingSession session, Book book )
    {
        ArgumentNullException.ThrowIfNull( session );
        ArgumentNullException.ThrowIfNull( book );
        _session = session;
        _book = book;
        SourceBuffer[] buffers = [ .. session.Buffers.Where( buffer => buffer.Side == BookSide.Revision ) ];
        _drafts = buffers.ToImmutableDictionary( buffer => buffer.Path, buffer => buffer.ValidPreview, StringComparer.Ordinal );
        var committed = NavigationInput.Capture( book, buffers );
        Input = committed with
        {
            Resources = committed.Resources.SetItems( buffers.Where( buffer => buffer.Modified && book.FindDocument( buffer.Path ) is null )
                .Select( buffer => KeyValuePair.Create( buffer.Path, ImmutableCollectionsMarshal.AsImmutableArray( Encoding.UTF8.GetBytes( buffer.ValidPreview ) ) ) ) )
        };
        Catalog = BookStyles.Catalog( book );
    }

    /// <summary>The documents in reading order and the resources, as read.</summary>
    public NavigationInput Input { get; }

    public IReadOnlyList<NamedStyle> Catalog { get; }

    /// <summary>The text of one document or stylesheet, as read.</summary>
    public string Read( string path ) => _drafts.GetValueOrDefault( path ) ?? _book.GetResourceSource( path );

    /// <summary>Whether a place in this document or stylesheet still stands where it was read, in a source without an error.</summary>
    public bool IsCurrent( IStyleTargetHost workspace, string path )
    {
        if ( workspace.Closed || !ReferenceEquals( workspace.Session, _session ) || !ReferenceEquals( _session.Project.After, _book ) || !_book.Resources.ContainsKey( path ) )
            return false;
        var buffer = _session.FindBuffer( BookSide.Revision, path );
        return buffer?.Error is null && ( buffer?.Draft ?? _book.GetResourceSource( path ) ) == Read( path );
    }
}
