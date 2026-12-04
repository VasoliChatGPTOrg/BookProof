using AngleSharp.Dom;

namespace Vipl.BookProof.Core;

internal enum SourceOwnerPartKind
{
    Element, Class, Style, Role, Language, XmlLanguage, Link
}

/// <summary>
/// A declared owner of text, <paramref name="Level"/> declaring ancestors up. Only the value equality that compares owner sets
/// in <see cref="MatchedStructure"/> reads <paramref name="Level"/> and <paramref name="Kind"/>: the same value on another
/// wrapper, or as another kind of owner, stays a different owner.
/// </summary>
internal readonly record struct SourceOwnerPart( int Level, SourceOwnerPartKind Kind, string Value );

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
        new( level, SourceOwnerPartKind.Class, string.Join( " ", element.ClassList.Order( StringComparer.Ordinal ) ) ),
        new( level, SourceOwnerPartKind.Style, element.GetAttribute( MarkupAttributes.Style ) ?? "" )
    ];

    private static IEnumerable<SourceOwnerPart> SemanticValues( IElement element, int level ) =>
    [
        new( level, SourceOwnerPartKind.Element, element.NamespaceUri == XmlNamespaces.Xhtml && HtmlGrammar.SemanticTextRoles.Contains( element.LocalName ) ? element.LocalName : "" ),
        new( level, SourceOwnerPartKind.Role, element.GetAttribute( MarkupAttributes.Role ) ?? "" ),
        new( level, SourceOwnerPartKind.Language, element.GetAttribute( MarkupAttributes.Lang ) ?? "" ),
        new( level, SourceOwnerPartKind.XmlLanguage, element.GetAttribute( MarkupAttributes.XmlLang ) ?? "" ),
        new( level, SourceOwnerPartKind.Link, element.LocalName == HtmlTags.Anchor ? element.GetAttribute( MarkupAttributes.Href ) ?? "" : "" )
    ];
}
