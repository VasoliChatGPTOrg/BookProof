using Vipl.BookProof.EpubNavigation;
using Vipl.BookProof.EpubNavigation.Localization;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Vipl.BookProof.EpubStructure;

/// <summary>One manifest item: its ID, href, the book path it resolves to, media type and properties.</summary>
public sealed record ManifestItem( string Id, string Href, string? Path, string MediaType, string Properties );

/// <summary>The manifest as read, with the package source it was read from.</summary>
public sealed record ManifestForm( string Source, ImmutableArray<ManifestItem> Items );

/// <summary>A proposed item with the problem that keeps the manifest from being applied.</summary>
public sealed record ManifestRow( ManifestItem Item, string? Problem );

/// <summary>
/// Edits manifest IDs, media types and properties. Hrefs are not edited here; renaming a resource moves its href. A changed ID is
/// replaced in every package reference to it (spine itemrefs and toc, fallbacks, media overlays and the EPUB 2 cover meta) in the
/// same transaction, and the navigation property stays on exactly one XHTML item.
/// </summary>
public static class PackageManifest
{
    private const string NavigationProperty = "nav";
    private const string XhtmlMediaType = "application/xhtml+xml";
    private const string CoverMetaName = "cover";
    private static readonly string[] ItemReferenceAttributes = [ "fallback", "media-overlay" ];

    public static ManifestForm Read( Book book )
    {
        var package = Package( book );
        return new( Text( book ), [ .. Items( package ).Select( item => Item( book, item ) ) ] );
    }

    /// <summary>Each proposed item with its problem: an invalid or repeated ID, an invalid media type, or a misplaced navigation property.</summary>
    public static ImmutableArray<ManifestRow> Rows( IReadOnlyList<ManifestItem> items )
    {
        var repeated = RepeatedKeys.Of( items, item => item.Id );
        var navigation = items.Count( HasNavigation );
        return [ .. items.Select( item => new ManifestRow( item, Problem( item, repeated, navigation ) ) ) ];
    }

    internal static void Apply( Book book, ManifestForm form, IReadOnlyList<ManifestItem> items )
    {
        if ( Text( book ) != form.Source )
        {
            throw new BookOperationRefusedException( EpubStructureErrors.TheManifestChangedBeforeItWasApplied );
        }

        var package = Package( book );
        var elements = Items( package );
        if ( items.Count != elements.Length || !items.Select( item => item.Href ).SequenceEqual( form.Items.Select( item => item.Href ) ) )
        {
            throw new BookOperationRefusedException( EpubStructureErrors.TheManifestChangedBeforeItWasApplied );
        }

        if ( Rows( items ).FirstOrDefault( row => row.Problem is not null ) is { } blocked )
        {
            throw new InvalidDataException( ErrorText.Format( EpubStructureErrors.ManifestItemCannotBeApplied, blocked.Item.Href, blocked.Problem ) );
        }

        var renamed = new Dictionary<string, string>( StringComparer.Ordinal );
        for ( var index = 0; index < items.Count; index ++ )
        {
            var ( element, item ) = ( elements[ index ], items[ index ] );
            var id = item.Id.Trim();
            if ( ( string? ) element.Attribute( MarkupAttributes.Id ) is { } old && old != id )
            {
                renamed[ old ] = id;
            }

            element.SetAttributeValue( MarkupAttributes.Id, id );
            element.SetAttributeValue( MarkupAttributes.MediaType, item.MediaType.Trim() );
            element.SetAttributeValue( MarkupAttributes.Properties, item.Properties.Trim().Length == 0 ? null : string.Join( ' ', item.Properties.Split( ' ', StringSplitOptions.RemoveEmptyEntries ) ) );
        }

        foreach ( var attribute in References( package ) )
        {
            if ( renamed.TryGetValue( attribute.Value, out var id ) )
            {
                attribute.Value = id;
            }
        }

        PackageDocument.Write( book, package );
    }

    /// <summary>Package attributes that name a manifest item by ID.</summary>
    private static IEnumerable<XAttribute> References( XDocument package )
    {
        var spine = EpubFormat.PackageChildren( package, EpubElements.Spine );
        var root = package.Root!;
        var spineElement = root.Element( root.Name.Namespace + EpubElements.Spine );
        return spine.Attributes( MarkupAttributes.Idref )
            .Concat( spineElement?.Attributes( MarkupAttributes.Toc ) ?? [] )
            .Concat( Items( package ).SelectMany( item => ItemReferenceAttributes.Select( name => item.Attribute( name ) ).OfType<XAttribute>() ) )
            .Concat( EpubFormat.PackageChildren( package, EpubElements.Metadata )
                .Where( element => element.Name.LocalName == EpubElements.Meta && ( string? ) element.Attribute( MarkupAttributes.Name ) == CoverMetaName )
                .Select( element => element.Attribute( MarkupAttributes.Content ) )
                .OfType<XAttribute>() );
    }

    private static string? Problem( ManifestItem item, IReadOnlySet<string> repeated, int navigation )
    {
        var id = item.Id.Trim();
        if ( !IsName( id ) )
            return ErrorText.Format( EpubStructureErrors.ManifestIdInvalid, id );
        if ( repeated.Contains( id ) )
            return ErrorText.Format( EpubStructureErrors.ManifestIdRepeated, id );
        if ( item.MediaType.Trim().Split( '/' ) is not [ { Length: > 0 }, { Length: > 0 } ] || item.MediaType.Any( char.IsWhiteSpace ) )
            return ErrorText.Format( EpubStructureErrors.ManifestMediaTypeInvalid, item.MediaType );
        if ( HasNavigation( item ) && !string.Equals( item.MediaType.Trim(), XhtmlMediaType, StringComparison.OrdinalIgnoreCase ) )
            return EpubStructureErrors.ManifestNavigationNeedsXhtml;
        return HasNavigation( item ) && navigation > 1 ? EpubStructureErrors.ManifestNavigationRepeated : null;
    }

    private static bool IsName( string id )
    {
        try
        {
            return id.Length > 0 && XmlConvert.VerifyNCName( id ) == id;
        }
        catch ( XmlException )
        {
            return false;
        }
    }

    private static bool HasNavigation( ManifestItem item ) => NoteSemantics.HasType( item.Properties, NavigationProperty );

    private static ManifestItem Item( Book book, XElement element )
    {
        var href = ( string? ) element.Attribute( MarkupAttributes.Href ) ?? "";
        return new( ( string? ) element.Attribute( MarkupAttributes.Id ) ?? "",
            href,
            ResolvedPath( book, href ),
            ( string? ) element.Attribute( MarkupAttributes.MediaType ) ?? "",
            ( string? ) element.Attribute( MarkupAttributes.Properties ) ?? "" );
    }

    /// <summary>The book path a local manifest reference names, or null for an empty, remote or unresolvable one.</summary>
    private static string? ResolvedPath( Book book, string href )
    {
        if ( href.Length == 0 || Book.IsRemote( href ) )
            return null;
        try
        {
            return Book.ResolvePath( book.PackagePath!, href );
        }
        catch ( InvalidDataException )
        {
            return null;
        }
    }

    private static XElement[] Items( XDocument package ) => [ .. EpubFormat.PackageChildren( package, EpubElements.Manifest ) ];

    private static XDocument Package( Book book ) => book.PackagePath is null ? throw new InvalidDataException( EpubNavigationErrors.OpenAnEPUBRevisionToEditItsMetadata ) : PackageDocument.Read( book );

    private static string Text( Book book ) => Encoding.UTF8.GetString( [ .. book.Resources[ book.PackagePath! ] ] );
}
