using System.Globalization;

namespace BookProof.Core;

/// <summary>Book authoring themes own named-style sets; application appearance and reading preferences are unrelated.</summary>
public static class BookThemes
{
    public const int MaximumNameLength = 128;
    private const string UserIdPrefix = "theme-";

    private static readonly Dictionary<string, string> PresetNames = new( StringComparer.Ordinal );

    public static ImmutableArray<BookTheme> Presets { get; } =
    [
        Preset( "classic", nameof( ErrorText.ClassicBookTheme ), "Georgia, serif", "#202124", "#314e52" ),
        Preset( "academic", nameof( ErrorText.AcademicBookTheme ), "Cambria, serif", "#292822", "#493952" ),
        Preset( "modern", nameof( ErrorText.ModernBookTheme ), "Arial, sans-serif", "#202124", "#145da0" ),
        Preset( "minimal", nameof( ErrorText.MinimalBookTheme ), "Helvetica, sans-serif", "#303030", "#333333" ),
        Preset( "literary", nameof( ErrorText.LiteraryBookTheme ), "Palatino, serif", "#332b25", "#724735" ),
        Preset( "technical", nameof( ErrorText.TechnicalBookTheme ), "Consolas, monospace", "#242b32", "#15526c" )
    ];

    public static string DisplayName( BookTheme theme ) => IsPreset( theme )
        ? ErrorText.Lookup( PresetNames[ theme.Id ], CultureInfo.CurrentUICulture )
        : theme.Name;

    public static bool IsPreset( BookTheme theme ) => Presets.Any( preset => preset.Id == theme.Id );

    public static ImmutableArray<BookTheme> Catalog( Book book ) => [ .. Presets, .. BookThemeStore.Read( book ).Themes ];

    public static BookTheme Duplicate( BookTheme theme, string name ) =>
        Validate( theme with
        {
            Id = UserIdPrefix + Guid.NewGuid().ToString( "N" ),
            Name = name
        } );

    public static BookTheme Capture( Book book, string name ) => Validate( new( UserIdPrefix + Guid.NewGuid().ToString( "N" ), name,
        [ .. BookStyles.OwnedCatalog( book ).Select( NamedStyleSnapshot.Capture ) ] ) );

    public static BookTheme Validate( BookTheme theme )
    {
        if ( theme is null || string.IsNullOrWhiteSpace( theme.Name ) || theme.Name.Trim().Length > MaximumNameLength
            || theme.Styles.IsDefaultOrEmpty || theme.Id is null
            || !Presets.Any( preset => preset.Id == theme.Id )
                && ( !theme.Id.StartsWith( UserIdPrefix, StringComparison.Ordinal ) || !Guid.TryParseExact( theme.Id.AsSpan( UserIdPrefix.Length ), "N", out _ ) ) )
        {
            throw new InvalidDataException( ErrorText.Format( ErrorText.InvalidBookTheme, MaximumNameLength ) );
        }
        if ( theme.Styles.Any( style => style is null || style.Properties is null ) )
        {
            throw new InvalidDataException( ErrorText.InvalidBookThemeStyles );
        }
        var styles = theme.Styles.Select( style => BookStyles.Validate( style.ToStyle() ) ).ToArray();
        if ( styles.Select( style => style.Id ).Distinct( StringComparer.Ordinal ).Count() != styles.Length
            || styles.Select( style => style.ClassName ).Distinct( StringComparer.Ordinal ).Count() != styles.Length )
        {
            throw new InvalidDataException( ErrorText.InvalidBookThemeStyles );
        }
        return theme with
        {
            Name = theme.Name.Trim(),
            Styles = [ .. styles.OrderBy( style => style.Id, StringComparer.Ordinal ).Select( NamedStyleSnapshot.Capture ) ]
        };
    }

    internal static void Change( Book book, BookThemeChange change )
    {
        if ( !book.IsEpub )
        {
            throw new BookOperationRefusedException( ErrorText.NamedStylesCanOnlyChangeTheRevisionEPUB );
        }
        var theme = Validate( change.Theme );
        switch ( change.Operation )
        {
            case BookThemeOperation.Apply:
                Apply( book, theme );
                break;
            case BookThemeOperation.Save:
                BookThemeStore.Save( book, theme );
                break;
            case BookThemeOperation.Delete:
                BookThemeStore.Delete( book, theme );
                break;
            default:
                throw new ArgumentOutOfRangeException( nameof( change ) );
        }
    }

    private static void Apply( Book book, BookTheme theme )
    {
        var current = BookStyles.OwnedCatalog( book ).ToDictionary( style => style.Id, StringComparer.Ordinal );
        var styles = theme.Styles.Select( snapshot =>
        {
            var requested = snapshot.ToStyle();
            return current.TryGetValue( snapshot.Id, out var owned )
                ? owned with
                {
                    Properties = requested.Properties
                }
                : requested;
        } );
        BookStyles.SaveMany( book, styles );
    }

    private static BookTheme Preset( string id, string nameKey, string family, string color, string accent )
    {
        var styles = BookStyles.Defaults.Select( BookStyles.Copy ).ToArray();
        foreach ( var style in styles )
        {
            style.Properties[ CssProperties.FontFamily ] = family;
            style.Properties[ CssProperties.Color ] = style.Tag is { } tag && HtmlGrammar.Headings.Contains( tag ) ? accent : color;
        }
        PresetNames.Add( id, nameKey );
        var name = ErrorText.Lookup( nameKey, CultureInfo.InvariantCulture );
        return new( id, name, [ .. styles.Select( NamedStyleSnapshot.Capture ) ] );
    }
}
