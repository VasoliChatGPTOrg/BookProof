using System.Globalization;
using System.Resources;
using System.Runtime.CompilerServices;

namespace Vipl.BookProof.App.Localization;

internal static partial class UiText
{
    internal static ResourceManager Resources { get; } = new( "Vipl.BookProof.App.Localization.UiText", typeof( UiText ).Assembly );

    private static string Get( [ CallerMemberName ] string key = "" ) => Lookup( key );

    private static EditionText Edition { get; } = new( () => FullStudioModules.Modules );

    internal static string Lookup( string key ) => Resources.GetString( key, CultureInfo.CurrentUICulture ) ?? Edition.Lookup( key );

    /// <summary>Formats a catalog template, presenting domain enums by their localized captions instead of invariant names.</summary>
    internal static string Format( string template, params object?[] arguments ) => string.Format( CultureInfo.CurrentCulture, template, [ .. arguments.Select( Present ) ] );

    internal static string Caption( BookSide side ) => side == BookSide.Original ? ControlsText.Original : ControlsText.Revision;

    private static string Caption( EditorView view ) => view switch
    {
        EditorView.Code => DocumentSurfacesText.Code,
        EditorView.Split => DocumentSurfacesText.Split,
        _ => DocumentSurfacesText.Design
    };

    internal static string Caption( AppearancePreference preference ) => preference switch
    {
        AppearancePreference.Light => ControlsText.Light,
        AppearancePreference.Dark => ControlsText.Dark,
        AppearancePreference.Graphite => ShellText.Graphite,
        AppearancePreference.WarmLight => ShellText.WarmLight,
        _ => ShellText.System
    };

    /// <summary>A language's name in that language, so a reader can find their own language in any interface language.</summary>
    private static string Caption( InterfaceLanguage language ) => language switch
    {
        InterfaceLanguage.English => ShellText.EnglishLanguageName,
        InterfaceLanguage.Serbian => ShellText.SerbianLanguageName,
        InterfaceLanguage.SerbianCyrillic => ShellText.SerbianCyrillicLanguageName,
        _ => ShellText.System
    };

    private static object? Present( object? argument ) => argument switch
    {
        BookSide side => Caption( side ),
        EditorView view => Caption( view ),
        ChangeKind kind => ChangeTypeText.Caption( kind ),
        AppearancePreference preference => Caption( preference ),
        InterfaceLanguage language => Caption( language ),
        ValidationRuleFamily family => FindingCaptions.Caption( family ),
        _ => argument
    };
}
