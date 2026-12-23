using System.Text;
using System.Text.RegularExpressions;
using Vipl.BookProof.EpubNavigation.Localization;

namespace Vipl.BookProof.EpubNavigation;

/// <summary>
/// The content of a document as blocks, the units by which documents are split, joined and rearranged (#463). A block stands directly in the
/// body, or in the section around the whole content of the body, as many books wrap a chapter.
/// </summary>
public sealed partial class ChapterContent
{
    private readonly SourceElement[] _elements;

    [ GeneratedRegex( "<!--.*?-->", RegexOptions.Singleline ) ]
    private static partial Regex Comments();

    private ChapterContent( string path, string source, SourceElement[] elements, SourceElement body )
    {
        Path = path;
        Source = source;
        Body = body;
        _elements = elements;
        ( Holder, Blocks ) = ( body, Children( body ) );
        while ( Blocks is [ { Empty: false, Namespace: XmlNamespaces.Xhtml } only ] && HtmlGrammar.RunningTextContainers.Contains( only.Local ) && HoldsOnlyElements( Holder ) && HoldsOnlyElements( only ) &&
            Children( only ) is var blocks && blocks.Any( block => !HtmlGrammar.Phrasing.Contains( block.Local ) ) )
        {
            ( Holder, Blocks ) = ( only, blocks );
        }
    }

    public string Path { get; }

    public string Source { get; }

    /// <summary>The blocks in document order.</summary>
    public ImmutableArray<SourceElement> Blocks { get; }

    /// <summary>The language that the document is read in; null when it names none.</summary>
    public string? Language => Body.Effective;

    /// <summary>The elements of the whole document in document order.</summary>
    internal IReadOnlyList<SourceElement> Elements => _elements;

    internal SourceElement Body { get; }

    /// <summary>The element the blocks stand in: the body, or the section around its whole content.</summary>
    internal SourceElement Holder { get; }

    /// <summary>Reads the blocks of a document; null when it has no body to hold any.</summary>
    /// <exception cref="System.Xml.XmlException">The source is not well-formed.</exception>
    public static ChapterContent? Read( string path, string source, CancellationToken ct = default )
    {
        SourceElement[] elements = [ .. SourceXml.Read( source, ct ).OrderBy( element => element.Start ) ];
        return elements.FirstOrDefault( element => element is { Local: HtmlTags.Body, Namespace: XmlNamespaces.Xhtml, Empty: false } ) is { } body
            ? new( path, source, elements, body )
            : null;
    }

    internal static ChapterContent Read( Book book, string path ) => Read( path, book.GetDocumentSource( path ) )
        ?? throw new InvalidDataException( ErrorText.Format( EpubNavigationErrors.TheDocumentHasNoBody, path ) );

    /// <summary>The blocks that a selection touches; for a caret the block it stands in, or the one that ends at it.</summary>
    public ImmutableArray<SourceElement> BlocksAt( int anchor, int active )
    {
        var ( start, end ) = ( Math.Min( anchor, active ), Math.Max( anchor, active ) );
        if ( start < end )
            return [ .. Blocks.Where( block => block.Start < end && start < block.End ) ];
        var at = Blocks.FirstOrDefault( block => block.Start <= start && start < block.End ) ?? Blocks.FirstOrDefault( block => block.End == start );
        return at is null ? [] : [ at ];
    }

    /// <summary>Where the element with an ID begins; null when there is none. A reference without an ID leads to the start of the document.</summary>
    public int? OffsetOf( string? id ) => id is null ? 0 : _elements.FirstOrDefault( element => element.Id == id )?.Start;

    /// <summary>The first words of a block; empty for one without text, such as an image or a rule.</summary>
    public string Excerpt( SourceElement block ) => BookNotes.Excerpt( SourceText.Visible( Source, block.OpenEnd, block.CloseStart ) );

    /// <summary>Where the blank text that ends at <paramref name="offset"/> begins.</summary>
    internal int BlankBefore( int offset )
    {
        while ( offset > Body.OpenEnd && char.IsWhiteSpace( Source[ offset - 1 ] ) )
        {
            offset --;
        }

        return offset;
    }

    /// <summary>Where the blank text that begins at <paramref name="offset"/> ends.</summary>
    internal int BlankAfter( int offset )
    {
        while ( offset < Body.CloseStart && char.IsWhiteSpace( Source[ offset ] ) )
        {
            offset ++;
        }

        return offset;
    }

    private ImmutableArray<SourceElement> Children( SourceElement parent ) => [ .. _elements
        .Where( element => element.Depth == parent.Depth + 1 && element.Start >= parent.OpenEnd && element.End <= parent.CloseStart ) ];

    /// <summary>Whether only blank text and comments stand between the elements directly in <paramref name="parent"/>.</summary>
    private bool HoldsOnlyElements( SourceElement parent )
    {
        var between = new StringBuilder();
        var at = parent.OpenEnd;
        foreach ( var child in Children( parent ) )
        {
            between.Append( Source, at, child.Start - at );
            at = child.End;
        }

        between.Append( Source, at, parent.CloseStart - at );
        return string.IsNullOrWhiteSpace( Comments().Replace( between.ToString(), "" ) );
    }
}
