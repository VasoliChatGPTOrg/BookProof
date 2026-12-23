using System.Globalization;

namespace Vipl.BookProof.Preferences;

/// <summary>
/// One interface language (#521): its BCP 47 tag, the name it gives itself, its English name, its script, and the culture
/// whose number and date formats accompany its text. Nothing here is read from the operating system, which knows neither
/// all of these languages nor the same names for them everywhere.
/// </summary>
public sealed record InterfaceLocale( string Tag, string Name, string EnglishName, InterfaceScript Script, string Formatting )
{
    /// <summary>
    /// The culture name of the satellite catalogs, <c>UiText.&lt;catalog&gt;.resx</c>. It is the tag, except where .NET would lose
    /// a part of it: a culture drops a private-use subtag, so la-x-classic and la-x-vulgar would both load the catalog la.
    /// </summary>
    public string Catalog { get; init; } = Tag;

    /// <summary>The culture the interface runs in, which finds the catalog itself or as its parent.</summary>
    public string Culture { get; init; } = "";

    /// <summary>Whether the interface runs from right to left.</summary>
    public bool RightToLeft => Script is InterfaceScript.Arabic or InterfaceScript.Hebrew or InterfaceScript.Syriac;

    /// <summary>The culture that selects this language's text, on every system and without a language pack.</summary>
    public CultureInfo InterfaceCulture => CultureInfo.GetCultureInfo( Culture.Length > 0 ? Culture : Catalog );

    /// <summary>
    /// The culture of numbers and dates: the system's own when it has the same language and script, so its regional settings stay
    /// in force, and otherwise the one the registry documents.
    /// </summary>
    public CultureInfo FormattingCulture( CultureInfo system )
    {
        var documented = CultureInfo.GetCultureInfo( Formatting );
        return system.Parent.Equals( documented.Parent ) ? system : documented;
    }

    /// <summary>Whether a search text names this language, by its own name, its English name or its tag, without regard to case and accents.</summary>
    public bool Matches( string search ) => Matches( search, Name, EnglishName, Tag );

    internal static bool Matches( string search, params ReadOnlySpan<string> names )
    {
        var text = search.Trim();
        foreach ( var name in names )
        {
            if ( CultureInfo.InvariantCulture.CompareInfo.IndexOf( name, text, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace ) >= 0 )
                return true;
        }
        return false;
    }
}

/// <summary>A language the selector lists that has no text of its own and shows the interface in another one.</summary>
public sealed record InterfaceAlias( string Tag, string Name, string EnglishName, InterfaceLocale Target )
{
    /// <summary>Whether a search text names this alias.</summary>
    public bool Matches( string search ) => InterfaceLocale.Matches( search, Name, EnglishName, Tag );
}
