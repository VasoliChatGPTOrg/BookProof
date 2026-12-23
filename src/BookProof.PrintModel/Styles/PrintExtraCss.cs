using System.Collections.Frozen;
using System.Text;

namespace Vipl.BookProof.PrintModel;

/// <summary>Why a part of a profile's print-only CSS takes no part in the print.</summary>
public enum PrintStyleProblemKind
{
    /// <summary>A block, string, comment or parenthesis does not close; none of the CSS is used.</summary>
    NotClosed,

    /// <summary>The CSS is longer than a profile holds; none of it is used.</summary>
    TooLong,

    /// <summary>An <c>@import</c> would load another stylesheet.</summary>
    Import,

    /// <summary>An at-rule the print-only CSS does not take, such as <c>@font-face</c>.</summary>
    UnsupportedRule,

    /// <summary>A value names a resource with <c>url()</c> or another loading function.</summary>
    Resource,

    /// <summary>A declaration would run script or uses an escape that could hide one.</summary>
    Script
}

/// <summary>One part of the print-only CSS that takes no part, with its line and the localized reason.</summary>
public sealed record PrintStyleProblem( PrintStyleProblemKind Kind, int Line, string Message );

/// <summary>
/// A profile's print-only CSS (<c>extraCss</c>, #450) as the print may use it: style rules, <c>@media</c>,
/// <c>@supports</c> and <c>@page</c>, applied after the book's own stylesheets. It never loads or runs anything: an
/// <c>@import</c>, any other at-rule, and every declaration that names a resource (<c>url()</c>, <c>image-set()</c>,
/// <c>src()</c>), that would run script (<c>expression()</c>, <c>javascript:</c>, <c>behavior</c>,
/// <c>-moz-binding</c>) or that uses a backslash escape outside a string is taken out and reported with its line;
/// everything else is used exactly as written. CSS that does not close is not used at all, since what it would style
/// cannot be told. It is the last word of the profile: an important declaration wins over the values the profile states
/// with its settings too, for which <see cref="StyleRules"/> stand behind them.
/// </summary>
public sealed record PrintExtraCss( string Css, ImmutableArray<PrintStyleProblem> Problems )
{
    /// <summary>The key of the setting that holds the print-only CSS.</summary>
    public const string SettingKey = "extraCss";

    private const string ImportRule = "import";

    /// <summary>The at-rules the print-only CSS may hold.</summary>
    private static readonly FrozenSet<string> SupportedRules = FrozenSet.Create( StringComparer.Ordinal, "media", "supports", "page" );

    /// <summary>The margin boxes of a page rule, which stand inside <c>@page</c>.</summary>
    private const string PageRule = "page";

    private static readonly ImmutableArray<string> ResourceFunctions = [ "url(", "image-set(", "-webkit-image-set(", "src(", "image(", "element(" ];

    private static readonly ImmutableArray<string> ScriptMarks = [ "expression(", "javascript:", "vbscript:" ];

    private static readonly FrozenSet<string> ScriptProperties = FrozenSet.Create( StringComparer.Ordinal, "behavior", "-moz-binding" );

    /// <summary>No print-only CSS.</summary>
    public static PrintExtraCss None { get; } = new( "", [] );

    /// <summary>The CSS without its page rules, which do not change the sheet and the margins the print works with.</summary>
    public string StyleRules => CssSource.Stylesheet( Css ).AtRules
        .Where( rule => rule.Name == PageRule )
        .OrderByDescending( rule => rule.Start )
        .Aggregate( Css, static ( css, rule ) => css.Remove( rule.Start, rule.End - rule.Start ) );

    /// <summary>The print-only CSS a profile states.</summary>
    public static PrintExtraCss Read( PrintProfile profile )
    {
        ArgumentNullException.ThrowIfNull( profile );
        return Read( PrintProfiles.Value( profile, SettingKey ).Text );
    }

    public static PrintExtraCss Read( string css )
    {
        ArgumentNullException.ThrowIfNull( css );
        if ( css.Trim().Length == 0 )
            return None;
        if ( css.Length > PrintSettingDefinition.MaximumTextLength )
            return new( "", [ new( PrintStyleProblemKind.TooLong, 1, ErrorText.Format( PrintModelText.PrintOnlyCssTooLong, PrintSettingDefinition.MaximumTextLength ) ) ] );
        var source = CssSource.Stylesheet( css );
        if ( !source.Balanced )
            return new( "", [ new( PrintStyleProblemKind.NotClosed, 1, PrintModelText.PrintOnlyCssNotClosed ) ] );

        var atRules = source.AtRules;
        List<( int Start, int End, PrintStyleProblem Problem )> refused =
        [
            .. Enumerable.Range( 0, atRules.Length )
                .Where( rule => !Supported( atRules, rule ) )
                .Select( rule => RefusedRule( atRules[ rule ], source.LineOf( atRules[ rule ].Start ) ) )
        ];

        foreach ( var declaration in source.Declarations )
        {
            if ( Refusal( css, declaration ) is not { } kind )
                continue;
            var line = source.LineOf( declaration.Start );
            refused.Add( ( declaration.Start, declaration.End, new( kind, line,
                ErrorText.Format( kind == PrintStyleProblemKind.Resource ? PrintModelText.PrintOnlyCssResourceRefused : PrintModelText.PrintOnlyCssScriptRefused, line, declaration.Property ) ) ) );
        }

        // A refused rule takes what stands in it along, so a part inside a refused part is neither cut twice nor reported.
        var outer = refused
            .Where( part => !refused.Any( other => other != part && other.Start <= part.Start && part.End <= other.End && ( other.Start, other.End ) != ( part.Start, part.End ) ) )
            .OrderBy( part => part.Start )
            .ToArray();
        var kept = new StringBuilder( css );
        foreach ( var part in outer.Reverse() )
        {
            kept.Remove( part.Start, part.End - part.Start );
        }

        return new( kept.ToString(), [ .. outer.Select( part => part.Problem ) ] );
    }

    /// <summary>Whether an at-rule is one the print-only CSS takes: a supported rule, or a margin box inside a page rule.</summary>
    private static bool Supported( ImmutableArray<CssSourceAtRule> atRules, int rule )
    {
        var atRule = atRules[ rule ];
        return SupportedRules.Contains( atRule.Name ) || ( atRule.Parent >= 0 && atRules[ atRule.Parent ].Name == PageRule && !atRule.Name.Contains( '\\' ) && atRule.Name != ImportRule );
    }

    /// <summary>The part an at-rule the print-only CSS does not take stands in, with the problem that reports it on its line.</summary>
    private static ( int Start, int End, PrintStyleProblem Problem ) RefusedRule( CssSourceAtRule atRule, int line ) => ( atRule.Start, atRule.End, atRule.Name == ImportRule
        ? new( PrintStyleProblemKind.Import, line, ErrorText.Format( PrintModelText.PrintOnlyCssImportRefused, line ) )
        : new( PrintStyleProblemKind.UnsupportedRule, line, ErrorText.Format( PrintModelText.PrintOnlyCssRuleNotSupported, line, "@" + atRule.Name ) ) );

    /// <summary>Why a declaration is taken out, or null when it loads and runs nothing.</summary>
    private static PrintStyleProblemKind? Refusal( string css, CssSourceDeclaration declaration )
    {
        var value = Unquoted( css[ declaration.ValueStart .. declaration.ValueEnd ] ).ToLowerInvariant();
        var property = declaration.Property.ToLowerInvariant();
        if ( ScriptProperties.Contains( property ) || property.Contains( '\\' ) || value.Contains( '\\' ) || ScriptMarks.Any( mark => value.Contains( mark, StringComparison.Ordinal ) ) )
            return PrintStyleProblemKind.Script;
        return ResourceFunctions.Any( function => value.Contains( function, StringComparison.Ordinal ) ) ? PrintStyleProblemKind.Resource : null;
    }

    /// <summary>A value without its comments and without the contents of its strings, so that only what CSS would act on is tested.</summary>
    private static string Unquoted( string value )
    {
        var result = new StringBuilder( value.Length );
        for ( var index = 0; index < value.Length; index ++ )
        {
            var character = value[ index ];
            switch ( character )
            {
                case '/' when index + 1 < value.Length && value[ index + 1 ] == '*':
                    var close = value.IndexOf( "*/", index + 2, StringComparison.Ordinal );
                    index = close < 0 ? value.Length : close + 1;
                    break;

                case '"' or '\'':
                    index ++;
                    while ( index < value.Length && value[ index ] != character )
                    {
                        index += value[ index ] == '\\' ? 2 : 1;
                    }

                    result.Append( character ).Append( character );
                    break;

                default:
                    if ( !char.IsWhiteSpace( character ) )
                    {
                        result.Append( character );
                    }

                    break;
            }
        }

        return result.ToString();
    }
}
