using System.Text.RegularExpressions;
using AngleSharp.Html.Parser;

namespace Vipl.BookProof.Core;

/// <summary>
/// One place a reader can go to: its label, the document it is in, the element it names when it has one, and its
/// depth in the list. <see cref="SourceOffset"/> locates a heading that has no identifier.
/// </summary>
public sealed record ContentsEntry( string Label, string Path, string? ElementId, int Depth )
{
    public int? SourceOffset { get; init; }
}

/// <summary>
/// The reading contents of a book: its table of contents where the navigation document has one that leads into the
/// book, otherwise the headings of its spine documents. Package resources are not contents.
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
        if ( TableOfContents.NavigationPath( book ) is not { } navigation )
            return [];
        TocForm form;
        try
        {
            form = TableOfContents.Read( book );
        }
        catch ( InvalidDataException )
        {
            // A navigation document without a table of contents leaves the headings to speak.
            return [];
        }

        return [ .. form.Entries
            .Where( entry => !Book.IsRemote( entry.Href ) )
            .Select( entry => ( Entry: entry, Path: Book.ResolvePath( navigation, entry.Href ) ) )
            .Where( target => book.FindDocument( target.Path ) is not null )
            .Select( target => new ContentsEntry( target.Entry.Label, target.Path, Fragment( target.Entry.Href ), target.Entry.Depth ) ) ];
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
        var parser = new HtmlParser( new HtmlParserOptions
        {
            IsKeepingSourceReferences = true
        } );
        foreach ( var document in book.Documents )
        {
            using var dom = parser.ParseDocument( source( document.Path ) );
            var headings = dom.All
                .Where( element => HtmlGrammar.Headings.Contains( element.LocalName ) && element.SourceReference is not null )
                .Select( element => ( Element: element, Label: Whitespace().Replace( element.TextContent, " " ).Trim() ) )
                .Where( heading => heading.Label.Length > 0 )
                .ToArray();
            if ( headings.Length == 0 )
            {
                entries.Add( new( System.IO.Path.GetFileName( document.Path ), document.Path, null, 0 ) );
                continue;
            }

            var top = headings.Min( heading => Level( heading.Element.LocalName ) );
            entries.AddRange( headings.Select( heading => new ContentsEntry( heading.Label,
                document.Path,
                string.IsNullOrEmpty( heading.Element.Id ) ? null : heading.Element.Id,
                Level( heading.Element.LocalName ) - top )
            {
                SourceOffset = heading.Element.SourceReference!.Position.Index
            } ) );
        }
        return entries.ToImmutable();
    }

    private static int Level( string tag ) => tag[ ^ 1 ] - '0';
}
