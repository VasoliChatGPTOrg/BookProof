using AngleSharp.Dom;
using AngleSharp.Html.Parser;

namespace Vipl.BookProof.EpubNavigation;

/// <summary>Where the pages of the printed source come from: the book's page list, its page markers alone, or nowhere.</summary>
public enum SourcePageOrigin
{
    None, Markers, PageList
}

/// <summary>
/// One page of the printed source: its label as the book gives it, the document and element where it starts, the
/// document's place in the reading order and the element's place in the document.
/// </summary>
public sealed record SourcePage( string Label, string Path, string? ElementId, int Document, int Offset );

/// <summary>
/// The source pages of a book in reading order. <paramref name="Unresolved"/> counts page-list entries that lead to no
/// element of a spine document; they are reported and never replaced by an invented page.
/// </summary>
public sealed record SourcePageSet( SourcePageOrigin Origin, ImmutableArray<SourcePage> Pages, int Unresolved );

/// <summary>
/// Reads the pages of the printed source from the EPUB page list and the page-break markers of the spine documents, and
/// answers where a reading place stands among them. Labels are kept exactly: Roman, repeated and nonconsecutive labels
/// are the book's own. Nothing is written.
/// </summary>
public static class SourcePages
{
    private static readonly SourcePageSet Empty = new( SourcePageOrigin.None, [], 0 );

    /// <summary>Reads the pages; <paramref name="source"/> supplies a draft preview in place of a committed document.</summary>
    public static SourcePageSet Read( Book book, Func<string, string>? source = null )
    {
        var listed = Listed( book );
        var pages = new List<SourcePage>();
        var resolved = new HashSet<( string Path, string Id )>();
        var parser = new HtmlParser( new HtmlParserOptions
        {
            IsKeepingSourceReferences = true
        } );
        for ( var index = 0; index < book.Documents.Count; index ++ )
        {
            var path = book.Documents[ index ].Path;
            using var dom = parser.ParseDocument( ( source ?? book.GetDocumentSource )( path ) );
            foreach ( var element in dom.All.Where( element => element.SourceReference is not null ) )
            {
                var label = !string.IsNullOrEmpty( element.Id ) && listed.TryGetValue( ( path, element.Id ), out var named ) ? named : null;
                if ( label is not null )
                {
                    resolved.Add( ( path, element.Id! ) );
                }
                else if ( !IsMarker( element ) )
                {
                    continue;
                }

                pages.Add( new( label ?? Semantics.PageLabel( element ).Trim(), path, string.IsNullOrEmpty( element.Id ) ? null : element.Id, index, element.SourceReference!.Position.Index ) );
            }
        }

        if ( pages.Count == 0 && listed.Count == 0 )
            return Empty;
        return new( resolved.Count > 0 ? SourcePageOrigin.PageList : pages.Count > 0 ? SourcePageOrigin.Markers : SourcePageOrigin.None, [ .. pages ], listed.Count - resolved.Count );
    }

    private static bool IsMarker( IElement element ) =>
        PageSemantics.IsMarker( element.GetAttribute( MarkupAttributes.EpubType ), element.GetAttribute( MarkupAttributes.Role ) );

    /// <summary>The page-list entries by the element they lead to; the first label of a repeated target is kept.</summary>
    private static Dictionary<( string Path, string Id ), string> Listed( Book book )
    {
        var targets = new Dictionary<( string Path, string Id ), string>();
        if ( EpubNavigationFiles.NavigationPath( book ) is null )
            return targets;
        PageListForm form;
        try
        {
            form = PageList.Read( book );
        }
        catch ( InvalidDataException )
        {
            return targets;
        }

        foreach ( var entry in form.Entries )
        {
            var mark = entry.Href.IndexOf( '#' );
            if ( mark < 0 || mark == entry.Href.Length - 1 || Book.IsRemote( entry.Href ) )
            {
                // An entry without a fragment names no place inside a document; it stays unresolved.
                targets.TryAdd( ( entry.Href, "" ), entry.Label );
                continue;
            }

            var path = mark == 0 ? form.NavigationPath : Book.ResolvePath( form.NavigationPath, entry.Href[ .. mark ] );
            targets.TryAdd( ( path, Uri.UnescapeDataString( entry.Href[ ( mark + 1 ) .. ] ) ), entry.Label.Trim() );
        }
        return targets;
    }

    /// <summary>The page a reading place is on: the last page that starts at or before it, or -1 before the first page.</summary>
    public static int Current( IReadOnlyList<SourcePage> pages, int document, int offset )
    {
        var current = - 1;
        for ( var index = 0; index < pages.Count; index ++ )
        {
            if ( pages[ index ].Document < document || pages[ index ].Document == document && pages[ index ].Offset <= offset )
            {
                current = index;
            }
        }
        return current;
    }

    /// <summary>The first page that starts after the place, or the last one that starts before it; -1 when there is none.</summary>
    public static int Neighbour( IReadOnlyList<SourcePage> pages, int document, int offset, bool forward )
    {
        if ( forward )
        {
            for ( var index = 0; index < pages.Count; index ++ )
            {
                if ( pages[ index ].Document > document || pages[ index ].Document == document && pages[ index ].Offset > offset )
                    return index;
            }
            return - 1;
        }

        for ( var index = pages.Count - 1; index >= 0; index -- )
        {
            if ( pages[ index ].Document < document || pages[ index ].Document == document && pages[ index ].Offset < offset )
                return index;
        }
        return - 1;
    }

    /// <summary>Every page with this label, in reading order; labels are compared without regard to case or outer spaces.</summary>
    public static ImmutableArray<int> Find( IReadOnlyList<SourcePage> pages, string label )
    {
        var wanted = label.Trim();
        return [ .. Enumerable.Range( 0, pages.Count ).Where( index => wanted.Length > 0 && string.Equals( pages[ index ].Label, wanted, StringComparison.OrdinalIgnoreCase ) ) ];
    }
}
