using System.Globalization;

namespace Vipl.BookProof.Core;

/// <summary>Book authoring themes own named-style sets; application appearance and reading preferences are unrelated.</summary>
public static class BookThemes
{
    public const int MaximumNameLength = 128;
    private const string UserIdPrefix = "theme-";

    private sealed record DesignPreset( string Id, string NameKey, string Family, string Paper, string Ink, string HeadingWeight, string Leading );

    private static readonly DesignPreset[] Definitions =
    [
        new( "classic", nameof( ErrorText.ClassicBookTheme ), "Georgia, serif", "#eee3cd", "#514639", "700", "1.6" ),
        new( "academic", nameof( ErrorText.AcademicBookTheme ), "Times New Roman, serif", "#ffffff", "#242424", "700", "1.7" ),
        new( "modern", nameof( ErrorText.ModernBookTheme ), "Arial, sans-serif", "#edf3f8", "#25364a", "700", "1.65" ),
        new( "minimal", nameof( ErrorText.MinimalBookTheme ), "Arial, sans-serif", "#ffffff", "#222222", "400", "1.55" ),
        new( "literary", nameof( ErrorText.LiteraryBookTheme ), "Georgia, serif", "#f5ead8", "#48392e", "400", "1.85" ),
        new( "technical", nameof( ErrorText.TechnicalBookTheme ), "Arial, sans-serif", "#f4f6fa", "#273b4d", "700", "1.45" )
    ];

    public static ImmutableArray<BookTheme> Presets { get; } = [ .. Definitions.Select( Preset ) ];

    public static string DisplayName( BookTheme theme ) => Definitions.FirstOrDefault( definition => definition.Id == theme.Id ) is { } preset
        ? ErrorText.Lookup( preset.NameKey, CultureInfo.CurrentUICulture )
        : theme.Name;

    public static bool IsPreset( BookTheme theme ) => Presets.Any( preset => preset.Id == theme.Id );

    public static ImmutableArray<BookTheme> Catalog( Book book ) => [ .. Presets, .. BookThemeStore.Read( book ).Themes ];

    /// <summary>The same saved design under a new name; its identity and styles stay, and the name is checked when it is saved.</summary>
    public static BookTheme Rename( BookTheme theme, string name ) => IsPreset( theme )
        ? throw new BookOperationRefusedException( ErrorText.BuiltinBookThemesAreReadOnly )
        : Validate( theme with
        {
            Name = name
        } );

    /// <summary>
    /// Whether a name is free: no built-in design shows it in any interface language and no other saved design has it, compared
    /// without case and after Unicode compatibility normalization so visually equivalent spellings collide.
    /// </summary>
    internal static bool IsAvailableName( BookTheme theme, IEnumerable<BookTheme> saved ) => NameConflict( theme, saved ) is null;

    internal static void RequireAvailableName( BookTheme theme, IEnumerable<BookTheme> saved )
    {
        if ( NameConflict( theme, saved ) is { } conflict )
        {
            throw new BookOperationRefusedException( conflict );
        }
    }

    /// <summary>Why the name cannot be used: a built-in design shows it in some language, or another saved design has an equivalent name.</summary>
    private static string? NameConflict( BookTheme theme, IEnumerable<BookTheme> saved )
    {
        var key = NameKey( theme.Name );
        return Definitions.Any( preset => NameKeys( preset ).Contains( key ) ) ? ErrorText.BookThemeNameIsBuiltIn
            : saved.Any( entry => entry.Id != theme.Id && NameKey( entry.Name ) == key ) ? ErrorText.BookThemeNameAlreadyExists
            : null;
    }

    private static string NameKey( string name ) => name.Trim().Normalize( System.Text.NormalizationForm.FormKC ).ToUpperInvariant();

    private static IEnumerable<string> NameKeys( DesignPreset preset ) => new[]
    {
        CultureInfo.InvariantCulture, CultureInfo.GetCultureInfo( "sr-Latn" ), CultureInfo.CurrentUICulture
    }
        .Select( culture => NameKey( ErrorText.Lookup( preset.NameKey, culture ) ) )
        .Append( NameKey( preset.Id ) );

    /// <summary>A fresh identity for a saved design.</summary>
    public static string NewId() => UserIdPrefix + Guid.NewGuid().ToString( "N" );

    public static BookTheme Duplicate( BookTheme theme, string name ) =>
        Validate( theme with
        {
            Id = NewId(),
            Name = name
        } );

    public static BookTheme Capture( Book book, string name ) => Validate( new( NewId(), name,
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
                BookDesignOrigin.CaptureIfMissing( book );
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

    private static BookTheme Preset( DesignPreset design )
    {
        var styles = BookStyles.Defaults.Select( BookStyles.Copy ).ToArray();
        foreach ( var style in styles )
        {
            style.Properties[ CssProperties.FontFamily ] = design.Family;
            style.Properties[ CssProperties.Color ] = design.Ink;
            style.Properties[ CssProperties.LineHeight ] = design.Leading;
            if ( style.Tag is { } tag && HtmlGrammar.Headings.Contains( tag ) )
            {
                style.Properties[ CssProperties.FontWeight ] = design.HeadingWeight;
            }
            if ( style.Id == BookStyles.BodyId )
            {
                style.Properties[ CssProperties.BackgroundColor ] = design.Paper;
            }
        }
        return new( design.Id, ErrorText.Lookup( design.NameKey, CultureInfo.InvariantCulture ), [ .. styles.Select( NamedStyleSnapshot.Capture ) ] );
    }
}
