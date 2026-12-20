using System.Text.RegularExpressions;
using AngleSharp.Dom;

namespace Vipl.BookProof.DocumentSurfaces;

/// <summary>
/// Tells text that carries direct formatting from text that only inherits named styles: a style attribute or a generated direct
/// formatting class on the text's own element or any element up to its block. Named style classes are not direct formatting.
/// </summary>
public static partial class DirectFormattingMarks
{
    public static bool IsDirect( IText text, IElement block )
    {
        for ( var element = text.ParentElement; element is not null; element = element.ParentElement )
        {
            if ( Formats( element ) )
                return true;
            if ( ReferenceEquals( element, block ) )
                return false;
        }

        return false;
    }

    /// <summary>Whether the element itself formats its content directly.</summary>
    private static bool Formats( IElement element ) => !string.IsNullOrWhiteSpace( element.GetAttribute( MarkupAttributes.Style ) )
        || ( element.GetAttribute( MarkupAttributes.Class ) ?? "" ).Split( ( char[]? ) null, StringSplitOptions.RemoveEmptyEntries ).Any( DirectClass().IsMatch );

    // Generated direct formatting classes share a per-book namespace; named styles use their own class names.
    [ GeneratedRegex( "^bp-d-[0-9a-f]{8}(-[0-9]+)?$", RegexOptions.CultureInvariant ) ]
    private static partial Regex DirectClass();
}
