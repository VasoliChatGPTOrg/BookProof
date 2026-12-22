using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Vipl.BookProof.StyleEngine.Localization;

namespace Vipl.BookProof.StyleEngine;

/// <summary>Selected text of one document, as the source it was selected in.</summary>
public sealed record CharacterTarget( string Path, string Source, int Anchor, int Active );

/// <summary>
/// Legacy character-style identities remain readable. New selected-text edits use the isolated direct-formatting layer
/// instead of changing the named-styles stylesheet.
/// </summary>
public static partial class CharacterStyles
{
    private const string IdPrefix = "character-";
    private const string FontClassPrefix = "bp-font-";
    private const string SizeClassPrefix = "bp-size-";
    private const string AlignmentClassPrefix = "bp-align-";
    private const int MaximumSlugLength = 40;
    /// <summary>Bytes of the value's hash that keep classes of values with the same slug apart.</summary>
    private const int DistinguishingHashBytes = 3;

    [ GeneratedRegex( "[^a-z0-9]+" ) ]
    private static partial Regex SlugSeparators();

    /// <summary>Whether a managed style is a character style rather than a paragraph style.</summary>
    public static bool Owns( NamedStyle style ) => style.Id.StartsWith( IdPrefix, StringComparison.Ordinal );

    /// <summary>Whether a class is one that a character style writes on selected text or a paragraph.</summary>
    public static bool OwnsClass( string className ) => new[] { FontClassPrefix, SizeClassPrefix, AlignmentClassPrefix }
        .Any( prefix => className.StartsWith( prefix, StringComparison.Ordinal ) );

    /// <summary>The CSS value that selects one family: a generic family as written, any other family quoted.</summary>
    public static string FamilyValue( string family ) => CssFontFamilies.IsGeneric( family ) ? family.ToLowerInvariant() : "\"" + family + "\"";

    /// <summary>The managed style that sets one character property to one value.</summary>
    public static NamedStyle For( string property, string value )
    {
        var suffix = Suffix( value );
        var className = ClassPrefix( property ) + suffix;
        return new( IdPrefix + className, property + ": " + value, null, className, new( StringComparer.Ordinal )
        {
            [ property ] = value
        } );
    }

    private static string ClassPrefix( string property ) => property switch
    {
        CssProperties.FontFamily => FontClassPrefix,
        CssProperties.FontSize => SizeClassPrefix,
        CssProperties.TextAlign => AlignmentClassPrefix,
        _ => throw new InvalidDataException( ErrorText.Format( StyleEngineErrors.UnsupportedValue, property, "" ) )
    };

    /// <summary>A readable class suffix; a value that its slug does not spell exactly adds a short hash of itself.</summary>
    private static string Suffix( string value )
    {
        var slug = SlugSeparators().Replace( value.ToLowerInvariant(), "-" ).Trim( '-' );
        if ( slug.Length > MaximumSlugLength )
        {
            slug = slug[ .. MaximumSlugLength ].TrimEnd( '-' );
        }
        if ( slug == value )
            return slug;
        var hash = Convert.ToHexStringLower( SHA256.HashData( Encoding.UTF8.GetBytes( value ) ).AsSpan( 0, DistinguishingHashBytes ) );
        return slug.Length == 0 ? hash : slug + "-" + hash;
    }
}
