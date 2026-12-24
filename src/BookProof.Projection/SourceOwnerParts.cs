using AngleSharp.Dom;
// Owner identity includes the declaring depth and kind, even when two values match.
using SourceOwnerPart = ( int Level, Vipl.BookProof.Projection.SourceOwnerPartKind Kind, string Value );

namespace Vipl.BookProof.Projection;

internal enum SourceOwnerPartKind
{
    Element, Class, Style, Role, Language, XmlLanguage, Link
}

/// <summary>Captures only declared style or semantic owners. Empty wrappers and their depth have no effect.</summary>
internal static class SourceOwnerParts
{
    internal static IEnumerable<SourceOwnerPart> Styles( IElement? element ) => Read( element, true );

    internal static IEnumerable<SourceOwnerPart> Semantics( IElement? element ) => Read( element, false );

    private static IEnumerable<SourceOwnerPart> Read( IElement? element, bool style )
    {
        var level = 0;
        while ( element is not null )
        {
            var values = style ? StyleValues( element, level ) : SemanticValues( element, level );
            var present = false;
            foreach ( var value in values.Where( part => part.Value.Length > 0 ) )
            {
                present = true;
                yield return value;
            }

            if ( present )
            {
                level ++;
            }

            element = element.ParentElement;
        }
    }

    private static IEnumerable<SourceOwnerPart> StyleValues( IElement element, int level ) =>
    [
        ( level, SourceOwnerPartKind.Class, string.Join( " ", element.ClassList.Order( StringComparer.Ordinal ) ) ),
        ( level, SourceOwnerPartKind.Style, element.GetAttribute( MarkupAttributes.Style ) ?? "" )
    ];

    private static IEnumerable<SourceOwnerPart> SemanticValues( IElement element, int level ) =>
    [
        ( level, SourceOwnerPartKind.Element, element.NamespaceUri == XmlNamespaces.Xhtml && HtmlGrammar.SemanticTextRoles.Contains( element.LocalName ) ? element.LocalName : "" ),
        ( level, SourceOwnerPartKind.Role, element.GetAttribute( MarkupAttributes.Role ) ?? "" ),
        ( level, SourceOwnerPartKind.Language, element.GetAttribute( MarkupAttributes.Lang ) ?? "" ),
        ( level, SourceOwnerPartKind.XmlLanguage, element.GetAttribute( MarkupAttributes.XmlLang ) ?? "" ),
        ( level, SourceOwnerPartKind.Link, element.LocalName == HtmlTags.Anchor ? element.GetAttribute( MarkupAttributes.Href ) ?? "" : "" )
    ];
}
