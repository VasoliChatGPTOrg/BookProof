namespace Vipl.BookProof.PrintModel;

/// <summary>
/// How the settings of a print profile are written for the engine's user stylesheet. The cascade gives the precedence the
/// settings need: an important user declaration wins over every declaration of the book, and a normal user declaration
/// loses to every declaration of the book.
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

    /// <summary>One rule with one declaration; an override is important, a default is not.</summary>
    public static string Rule( string selector, string property, string value, bool overridesBook ) => $"{selector} {{ {property}: {value}{( overridesBook ? Important : "" )} }}";
}
