using Vipl.BookProof.EpubNavigation.Localization;
using Vipl.BookProof.BookModel.Localization;
using System.Xml.Linq;

namespace Vipl.BookProof.EpubNavigation;

/// <summary>The cover image the package names and the book's images that can become the cover.</summary>
public sealed record BookCoverState( string? Path, ImmutableArray<string> Candidates );

/// <summary>
/// Names one image as the EPUB cover: the manifest item gets the <c>cover-image</c> property, which leaves every other item, and the
/// EPUB 2 <c>meta name="cover"</c> entry follows when the package has one or is EPUB 2. Image bytes and content references stay as they are,
/// so an image shared with the text keeps its other uses.
/// </summary>
public static class BookCover
{
    public const string CoverProperty = "cover-image";
    private const string CoverMetaName = "cover";
    private const string Epub2Version = "2.0";
    private const string ManifestIdStem = "bookproof-cover";
    private static readonly ImmutableHashSet<string> CoverMediaTypes = [ "image/jpeg", "image/png", "image/gif", "image/webp", "image/svg+xml" ];

    public static BookCoverState Read( Book book )
    {
        var candidates = book.Resources.Keys
            .Select( book.FindResource )
            .Where( resource => resource is { Group: ResourceGroup.Images } && CoverMediaTypes.Contains( resource.MediaType ) )
            .Select( resource => resource!.Path )
            .Order( StringComparer.Ordinal )
            .ToImmutableArray();
        if ( !book.IsEpub || book.PackagePath is not { } packagePath )
            return new( null, candidates );
        var package = PackageDocument.Read( book );
        var items = Items( package );
        var item = items.FirstOrDefault( entry => NoteSemantics.HasType( ( string? ) entry.Attribute( MarkupAttributes.Properties ), CoverProperty ) )
            ?? ( CoverMeta( package ) is { } meta ? items.FirstOrDefault( entry => ( string? ) entry.Attribute( MarkupAttributes.Id ) == ( string? ) meta.Attribute( MarkupAttributes.Content ) ) : null );
        var href = ( string? ) item?.Attribute( MarkupAttributes.Href );
        return new( href is null || Book.IsRemote( href ) ? null : Book.ResolvePath( packagePath, href ), candidates );
    }

    /// <summary>Makes the image at <paramref name="path"/> the cover, refusing a resource that is not an image of a cover media type.</summary>
    public static void Apply( Book book, string path )
    {
        if ( !book.IsEpub || book.PackagePath is null )
        {
            throw new InvalidDataException( EpubNavigationErrors.OpenAnEPUBRevisionToEditItsMetadata );
        }

        if ( book.FindResource( path ) is not { Group: ResourceGroup.Images } resource || !CoverMediaTypes.Contains( resource.MediaType ) )
        {
            throw new InvalidDataException( EpubNavigationErrors.CoverMediaTypeNotSupported );
        }

        BookAssets.Register( book, path, resource.MediaType, ManifestIdStem );
        var package = PackageDocument.Read( book );
        var items = Items( package );
        var target = items.Single( item => ( string? ) item.Attribute( MarkupAttributes.Href ) is { } href && !Book.IsRemote( href ) && Book.ResolvePath( book.PackagePath, href ) == path );
        foreach ( var item in items.Where( item => item != target ) )
        {
            SetCoverProperty( item, false );
        }

        SetCoverProperty( target, true );
        var id = ( string? ) target.Attribute( MarkupAttributes.Id ) ?? throw new InvalidDataException( BookModelErrors.ResourceCannotBeRegistered );
        var meta = CoverMeta( package );
        if ( meta is null && ( string? ) package.Root!.Attribute( MarkupAttributes.Version ) == Epub2Version )
        {
            var metadata = package.Root.Element( package.Root.Name.Namespace + EpubElements.Metadata ) ?? throw new InvalidDataException( BookModelErrors.ResourceCannotBeRegistered );
            meta = new XElement( package.Root.Name.Namespace + EpubElements.Meta, new XAttribute( MarkupAttributes.Name, CoverMetaName ) );
            metadata.Add( meta );
        }

        meta?.SetAttributeValue( MarkupAttributes.Content, id );
        PackageDocument.Write( book, package );
    }

    private static XElement[] Items( XDocument package ) => [ .. EpubFormat.PackageChildren( package, EpubElements.Manifest ) ];

    private static XElement? CoverMeta( XDocument package ) => EpubFormat.PackageChildren( package, EpubElements.Metadata )
        .FirstOrDefault( element => element.Name.LocalName == EpubElements.Meta && ( string? ) element.Attribute( MarkupAttributes.Name ) == CoverMetaName );

    private static void SetCoverProperty( XElement item, bool cover )
    {
        var tokens = ( ( string? ) item.Attribute( MarkupAttributes.Properties ) ?? "" )
            .Split( ' ', StringSplitOptions.RemoveEmptyEntries )
            .Where( token => token != CoverProperty )
            .ToList();
        if ( cover )
        {
            tokens.Add( CoverProperty );
        }

        item.SetAttributeValue( MarkupAttributes.Properties, tokens.Count == 0 ? null : string.Join( ' ', tokens ) );
    }
}
