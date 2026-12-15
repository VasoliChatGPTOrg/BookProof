using System.Globalization;

namespace Vipl.BookProof.Print;

/// <summary>
/// The text columns of a print profile as CSS for the print engine (#588). The engine lays a multi-column container out
/// in real columns that continue from page to page, so a column count the profile states is a declaration on each
/// document of the book, not on the pages the print generates around them:
/// <list type="bullet">
/// <item>Where the profile states the count, every document of the book is laid out in that many columns, one column
/// being an ordinary flow, and the root and body are in none, so that the book's outer columns do not apply around the
/// stated ones and the pages the print generates outside the documents stay in one column. The gap between the columns is
/// the one the profile, the book or the default states.</item>
/// <item>Where the profile states only the gap, it replaces the gap of the book's root or body columns.</item>
/// <item>Where it states neither, the book's CSS decides, and without it the text is one column.</item>
/// </list>
/// Nothing here changes the text: the columns exist only on the laid-out page.
/// </summary>
public sealed record PrintColumnStyle( int Columns, string Css )
{
    private const string ColumnsKey = "columns", ColumnGapKey = "columnGap";

    /// <summary>The unit the gap setting is kept in, which is also its CSS unit.</summary>
    private const string GapUnit = "mm";

    /// <summary>The settings read here, by key.</summary>
    public static ImmutableArray<string> SettingKeys { get; } = [ ColumnsKey, ColumnGapKey ];

    /// <summary>Inline declarations for the generated root and body, so outer columns cannot wrap a stated count.</summary>
    public static string OuterDeclaration( PrintProfile profile )
    {
        if ( profile.Values.ContainsKey( ColumnsKey ) )
            return $"{CssProperties.Columns}: {CssVocabulary.Auto} !important";

        return profile.Values.TryGetValue( ColumnGapKey, out var gap )
            ? $"{CssProperties.ColumnGap}: {CssGap( gap )} !important"
            : "";
    }

    /// <summary>
    /// The column style of a profile for a book whose CSS states what <paramref name="author"/> holds; <paramref name="documents"/>
    /// selects the element each document of the book becomes in the print.
    /// </summary>
    public static PrintColumnStyle Read( PrintProfile profile, PrintAuthorStyle author, string documents )
    {
        ArgumentNullException.ThrowIfNull( profile );
        ArgumentNullException.ThrowIfNull( author );
        ArgumentException.ThrowIfNullOrWhiteSpace( documents );
        var columns = PrintUserCss.Resolve( profile, author, ColumnsKey );
        var gap = PrintUserCss.Resolve( profile, author, ColumnGapKey );
        var count = decimal.ToInt32( columns.Value.Number );
        if ( columns.Origin != PrintSettingOrigin.Profile )
            return new( count, "" );

        if ( count <= 1 )
            return new( count, PrintUserCss.Rule( documents, CssProperties.Columns, CssVocabulary.Auto, true ) );

        return new( count,
            string.Join( " ",
                PrintUserCss.Rule( documents, CssProperties.Columns, count.ToString( CultureInfo.InvariantCulture ), true ),
                PrintUserCss.Rule( documents, CssProperties.ColumnGap, CssGap( gap.Value ), true ) ) );
    }

    private static string CssGap( PrintSettingValue gap ) => gap.Number.ToString( CultureInfo.InvariantCulture ) + GapUnit;
}
