using System.Text.RegularExpressions;

namespace Vipl.BookProof.EpubNavigation;

/// <summary>
/// One place a reader can go to: its label, the document it is in, the element it names when it has one, and its
/// depth in the list. <see cref="SourceOffset"/> locates a heading that has no identifier.
/// </summary>
public sealed record ContentsEntry( string Label, string Path, string? ElementId, int Depth )
{
    public int? SourceOffset { get; init; }
}

/// <summary>
/// The reading contents of a book: its table of contents where the navigation document or the NCX of EPUB 2 has one that
/// leads into the book, otherwise the headings of its spine documents. Package resources are not contents.
/// </summary>
public static partial class BookContents
{
    [ GeneratedRegex( @"\s+" ) ]
    private static partial Regex Whitespace();

    /// <summary>Reads the contents; <paramref name="source"/> supplies a draft preview in place of a committed document.</summary>
    public static ImmutableArray<ContentsEntry> Read( Book book, Func<string, string>? source = null )
    {
        var listed = FromNavigation( book );
        return listed.IsEmpty ? FromHeadings( book, source ?? book.GetDocumentSource ) : listed;
    }

    /// <summary>Whether the contents come from the book's own table of contents instead of the headings of its documents.</summary>
    public static bool Listed( Book book ) => !FromNavigation( book ).IsEmpty;

    private static ImmutableArray<ContentsEntry> FromNavigation( Book book )
    {
        // A book without a table of contents leaves the headings to speak.
        var listed = TableOfContents.TryRead( book ) is { } form ? Leading( book, form.NavigationPath, form.Entries ) : [];
        return listed.IsEmpty && EpubNavigationFiles.NcxPath( book ) is { } ncx ? Leading( book, ncx, NcxContents.ReadEntries( Book.Decode( book.Resources[ ncx ] ) ) ) : listed;
    }

    /// <summary>
    /// The entries that lead to a document of the book, and with them those that name a file it does not have, so that a broken entry is seen in its place. Contents that lead to
    /// no document at all are none.
    /// </summary>
    private static ImmutableArray<ContentsEntry> Leading( Book book, string navigation, ImmutableArray<TocEntry> entries )
    {
        ImmutableArray<ContentsEntry> leading = [
            .. entries
                .Select( entry => ( Entry: entry, Path: Book.FindPath( navigation, entry.Href ) ) )
                .Where( target => target.Path is { } path && ( book.FindDocument( path ) is not null || !book.Resources.ContainsKey( path ) ) )
                .Select( target => new ContentsEntry( target.Entry.Label, target.Path!, Fragment( target.Entry.Href ), target.Entry.Depth ) )
        ];
        return leading.Any( entry => book.FindDocument( entry.Path ) is not null ) ? leading : [];
    }

    private static string? Fragment( string href )
    {
        var mark = href.IndexOf( '#' );
        return mark < 0 || mark == href.Length - 1 ? null : Uri.UnescapeDataString( href[ ( mark + 1 ) .. ] );
    }

    /// <summary>Each spine document by its headings; a document without headings is listed by its file name.</summary>
    private static ImmutableArray<ContentsEntry> FromHeadings( Book book, Func<string, string> source )
    {
        var entries = ImmutableArray.CreateBuilder<ContentsEntry>();
        foreach ( var document in book.Documents )
        {
            var headings = Headings( document.Path, source( document.Path ) );
            if ( headings.IsEmpty )
            {
                entries.Add( new( Path.GetFileName( document.Path ), document.Path, null, 0 ) );
            }

            entries.AddRange( headings );
        }
        return entries.ToImmutable();
    }

    /// <summary>The headings of one document in reading order. The highest level in it has the depth 0.</summary>
    public static ImmutableArray<ContentsEntry> Headings( string path, string source )
    {
        using var dom = SourceDom.Parse( source );
        var headings = dom.All
            .Where( element => HtmlGrammar.Headings.Contains( element.LocalName ) && element.SourceReference is not null )
            .Select( element => ( Element: element, Label: Whitespace().Replace( element.TextContent, " " ).Trim() ) )
            .Where( heading => heading.Label.Length > 0 )
            .ToArray();
        var top = headings.Select( heading => Level( heading.Element.LocalName ) ).DefaultIfEmpty().Min();
        return [ .. headings.Select( heading => new ContentsEntry( heading.Label,
            path,
            string.IsNullOrEmpty( heading.Element.Id ) ? null : heading.Element.Id,
            Level( heading.Element.LocalName ) - top )
        {
            SourceOffset = heading.Element.SourceReference!.Position.Index
        } ) ];
    }

    private static int Level( string tag ) => tag[ ^ 1 ] - '0';
}
