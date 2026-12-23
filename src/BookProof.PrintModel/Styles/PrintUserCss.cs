namespace Vipl.BookProof.PrintModel;

/// <summary>
/// How the settings of a print profile are written for the engine's user stylesheet. The cascade gives the precedence the
/// settings need. An important declaration there wins over every declaration of the book, its important ones included. A
/// normal one stands before the rules of the book, which win over it where they are at least as specific: a default of an
/// element therefore has no specificity, so that a rule for all elements (<c>*</c>) wins over it too. The default of the
/// root element keeps its own, because it is what the text inherits and what a relative value in such a rule
/// (<c>* { font-size: 100% }</c>) is relative to.
/// </summary>
public static class PrintUserCss
{
    /// <summary>The root element, where a default that the text inherits is declared so that the book wins by cascade and by inheritance.</summary>
    internal const string Root = HtmlTags.Html;

    /// <summary>The body and the paragraph element: where an override of a property that the body text inherits is declared.</summary>
    public const string BodyText = HtmlTags.Body + ", " + HtmlTags.Paragraph;

    public const string Paragraph = HtmlTags.Paragraph;

    private const string Important = " !important";

    /// <summary>The setting as the profile, the book's CSS or the default decides it.</summary>
    public static ResolvedPrintSetting Resolve( PrintProfile profile, PrintAuthorStyle author, string key ) =>
        PrintSettingResolver.Resolve( profile, PrintSettingRegistry.Find( key )!, author );

    /// <summary>
    /// Declares a setting only where the profile states it, as an override of the book. What the book states and what
    /// the engine does without a declaration need none.
    /// </summary>
    public static void Override( List<string> rules, PrintProfile profile, PrintAuthorStyle author, string key, string selector, string property, Func<PrintSettingValue, string> css )
    {
        var resolved = Resolve( profile, author, key );
        if ( resolved.Origin == PrintSettingOrigin.Profile )
        {
            rules.Add( Rule( selector, property, css( resolved.Value ), true ) );
        }
    }

    /// <summary>One rule with one declaration: an override is important, a default yields to every rule of the book.</summary>
    public static string Rule( string selector, string property, string value, bool overridesBook )
    {
        if ( overridesBook )
            return $"{selector} {{ {property}: {value}{Important} }}";

        var yielding = selector == Root ? Root : $":where({selector})";
        return $"{yielding} {{ {property}: {value} }}";
    }
}
