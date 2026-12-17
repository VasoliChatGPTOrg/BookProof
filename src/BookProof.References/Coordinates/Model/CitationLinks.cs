using Vipl.BookProof.References.Localization;
using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;

namespace Vipl.BookProof.References;

/// <summary>
/// Where selected citation text is anchored: the element that holds it, the visible text and its offset in that element's text. When no
/// enclosing element has an ID, <see cref="NewId"/> names the one the innermost text block receives; the visible text never changes.
/// </summary>
public sealed record CitationLinkTarget( string Path, string ElementId, string Text, int Start, string? NewId, int ElementStart )
{
    public CitationAnchor Anchor => new( Path, ElementId, Text, Start );
}

/// <summary>Links printed or OCR citation text to bibliographic records without rewriting it.</summary>
public static partial class CitationLinks
{
    private const string LinkIdStem = "bookproof-citation";

    /// <summary>The CSL locator terms a linked citation may name.</summary>
    public static ImmutableArray<string> LocatorTypes { get; } = [ "page", "chapter", "section", "paragraph", "volume" ];

    [ GeneratedRegex( "<[^>]*>" ) ]
    private static partial Regex Tags();

    /// <summary>The anchor for the selected range, refusing an empty or tag-splitting selection.</summary>
    public static CitationLinkTarget Describe( Book revision, string path, string source, int anchor, int active, CancellationToken ct = default )
    {
        var ( start, end ) = ( Math.Min( anchor, active ), Math.Max( anchor, active ) );
        var elements = SourceXml.Read( source, ct ).Where( element => element is { InBody: true, Empty: false } ).ToArray();
        if ( start < 0 || end > source.Length || elements.Any( element => InsideTag( element, start ) || InsideTag( element, end ) ) )
        {
            throw new InvalidDataException( ReferencesErrors.SelectExistingCitationText );
        }

        var text = Visible( source, start, end );
        if ( string.IsNullOrWhiteSpace( text ) )
        {
            throw new InvalidDataException( ReferencesErrors.SelectExistingCitationText );
        }

        var containers = elements
            .Where( element => element.OpenEnd <= start && end <= element.CloseStart )
            .OrderByDescending( element => element.Depth )
            .ToArray();
        var block = containers.FirstOrDefault( element => element.Id is not null || HtmlGrammar.ContextTextBlocks.Contains( element.Local ) )
            ?? throw new InvalidDataException( ReferencesErrors.SelectExistingCitationText );
        var offset = Visible( source, block.OpenEnd, start ).Length;
        if ( block.Id is { } id )
            return new( path, id, text, offset, null, block.Start );

        var newId = NewElementId( revision, elements );
        return new( path, newId, text, offset, newId, block.Start );
    }

    /// <summary>The first citation element ID that no spine document of the book and no element of the edited source uses.</summary>
    public static string NewElementId( Book revision, IEnumerable<SourceElement> source ) => ElementIds( revision, source )( LinkIdStem );

    /// <summary>
    /// Gives new element IDs from a stem: the first numbered ID that no spine document of the book, no element of the edited source and no
    /// ID given before uses.
    /// </summary>
    public static Func<string, string> ElementIds( Book revision, IEnumerable<SourceElement> source )
    {
        var ids = revision.Documents
            .SelectMany( document => document.Dom.All.Select( element => element.Id ) )
            .Concat( source.Select( element => element.Id ) )
            .OfType<string>()
            .ToHashSet( StringComparer.Ordinal );
        return stem =>
        {
            var id = Enumerable.Range( 1, int.MaxValue )
                .Select( number => stem + "-" + number.ToString( CultureInfo.InvariantCulture ) )
                .First( candidate => !ids.Contains( candidate ) );
            ids.Add( id );
            return id;
        };
    }

    /// <summary>Gives new citation element IDs, as <see cref="ElementIds"/> does.</summary>
    public static string NewElementId( Func<string, string> ids ) => ids( LinkIdStem );

    /// <summary>The source with the target block given its new ID; the visible text and every other byte stay as they were.</summary>
    internal static string GiveId( string source, CitationLinkTarget target, CancellationToken ct = default )
    {
        var block = SourceXml.Read( source, ct ).Single( element => element.Start == target.ElementStart );
        var attribute = $" {MarkupAttributes.Id}=\"{target.NewId}\"";
        return source.Insert( block.NameStart + block.Name.Length, attribute );
    }

    /// <summary>The library with a new linked occurrence; the same text may already cite other records, never the same ones twice.</summary>
    internal static CitationLibrary Link( CitationLibrary library, CitationLinkTarget target, ImmutableArray<CitationItem> items )
    {
        if ( items.IsDefaultOrEmpty || items.Any( item => !library.Items.Any( record => record.Key == item.Key ) ) )
        {
            throw new InvalidDataException( ReferencesErrors.ChooseABibliographicRecord );
        }

        var anchor = target.Anchor;
        if ( library.Occurrences.Any( occurrence => occurrence.Anchor == anchor && occurrence.Items.Select( item => item.Key ).SequenceEqual( items.Select( item => item.Key ) ) ) )
        {
            throw new BookOperationRefusedException( ReferencesErrors.CitationAlreadyLinked );
        }

        return library with
        {
            Occurrences = library.Occurrences.Add( new( Guid.NewGuid(), CitationOwnership.LinkedExisting, anchor, items ) )
        };
    }

    /// <summary>Whether the offset lies inside the element's start or end tag.</summary>
    public static bool InsideTag( SourceElement element, int offset ) =>
        offset > element.Start && offset < element.OpenEnd || offset > element.CloseStart && offset < element.End;

    /// <summary>The DOM text of a source range: markup removed and character references decoded.</summary>
    public static string Visible( string source, int start, int end ) => WebUtility.HtmlDecode( Tags().Replace( source[ start .. end ], "" ) );
}
