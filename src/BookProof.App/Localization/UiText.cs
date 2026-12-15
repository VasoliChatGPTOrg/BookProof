using System.Globalization;
using System.Resources;
using System.Runtime.CompilerServices;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.App.Localization;

internal static partial class UiText
{
    internal static ResourceManager Resources { get; } = new( "Vipl.BookProof.App.Localization.UiText", typeof( UiText ).Assembly );

    private static string Get( [ CallerMemberName ] string key = "" ) => Lookup( key );

    /// <summary>
    /// The catalogs of the installed modules that own their interface text (#649). They are collected on the first key
    /// the application's catalog lacks, so that creating a module may itself read interface text.
    /// </summary>
    private static ImmutableArray<ResourceManager> ModuleCatalogs => field.IsDefault
        ? field = [ .. FullStudioModules.Modules.OfType<ILocalizedModule>().Select( module => module.Texts ) ]
        : field;

    /// <summary>
    /// Reads an entry whose key is chosen at run time, such as a palette name, in the current interface language.
    /// A command table or a ribbon may name an entry that the shared controls or its owning module keep, so their catalogs
    /// follow the application's.
    /// </summary>
    internal static string Lookup( string key ) => Resources.GetString( key, CultureInfo.CurrentUICulture )
        ?? ControlsText.Resources.GetString( key, CultureInfo.CurrentUICulture )
        ?? ModuleCatalogs.Select( catalog => catalog.GetString( key, CultureInfo.CurrentUICulture ) ).FirstOrDefault( text => text is not null )
        ?? throw new MissingManifestResourceException( key );

    /// <summary>Formats a catalog template, presenting domain enums by their localized captions instead of invariant names.</summary>
    internal static string Format( string template, params object?[] arguments ) => string.Format( CultureInfo.CurrentCulture, template, [ .. arguments.Select( Present ) ] );

    internal static string Caption( BookSide side ) => side == BookSide.Original ? ControlsText.Original : ControlsText.Revision;

    internal static string Caption( AccessibilityRule rule ) => rule switch
    {
        AccessibilityRule.MissingBookLanguage => AccessibilityMissingBookLanguage,
        AccessibilityRule.MissingDocumentLanguage => AccessibilityMissingDocumentLanguage,
        AccessibilityRule.ImageWithoutAlternative => AccessibilityImageWithoutAlternative,
        AccessibilityRule.SvgWithoutName => AccessibilitySvgWithoutName,
        AccessibilityRule.EmptyHeading => AccessibilityEmptyHeading,
        AccessibilityRule.SkippedHeadingLevel => AccessibilitySkippedHeadingLevel,
        AccessibilityRule.DuplicateHeading => AccessibilityDuplicateHeading,
        AccessibilityRule.LinkWithoutText => AccessibilityLinkWithoutText,
        _ => AccessibilityTableWithoutHeaders
    };

    private static string Caption( EditorView view ) => view switch
    {
        EditorView.Code => Code,
        EditorView.Split => Split,
        _ => Design
    };

    internal static string Caption( ChangeKind kind ) => kind switch
    {
        ChangeKind.Added => ChangeAdded,
        ChangeKind.Removed => ChangeRemoved,
        _ => ChangeChanged
    };

    internal static string Caption( AppearancePreference preference ) => preference switch
    {
        AppearancePreference.Light => Light,
        AppearancePreference.Dark => Dark,
        AppearancePreference.Graphite => Graphite,
        AppearancePreference.WarmLight => WarmLight,
        _ => System
    };

    internal static string Caption( ValidationRuleFamily family ) => family switch
    {
        ValidationRuleFamily.LinksAndIds => ValidationFamilyLinksAndIds,
        ValidationRuleFamily.Css => ValidationFamilyCss,
        ValidationRuleFamily.Notes => ValidationFamilyNotes,
        ValidationRuleFamily.Pages => ValidationFamilyPages,
        ValidationRuleFamily.Package => ValidationFamilyPackage,
        ValidationRuleFamily.Markup => ValidationFamilyMarkup,
        ValidationRuleFamily.OriginalAudit => ValidationFamilyOriginalAudit,
        _ => ValidationFamilyOther
    };

    /// <summary>A language's name in that language, so a reader can find their own language in any interface language.</summary>
    private static string Caption( InterfaceLanguage language ) => language switch
    {
        InterfaceLanguage.English => EnglishLanguageName,
        InterfaceLanguage.Serbian => SerbianLanguageName,
        InterfaceLanguage.SerbianCyrillic => SerbianCyrillicLanguageName,
        _ => System
    };

    private static object? Present( object? argument ) => argument switch
    {
        BookSide side => Caption( side ),
        EditorView view => Caption( view ),
        ChangeKind kind => Caption( kind ),
        AppearancePreference preference => Caption( preference ),
        InterfaceLanguage language => Caption( language ),
        ValidationRuleFamily family => Caption( family ),
        _ => argument
    };
}
