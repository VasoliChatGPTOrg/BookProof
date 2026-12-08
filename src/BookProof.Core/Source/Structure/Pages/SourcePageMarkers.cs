using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace Vipl.BookProof.Core;

public sealed record PageMarkerEdit( string Label, string Id );

public sealed record SourcePageMarkerTarget( bool Existing, string Label, string Id, string Name = HtmlTags.Span );

/// <summary>Edits marker metadata without changing text, whitespace or inline owners around it.</summary>
public static class SourcePageMarkers
{
    public static SourcePageMarkerTarget Describe( string source, int anchor, int active, CancellationToken ct = default )
    {
        var elements = SourceStructure.ReadRange( source, anchor, active, ct );
        var marker = At( elements, anchor, active );
        if ( marker is null )
        {
            var ids = elements.Select( element => element.Id ).OfType<string>().ToHashSet( StringComparer.Ordinal );
            var ordinal = 1;
            string id;
            do
            {
                id = "bookproof-page-" + ordinal.ToString( CultureInfo.InvariantCulture );
                ordinal ++;
            } while ( ids.Contains( id ) );
            return new( false, ( elements.Count( IsMarker ) + 1 ).ToString( CultureInfo.InvariantCulture ), id );
        }
        using var model = new DesignDocument( source );
        var element = model.Document.All.SingleOrDefault( node => node.SourceReference?.Position.Index == marker.Start )
            ?? throw new InvalidDataException( ErrorText.TheSourceSelectionIsOutOfDate );
        return new( true, Semantics.PageLabel( element ), marker.Id ?? "", marker.Local );
    }

    public static SourceStructureResult Apply( string source, int anchor, int active, PageMarkerEdit edit, ValidationProfile profile, CancellationToken ct = default )
    {
        var elements = SourceStructure.ReadRange( source, anchor, active, ct );
        var marker = At( elements, anchor, active );
        Validate( elements, marker, edit, profile );
        string updated;
        if ( marker is not null )
        {
            var changes = new[]
            {
                SourceAttributes.Set( source, marker, MarkupAttributes.Id, edit.Id, ErrorText.EditPageMarker ),
                SourceAttributes.Set( source, marker, MarkupAttributes.AriaLabel, edit.Label, ErrorText.EditPageMarker )
            }.OfType<SourceCleanupChange>().OrderBy( change => change.Start );
            updated = SourceText.ApplyEdits( source, changes.Select( change => ( change.Start, change.Length, change.After ) ), ct );
        }
        else
        {
            SourceStructure.PhrasingParent( elements, anchor, active, ErrorText.PageMarkerCaretRequired );
            // Explicit closing tags keep HTML parsers from treating following letters as marker content.
            var span = new XElement( XName.Get( HtmlTags.Span, XmlNamespaces.Xhtml ),
                PageBreakSemantics(),
                new XAttribute( MarkupAttributes.Id, edit.Id ),
                new XAttribute( MarkupAttributes.AriaLabel, edit.Label ),
                new XText( "" ) );
            updated = SourceText.ApplyEdits( source, [ ( anchor, 0, span.ToString( SaveOptions.DisableFormatting ) ) ], ct );
        }
        return Select( updated, edit.Id, anchor > active, ct );
    }

    /// <summary>
    /// The EPUB and DPUB-ARIA page-break semantics of a new marker, declaring the EPUB namespace on the marker itself; shared with the
    /// page-break markers of a reference export (#608).
    /// </summary>
    internal static XAttribute[] PageBreakSemantics() =>
    [
        new( XNamespace.Xmlns + "epub", XmlNamespaces.Epub ),
        new( XName.Get( MarkupAttributes.Type, XmlNamespaces.Epub ), PageSemantics.Type ),
        new( MarkupAttributes.Role, PageSemantics.Role )
    ];

    internal static SourceStructureResult Select( string source, string id, bool backward, CancellationToken ct )
    {
        var marker = SourceXml.Read( source, ct ).Single( element => element.Id == id );
        return new( source, backward ? marker.End : marker.Start, backward ? marker.Start : marker.End );
    }

    internal static bool IsMarker( SourceElement element ) => element.IsPageMarker;

    private static SourceElement? At( SourceElement[] elements, int anchor, int active ) => SourceXml.At( elements.Where( IsMarker ), anchor, active );

    private static void Validate( SourceElement[] elements, SourceElement? marker, PageMarkerEdit edit, ValidationProfile profile )
    {
        profile.ValidateConfiguration();
        if ( string.IsNullOrWhiteSpace( edit.Label ) )
        {
            throw new InvalidDataException( ErrorText.PageMarkerLabelRequired );
        }
        try
        {
            XmlConvert.VerifyNCName( edit.Id );
        }
        catch ( XmlException error )
        {
            throw new InvalidDataException( ErrorText.PageMarkerIdInvalid, error );
        }
        if ( elements.Any( element => element.Id == edit.Id && element != marker ) || marker?.Id is { Length: > 0 } current && elements.Count( element => element.Id == current ) != 1 )
        {
            throw new InvalidDataException( ErrorText.PageMarkerIdDuplicate );
        }
        if ( !Allows( profile, new( marker is not null, edit.Label, edit.Id, marker?.Local ?? HtmlTags.Span ) ) )
        {
            throw new InvalidDataException( ErrorText.ProfileDisallowsPageMarker );
        }
    }

    public static bool Allows( ValidationProfile profile, SourcePageMarkerTarget target )
    {
        string[] attributes = target.Existing ? [ MarkupAttributes.Id, MarkupAttributes.AriaLabel ] :
            [ MarkupAttributes.Id, MarkupAttributes.AriaLabel, MarkupAttributes.Role, MarkupAttributes.EpubType, MarkupAttributes.XmlnsEpub ];
        return profile.AllowedElements.Contains( target.Name ) && attributes.All( profile.AllowedAttributes.Contains );
    }
}
