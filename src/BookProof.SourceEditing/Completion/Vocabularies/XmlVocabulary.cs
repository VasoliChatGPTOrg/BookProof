namespace Vipl.BookProof.SourceEditing;

/// <summary>Where the values an attribute may take come from.</summary>
internal enum XmlValueSource
{
    /// <summary>The values the format defines.</summary>
    Fixed,

    /// <summary>The IDs of the manifest items in the package being edited.</summary>
    ManifestIds,

    /// <summary>The resources of the book, relative to the resource being edited.</summary>
    Resources,

    /// <summary>The resources of the book and the fragment targets inside its documents.</summary>
    ResourceTargets
}

/// <summary>An attribute of a vocabulary and the values it takes; <paramref name="TokenList"/> values are separated by spaces.</summary>
internal sealed record XmlAttributeRule( string Name, string[] Values, XmlValueSource Source = XmlValueSource.Fixed, bool TokenList = false );

/// <summary>
/// The children and attributes of one element. <paramref name="ForeignNamespace"/> names another vocabulary whose
/// elements are children too, as Dublin Core elements are inside package metadata.
/// </summary>
internal sealed record XmlElementRule( string[] Children, XmlAttributeRule[] Attributes, string? ForeignNamespace = null );

/// <summary>
/// The elements one XML namespace defines for an EPUB resource, as a writing aid for completion: a name it does not
/// list is not thereby invalid. A <paramref name="Flat"/> vocabulary offers every element inside every element.
/// </summary>
internal sealed record XmlVocabulary( string Namespace, string Root, IReadOnlyDictionary<string, XmlElementRule> Elements, XmlAttributeRule[] CommonAttributes, bool Flat = false )
{
    /// <summary>The known vocabularies, built on first use: each vocabulary is itself built with this type's helpers.</summary>
    private static class Known
    {
        internal static readonly Dictionary<string, XmlVocabulary> ByNamespace = new[]
        {
            PackageVocabulary.Package, PackageVocabulary.DublinCore, NavigationVocabulary.Ncx, GraphicsVocabulary.Svg, GraphicsVocabulary.MathMl
        }.ToDictionary( vocabulary => vocabulary.Namespace, StringComparer.Ordinal );

        internal static readonly Dictionary<string, XmlVocabulary> ByExtension = new( StringComparer.OrdinalIgnoreCase )
        {
            [ EpubFormat.PackageExtension ] = PackageVocabulary.Package,
            [ EpubFormat.NcxExtension ] = NavigationVocabulary.Ncx,
            [ EpubFormat.SvgExtension ] = GraphicsVocabulary.Svg
        };
    }

    /// <summary>The vocabulary of <paramref name="namespaceName"/>, or null when completion knows none for it.</summary>
    public static XmlVocabulary? For( string? namespaceName ) => namespaceName is null ? null : Known.ByNamespace.GetValueOrDefault( namespaceName );

    /// <summary>The vocabulary a resource is written in by its file name, before its root element declares a namespace.</summary>
    public static XmlVocabulary? ForPath( string path ) => Known.ByExtension.GetValueOrDefault( Path.GetExtension( path ) );

    /// <summary>The local names this vocabulary allows inside <paramref name="parent"/>.</summary>
    public IEnumerable<string> ChildrenOf( string parent ) => Flat ? Elements.Keys : Elements.GetValueOrDefault( parent )?.Children ?? [];

    /// <summary>The attributes of <paramref name="element"/>: its own, then those every element of the vocabulary takes.</summary>
    public IEnumerable<XmlAttributeRule> AttributesOf( string element ) => ( Elements.GetValueOrDefault( element )?.Attributes ?? [] ).Concat( CommonAttributes );

    internal static XmlAttributeRule Attribute( string name, params string[] values ) => new( name, values );

    internal static XmlAttributeRule[] Attributes( params string[] names ) => [ .. names.Select( name => new XmlAttributeRule( name, [] ) ) ];

    internal static XmlAttributeRule Tokens( string name, params string[] values ) => new( name, values, TokenList: true );

    internal static XmlAttributeRule From( string name, XmlValueSource source ) => new( name, [], source );

    /// <summary>An element that holds text or nothing and takes only the vocabulary's common attributes.</summary>
    internal static XmlElementRule Leaf { get; } = new( [], [] );
}
