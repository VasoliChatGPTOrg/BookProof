
namespace BookProof.Core;

public sealed record SourceStructureResult( string Text, int Anchor, int Active );

/// <summary>Conservative structural commands for exact, well-formed XHTML source ranges.</summary>
public static class SourceStructure
{
    public static readonly IReadOnlyList<string> InlineTags =
    [
        "span",
        "em",
        "strong",
        "b",
        "i",
        "u",
        "s",
        "code",
        "q",
        "sup",
        "sub",
        "small",
        "abbr",
        "cite"
    ];
    public static readonly IReadOnlyList<string> ParagraphTags =
    [
        "p",
        "h1",
        "h2",
        "h3",
        "h4",
        "h5",
        "h6"
    ];
    private static readonly HashSet<string> Phrasing =
    [
        with( StringComparer.Ordinal ),
        .. InlineTags,
        "a",
        "img",
        "br",
        "wbr",
        "ruby",
        "rt",
        "rp",
        "bdi",
        "bdo"
    ];
    private static readonly HashSet<string> PhrasingParents =
    [
        with( StringComparer.Ordinal ),
        .. Phrasing,
        .. ParagraphTags,
        "body",
        "div",
        "section",
        "article",
        "header",
        "footer",
        "main",
        "aside",
        "nav",
        "blockquote",
        "li",
        "td",
        "th",
        "dt",
        "dd",
        "figcaption",
        "figure"
    ];
    private const string Xhtml = "http://www.w3.org/1999/xhtml";
    internal static bool IsPhrasing( string tag ) => Phrasing.Contains( tag );


    public static SourceStructureResult Wrap( string source, int anchor, int active, string tag )
    {
        CheckRange( source, anchor, active );
        if ( !InlineTags.Contains( tag ) )
        {
            throw new InvalidDataException( "Choose a supported inline wrapper." );
        }

        var start = Math.Min( anchor, active );
        var end = Math.Max( anchor, active );
        if ( start == end )
        {
            throw new InvalidDataException( "Select source content to wrap first." );
        }

        var opening = "<" + tag + ">";
        var result = source[ .. start ] + opening + source[ start .. end ] + "</" + tag + ">" + source[ end .. ];
        SourceBuffer.ValidateXhtml( result );
        var elements = Elements( result );
        var wrapper = elements.SingleOrDefault( e => e.Start == start && e.Local == tag && e.Namespace == Xhtml );
        if ( wrapper == null || !wrapper.InBody || !AllowsPhrasingParent( elements, wrapper ) || elements.Any( e => e.Start > wrapper.Start && e.End < wrapper.End && ( e.Namespace != Xhtml || !Phrasing.Contains( e.Local ) ) ) )
        {
            throw new InvalidDataException( "Wrap only complete phrasing content inside the XHTML body; block or unsupported elements require explicit source editing." );
        }

        return new( result, anchor + opening.Length, active + opening.Length );
    }
    public static SourceStructureResult Unwrap( string source, int anchor, int active )
    {
        CheckRange( source, anchor, active );
        var elements = Elements( source );
        var element = At( elements, anchor, active );
        if ( !element.InBody || element.Namespace != Xhtml || !InlineTags.Contains( element.Local ) || element.Empty )
        {
            throw new InvalidDataException( "Choose a nonempty supported inline element to unwrap." );
        }

        if ( !AllowsPhrasingParent( elements, element ) || elements.Any( e => e.Start > element.Start && e.End < element.End && ( e.Namespace != Xhtml || !Phrasing.Contains( e.Local ) ) ) )
        {
            throw new InvalidDataException( "Unwrap only supported phrasing content in a compatible parent." );
        }

        if ( element.AttributeCount != 0 )
        {
            throw new InvalidDataException( "Unwrap would remove attributes such as IDs, language, classes or references. Edit these explicitly in source first." );
        }

        var changes = new[]
        {
            new SourceCleanupChange( element.Start, element.OpenEnd - element.Start, source[ element.Start .. element.OpenEnd ], "", "Remove opening tag" ),
            new SourceCleanupChange( element.CloseStart, element.End - element.CloseStart, source[ element.CloseStart .. element.End ], "", "Remove closing tag" )
        };
        return Apply( source, anchor, active, changes );
    }
    public static SourceStructureResult Rename( string source, int anchor, int active, string tag )
    {
        CheckRange( source, anchor, active );
        var elements = Elements( source );
        var element = At( elements, anchor, active );
        var inline = InlineTags.Contains( element.Local ) && InlineTags.Contains( tag );
        var paragraph = ParagraphTags.Contains( element.Local ) && ParagraphTags.Contains( tag );
        if ( !element.InBody || element.Namespace != Xhtml || ( !inline && !paragraph ) )
        {
            throw new InvalidDataException( "Rename within supported inline tags or within paragraph/heading tags. Structural containers and foreign elements require explicit source editing." );
        }

        if ( elements.Any( e => e.Start > element.Start && e.End < element.End && ( e.Namespace != Xhtml || !Phrasing.Contains( e.Local ) ) ) )
        {
            throw new InvalidDataException( "This element contains block or unsupported content; rename it explicitly in source." );
        }

        var prefix = element.Name.Contains( ':' ) ? element.Name[ .. ( element.Name.IndexOf( ':' ) + 1 ) ]:"";
        var name = prefix + tag;
        var changes = new List<SourceCleanupChange>
        {
            new( element.NameStart, element.Name.Length, element.Name, name, "Rename opening tag" )
        };
        if ( !element.Empty )
        {
            changes.Add( new( element.CloseStart + 2, element.Name.Length, element.Name, name, "Rename closing tag" ) );
        }

        return Apply( source, anchor, active, changes );
    }
    private static SourceStructureResult Apply( string source, int anchor, int active, IReadOnlyList<SourceCleanupChange> changes )
    {
        var result = source;
        foreach ( var change in changes.Reverse() )
        {
            result = result.Remove( change.Start, change.Length ).Insert( change.Start, change.After );
        }

        SourceBuffer.ValidateXhtml( result );
        var map = new SourceCleanupPreview( source, result, changes );
        return new( result, map.MapOffset( anchor ), map.MapOffset( active ) );
    }
    private static bool AllowsPhrasingParent( List<SourceElement> elements, SourceElement element )
    {
        var parent = elements.Where( e => e.Start < element.Start && e.End > element.End ).OrderBy( e => e.End - e.Start ).FirstOrDefault();
        return parent != null && parent.Namespace == Xhtml && PhrasingParents.Contains( parent.Local );
    }
    private static void CheckRange( string source, int anchor, int active )
    {
        SourceBuffer.ValidateXhtml( source );
        if ( anchor < 0 || active < 0 || anchor > source.Length || active > source.Length )
        {
            throw new InvalidDataException( "The source selection is out of date." );
        }

        foreach ( var offset in new[]
        {
            anchor,
            active
        } )
        {
            if ( offset > 0 && offset < source.Length && char.IsHighSurrogate( source[ offset - 1 ] ) && char.IsLowSurrogate( source[ offset ] ) )
            {
                throw new InvalidDataException( "The selection splits a Unicode character." );
            }
        }
    }
    private static SourceElement At( List<SourceElement> elements, int anchor, int active ) => SourceXml.At( elements, anchor, active )
        ?? throw new InvalidDataException( "Place the caret inside an XHTML element or select its content." );
    private static List<SourceElement> Elements( string source ) => SourceXml.Read( source ).ToList();
}
