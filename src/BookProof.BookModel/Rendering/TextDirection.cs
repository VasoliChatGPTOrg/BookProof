using System.Globalization;
using System.Xml;
using AngleSharp.Dom;

namespace Vipl.BookProof.BookModel;

/// <summary>
/// The base direction of an element's text (#618), as HTML states it: the <c>dir</c> of the element or of its nearest ancestor
/// that states one, where <c>auto</c> takes the direction of the first strong character of that element's text; without any
/// <c>dir</c>, the language its nearest <c>lang</c> or <c>xml:lang</c> names. Mixed text inside follows the Unicode
/// bidirectional algorithm of the text layout, not this rule.
/// </summary>
public static class TextDirection
{
    /// <summary>The value of <c>dir</c> for text written from right to left.</summary>
    public const string RightToLeft = "rtl";

    private const string LeftToRight = "ltr", Automatic = "auto";

    /// <summary>The primary language subtags written right to left.</summary>
    private static readonly HashSet<string> RightToLeftLanguages = [ with( StringComparer.OrdinalIgnoreCase ), "ar", "arc", "ckb", "dv", "fa", "he", "iw", "ks", "ps", "sd", "syr", "ug", "ur", "yi" ];

    public static bool IsRightToLeft( IElement element )
    {
        ArgumentNullException.ThrowIfNull( element );
        for ( var current = element; current is not null; current = current.ParentElement )
        {
            switch ( current.GetAttribute( MarkupAttributes.Direction )?.Trim().ToLowerInvariant() )
            {
                case RightToLeft:
                    return true;
                case LeftToRight:
                    return false;
                case Automatic:
                    return FirstStrongIsRightToLeft( current.TextContent );
            }
        }

        for ( var current = element; current is not null; current = current.ParentElement )
        {
            if ( ( current.GetAttribute( MarkupAttributes.Lang ) ?? current.GetAttribute( MarkupAttributes.XmlLang ) ) is { } language )
                return IsRightToLeftLanguage( language );
        }

        return false;
    }

    /// <summary>The spine attribute that orders the pages of a book (#618).</summary>
    private const string PageProgressionDirection = "page-progression-direction";

    /// <summary>
    /// Whether the book's spine states that its pages progress from right to left, so reading columns and sheets are ordered
    /// from the right. A book without a package, or with an unreadable one, progresses from the left.
    /// </summary>
    public static bool PagesProgressRightToLeft( Book? book )
    {
        if ( book?.PackagePath is null || !book.Resources.ContainsKey( book.PackagePath ) )
            return false;
        try
        {
            var package = PackageDocument.Read( book ).Root;
            var spine = package?.Element( package.Name.Namespace + EpubElements.Spine );
            return string.Equals( spine?.Attribute( PageProgressionDirection )?.Value.Trim(), RightToLeft, StringComparison.OrdinalIgnoreCase );
        }
        catch ( Exception unreadable ) when ( unreadable is XmlException or InvalidDataException )
        {
            return false;
        }
    }

    /// <summary>Whether a language tag's primary subtag is written right to left.</summary>
    public static bool IsRightToLeftLanguage( string language ) => RightToLeftLanguages.Contains( language.Trim().Split( '-', '_' )[ 0 ] );

    /// <summary>Whether the first character with a strong direction is right to left; text without one is left to right.</summary>
    public static bool FirstStrongIsRightToLeft( string text )
    {
        foreach ( var character in text.AsSpan() )
        {
            // Arabic-Indic digits, separators and combining marks can precede either script.
            // N'Ko digits, in contrast, have strong right-to-left direction.
            if ( character is >= '\u0660' and <= '\u066C' or >= '\u06F0' and <= '\u06F9' or '\u060C'
                || char.GetUnicodeCategory( character ) == UnicodeCategory.NonSpacingMark )
                continue;
            if ( character == '\u200F' || IsStrongRightToLeft( character ) )
                return true;
            if ( character == '\u200E' || char.IsLetter( character ) )
                return false;
        }

        return false;
    }

    /// <summary>Hebrew, Arabic, Syriac, Thaana, N'Ko and their presentation forms.</summary>
    private static bool IsStrongRightToLeft( char character ) => character is >= '֐' and <= 'ࣿ' or >= 'יִ' and <= '﷿' or >= 'ﹰ' and <= '﻿';
}
