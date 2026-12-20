using System.Globalization;

namespace Vipl.BookProof.Typography;

/// <summary>The dash and hyphen characters an author can insert explicitly; nothing is normalized implicitly.</summary>
public static class SourceDashes
{
    public const string HyphenMinus = "\u002D";
    public const string Hyphen = "\u2010";
    public const string NonbreakingHyphen = "\u2011";
    public const string FigureDash = "\u2012";
    public const string EnDash = "\u2013";
    public const string EmDash = "\u2014";
    public const string HorizontalBar = "\u2015";
    public const string Minus = "\u2212";
    public const string SoftHyphen = "\u00AD";

    /// <summary>The Unicode notation of a single character, for example U+2014.</summary>
    public static string CodePoint( string character ) => "U+" + char.ConvertToUtf32( character, 0 ).ToString( "X4", CultureInfo.InvariantCulture );
}
