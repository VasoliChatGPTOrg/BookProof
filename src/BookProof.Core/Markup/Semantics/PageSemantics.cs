using System.Xml.Linq;

namespace Vipl.BookProof.Core.Markup;

/// <summary>Printed-page semantics shared by inspection, projection and source editing.</summary>
public static class PageSemantics
{
    public const string Type = "pagebreak";
    public const string Role = "doc-pagebreak";

    /// <summary>
    /// The EPUB and DPUB-ARIA page-break semantics of a new marker, declaring the EPUB namespace on the marker itself; shared with the
    /// page-break markers of a reference export (#608).
    /// </summary>
    public static XAttribute[] Attributes() =>
    [
        new( XNamespace.Xmlns + "epub", XmlNamespaces.Epub ),
        new( XName.Get( MarkupAttributes.Type, XmlNamespaces.Epub ), Type ),
        new( MarkupAttributes.Role, Role )
    ];

    public static bool IsMarker( string? types, string? roles ) => NoteSemantics.HasType( types, Type ) || NoteSemantics.HasType( roles, Role );
}
