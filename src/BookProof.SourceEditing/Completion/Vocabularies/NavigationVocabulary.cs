using static Vipl.BookProof.SourceEditing.XmlVocabulary;

namespace Vipl.BookProof.SourceEditing;

/// <summary>The EPUB 2 navigation document (NCX) and the structural semantics <c>epub:type</c> names in content documents.</summary>
internal static class NavigationVocabulary
{
    private static readonly string[] Label = [ "text", "audio", "img" ];
    private static readonly XmlAttributeRule[] Ordered = [ Attribute( "class" ), Attribute( "playOrder" ) ];

    /// <summary>The EPUB Structural Semantics Vocabulary terms a content document names in <c>epub:type</c>.</summary>
    internal static readonly string[] StructuralSemantics =
    [
        "abstract",
        "acknowledgments",
        "afterword",
        "appendix",
        "backlink",
        "backmatter",
        "biblioentry",
        "bibliography",
        "bodymatter",
        "chapter",
        "colophon",
        "conclusion",
        "contributors",
        "copyright-page",
        "cover",
        "credit",
        "credits",
        "dedication",
        "division",
        "endnote",
        "endnotes",
        "epigraph",
        "epilogue",
        "errata",
        "footnote",
        "footnotes",
        "foreword",
        "frontmatter",
        "glossary",
        "glossdef",
        "glossref",
        "glossterm",
        "halftitlepage",
        "imprint",
        "index",
        "introduction",
        "landmarks",
        "loa",
        "loi",
        "lot",
        "lov",
        "noteref",
        "other-credits",
        "page-list",
        "pagebreak",
        "part",
        "preamble",
        "preface",
        "prologue",
        "pullquote",
        "qna",
        "seriespage",
        "subtitle",
        "tip",
        "title",
        "titlepage",
        "toc",
        "volume"
    ];

    internal static readonly XmlVocabulary Ncx = new( XmlNamespaces.Ncx,
        "ncx",
        new Dictionary<string, XmlElementRule>( StringComparer.Ordinal )
        {
            [ "ncx" ] = new( [ "head", "docTitle", "docAuthor", "navMap", "pageList", "navList" ], [ Attribute( "version", "2005-1" ) ] ),
            [ "head" ] = new( [ "meta" ], [] ),
            [ "meta" ] = new( [], [ Attribute( "name", "dtb:uid", "dtb:depth", "dtb:totalPageCount", "dtb:maxPageNumber" ), Attribute( "content" ) ] ),
            [ "docTitle" ] = new( Label, [] ),
            [ "docAuthor" ] = new( Label, [] ),
            [ "navMap" ] = new( [ "navInfo", "navLabel", "navPoint" ], [] ),
            [ "navPoint" ] = new( [ "navLabel", "content", "navPoint" ], Ordered ),
            [ "navLabel" ] = new( Label, [] ),
            [ "navInfo" ] = new( Label, [] ),
            [ "text" ] = Leaf,
            [ "content" ] = new( [], [ From( "src", XmlValueSource.ResourceTargets ) ] ),
            [ "pageList" ] = new( [ "navInfo", "navLabel", "pageTarget" ], [ Attribute( "class" ) ] ),
            [ "pageTarget" ] = new( [ "navLabel", "content" ], [ .. Ordered, Attribute( "value" ), Attribute( "type", "front", "normal", "special" ) ] ),
            [ "navList" ] = new( [ "navInfo", "navLabel", "navTarget" ], [ Attribute( "class" ) ] ),
            [ "navTarget" ] = new( [ "navLabel", "content" ], [ .. Ordered, Attribute( "value" ) ] )
        },
        [ Attribute( "id" ), Attribute( "xml:lang" ), Attribute( "dir", "ltr", "rtl" ) ] );
}
