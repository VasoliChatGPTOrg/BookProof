using static Vipl.BookProof.SourceEditing.XmlVocabulary;

namespace Vipl.BookProof.SourceEditing;

/// <summary>The EPUB package document (OPF) and the Dublin Core elements its metadata holds.</summary>
internal static class PackageVocabulary
{
    private static readonly string[] Direction = [ "ltr", "rtl", "auto" ];

    private static readonly string[] MediaTypes =
    [
        EpubFormat.Xhtml,
        EpubFormat.Css,
        EpubFormat.Svg,
        "image/jpeg",
        "image/png",
        "image/gif",
        "image/webp",
        "font/otf",
        "font/ttf",
        "font/woff",
        "font/woff2",
        "application/x-dtbncx+xml",
        "application/smil+xml",
        "application/pls+xml",
        "audio/mpeg",
        "audio/mp4",
        "audio/ogg",
        "text/javascript"
    ];

    private static readonly string[] MetaProperties =
    [
        "dcterms:modified",
        "dcterms:conformsTo",
        "alternate-script",
        "authority",
        "belongs-to-collection",
        "collection-type",
        "display-seq",
        "file-as",
        "group-position",
        "identifier-type",
        "role",
        "source-of",
        "term",
        "title-type",
        "rendition:layout",
        "rendition:orientation",
        "rendition:spread",
        "rendition:flow",
        "schema:accessMode",
        "schema:accessModeSufficient",
        "schema:accessibilityFeature",
        "schema:accessibilityHazard",
        "schema:accessibilitySummary"
    ];

    private static readonly string[] GuideTypes =
    [
        "acknowledgements", "bibliography", "colophon", "copyright-page", "cover", "dedication", "epigraph", "foreword", "glossary", "index", "loi", "lot",
        "notes", "preface", "text", "title-page", "toc"
    ];

    internal static readonly XmlVocabulary Package = new( XmlNamespaces.Package,
        "package",
        new Dictionary<string, XmlElementRule>( StringComparer.Ordinal )
        {
            [ "package" ] = new( [ "metadata", "manifest", "spine", "guide", "collection" ],
                [ Attribute( "version", "3.0", "2.0" ), Attribute( "unique-identifier" ), Attribute( "prefix" ) ] ),
            [ "metadata" ] = new( [ "meta", "link" ], [], XmlNamespaces.DublinCore ),
            [ "meta" ] = new( [],
                [ Attribute( "property", MetaProperties ), Attribute( "refines" ), Attribute( "scheme" ), Attribute( "name", "cover" ), Attribute( "content" ) ] ),
            [ "link" ] = new( [],
                [
                    From( "href", XmlValueSource.Resources ),
                    Tokens( "rel", "alternate", "record", "voicing", "acquire" ),
                    Attribute( "media-type", MediaTypes ),
                    Attribute( "refines" ),
                    Tokens( "properties", "onix", "marc21xml-record", "mods-record", "xmp-record" ),
                    Attribute( "hreflang" )
                ] ),
            [ "manifest" ] = new( [ "item" ], [] ),
            [ "item" ] = new( [],
                [
                    From( "href", XmlValueSource.Resources ),
                    Attribute( "media-type", MediaTypes ),
                    Tokens( "properties", "cover-image", "mathml", "nav", "remote-resources", "scripted", "svg", "switch" ),
                    From( "fallback", XmlValueSource.ManifestIds ),
                    From( "media-overlay", XmlValueSource.ManifestIds )
                ] ),
            [ "spine" ] = new( [ "itemref" ], [ From( "toc", XmlValueSource.ManifestIds ), Attribute( "page-progression-direction", "ltr", "rtl", "default" ) ] ),
            [ "itemref" ] = new( [],
                [
                    From( "idref", XmlValueSource.ManifestIds ), Attribute( "linear", "yes", "no" ),
                    Tokens( "properties", "page-spread-left", "page-spread-right", "rendition:page-spread-center", "rendition:layout-pre-paginated", "rendition:layout-reflowable" )
                ] ),
            [ "guide" ] = new( [ "reference" ], [] ),
            [ "reference" ] = new( [], [ Attribute( "type", GuideTypes ), Attribute( "title" ), From( "href", XmlValueSource.ResourceTargets ) ] ),
            [ "collection" ] = new( [ "metadata", "collection", "link" ], [ Attribute( "role" ) ] )
        },
        [ Attribute( "id" ), Attribute( "xml:lang" ), Attribute( "dir", Direction ) ] );

    internal static readonly XmlVocabulary DublinCore = new( XmlNamespaces.DublinCore,
        "title",
        new[]
        {
            "contributor", "coverage", "creator", "date", "description", "format", "identifier", "language", "publisher", "relation", "rights", "source",
            "subject", "title", "type"
        }.ToDictionary( name => name, _ => Leaf, StringComparer.Ordinal ),
        [ Attribute( "id" ), Attribute( "xml:lang" ), Attribute( "dir", Direction ) ] );
}
