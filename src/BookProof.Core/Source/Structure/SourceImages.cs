using System.Globalization;

namespace BookProof.Core;

public sealed record ImageEdit( string Path, string AlternativeText, int? Width = null, int? Height = null, string Description = "" );

public sealed record SourceImageTarget( bool Existing, string Reference, string AlternativeText, string Width, string Height, string Description );

/// <summary>Image source commands preserve author attributes, inline structure and exact surrounding XHTML.</summary>
public static class SourceImages
{
    public static SourceImageTarget Describe( string source, int anchor, int active, CancellationToken ct = default )
    {
        var image = At( SourceStructure.ReadRange( source, anchor, active, ct ), anchor, active );
        return image is null ? new( false, "", "", "", "", "" ) : new( true,
            image.Attribute( MarkupAttributes.Src, "" ) ?? "",
            image.Attribute( MarkupAttributes.Alt, "" ) ?? "",
            image.Attribute( MarkupAttributes.Width, "" ) ?? "",
            image.Attribute( MarkupAttributes.Height, "" ) ?? "",
            image.Attribute( MarkupAttributes.Title, "" ) ?? "" );
    }

    public static SourceStructureResult Apply( string source, int anchor, int active, ImageEdit edit, BookResource resource, string path, ValidationProfile profile, CancellationToken ct = default )
    {
        var elements = SourceStructure.ReadRange( source, anchor, active, ct );
        var image = At( elements, anchor, active );
        var attributes = Attributes( edit, resource, path, profile );
        if ( elements.Any( SourceNavigation.DeclaresBase ) )
        {
            throw new InvalidDataException( ErrorText.ThisSourceDeclaresABaseURIUseBookTo );
        }
        if ( image is not null )
        {
            var changes = attributes.Select( attribute => SourceAttributes.Set( source, image, attribute.Key, attribute.Value, ErrorText.UpdateSourceImage ) ).OfType<SourceCleanupChange>();
            var preview = SourceCleanupPreview.Apply( source, changes, ct );
            return new( preview.After, preview.MapOffset( anchor ), preview.MapOffset( active ) );
        }
        var parent = SourceStructure.PhrasingParent( elements, anchor, active, ErrorText.PlaceImageCaretOrSelectImage );
        var prefix = parent.Name[ .. ( parent.Name.IndexOf( ':' ) + 1 ) ];
        var tag = "<" + prefix + HtmlTags.Image + " " + string.Join( " ", attributes.Where( attribute => attribute.Value is not null )
            .Select( attribute => SourceAttributes.Assignment( attribute.Key, attribute.Value! ) ) ) + "/>";
        var updated = SourceText.ApplyEdits( source, [ ( anchor, 0, tag ) ], ct );
        return new( updated, anchor, active );
    }

    internal static SourceStructureResult Remove( Book book, string path, int anchor, int active, CancellationToken ct )
    {
        var source = book.GetDocumentSource( path );
        var image = At( SourceStructure.ReadRange( source, anchor, active, ct ), anchor, active )
            ?? throw new InvalidDataException( ErrorText.PlaceImageCaretOrSelectImage );
        if ( image.Id is { Length: > 0 } id )
        {
            ElementAttributes.RequireUnreferencedId( book, path, id, ct );
        }
        var updated = SourceText.ApplyEdits( source, [ ( image.Start, image.End - image.Start, "" ) ], ct );
        return new( updated, image.Start, image.Start );
    }

    private static Dictionary<string, string?> Attributes( ImageEdit edit, BookResource resource, string path, ValidationProfile profile )
    {
        profile.ValidateConfiguration();
        if ( resource.Group != ResourceGroup.Images || resource.Path != edit.Path || Book.NormalizePath( edit.Path ) != edit.Path )
        {
            throw new InvalidDataException( ErrorText.ChooseAnImageInThisBook );
        }
        if ( edit.Width is <= 0 || edit.Height is <= 0 )
        {
            throw new InvalidDataException( ErrorText.ImageDimensionsMustBePositive );
        }
        Dictionary<string, string?> attributes = new()
        {
            [ MarkupAttributes.Src ] = SourceNavigation.Relative( path, edit.Path ),
            [ MarkupAttributes.Alt ] = edit.AlternativeText,
            [ MarkupAttributes.Width ] = edit.Width?.ToString( CultureInfo.InvariantCulture ),
            [ MarkupAttributes.Height ] = edit.Height?.ToString( CultureInfo.InvariantCulture ),
            [ MarkupAttributes.Title ] = edit.Description.Length == 0 ? null : edit.Description
        };
        if ( !profile.AllowedElements.Contains( HtmlTags.Image ) || attributes.Any( attribute => attribute.Value is not null && !profile.AllowedAttributes.Contains( attribute.Key ) ) )
        {
            throw new InvalidDataException( ErrorText.ActiveProfileDisallowsImage );
        }
        return attributes;
    }

    private static SourceElement? At( SourceElement[] elements, int anchor, int active ) => SourceXml.At( elements.Where( element =>
        element.InBody && element.Namespace == XmlNamespaces.Xhtml && element.Local == HtmlTags.Image ), anchor, active );
}
