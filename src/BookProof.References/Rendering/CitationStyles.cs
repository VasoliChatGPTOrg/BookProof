using System.Security.Cryptography;
using System.Text;

namespace Vipl.BookProof.References;

public enum CitationStyleOrigin
{
    /// <summary>A CSL style that BookProof bundles; the project saves only its ID and version.</summary>
    Bundled = 1,

    /// <summary>A CSL style read from a local file; the project saves its source so that it renders offline.</summary>
    Imported
}

/// <summary>A citation style the settings offer, read with the processor's safe parsing; <see cref="Source"/> is set for an imported style.</summary>
public sealed record CitationStyleOption( CslStyle Style, CitationStyleOrigin Origin, string Id, string? Source = null )
{
    public string Title => Style.Title ?? Id;
}

/// <summary>The style and locale that a project renders its citations and bibliography with; a null locale uses the style's default.</summary>
public sealed record CitationStyleChoice( CitationStyleOption Option, string? Locale )
{
    /// <summary>
    /// The language a citation renders in (#388): the saved project locale; without one, the language inherited where the citation
    /// stands, else the style's default locale or en-US, which is what the processor chooses for a request without a language. Add
    /// citation and Refresh (#394) both render with it, so a refresh right after an add finds the added text current.
    /// </summary>
    public string LanguageAt( string? inherited ) => Locale ?? inherited ?? Option.Style.DefaultLocale ?? CslLocale.FallbackLanguage;

    /// <summary>The language of a citation at <paramref name="element"/>: its effective language, else the book's.</summary>
    internal string LanguageIn( SourceElement? element, Book revision ) =>
        LanguageAt( element?.Effective ?? revision.Metadata.FirstOrDefault( entry => entry.Name == EpubElements.Language )?.Value );
}

/// <summary>
/// The project's saved style resolved against the bundled styles or its saved source. <see cref="Problem"/> says why a saved style
/// cannot be used, and the project setting stays as it is until the reader chooses another style.
/// </summary>
public sealed record CitationStyleResolution( CitationStyleOption? Option, string? Problem = null, bool VersionChanged = false );

/// <summary>
/// The CSL style that citation commands render with, resolved from the project style setting. This is the one place that resolves
/// the project's style: a project without a setting uses the bundled BookProof author-date style, and a saved style this BookProof
/// cannot resolve is refused instead of rendering with another style.
/// </summary>
public static class CitationStyles
{
    /// <summary>The bundled author-date style, the style of a project that has not chosen one.</summary>
    public static CslStyle Bundled => CitationStyleCatalog.Default.Style;

    /// <summary>The style and locale of the project setting, refusing a saved style this BookProof cannot resolve.</summary>
    public static CitationStyleChoice Choice( CitationLibrary library, CancellationToken ct = default )
    {
        ArgumentNullException.ThrowIfNull( library );
        var resolution = CitationStyleCatalog.Resolve( library, ct );
        return resolution.Option is { } option ? new( option, library.StyleLocale ) : throw new BookOperationRefusedException( resolution.Problem! );
    }
}

/// <summary>
/// The bundled CSL styles and the project style setting. Choosing a style changes only the project's setting: no style is fetched
/// from the network, no citation text in the book changes, and an unavailable saved style is reported rather than replaced.
/// </summary>
public static class CitationStyleCatalog
{
    /// <summary>The ID of the bundled style that a project without a style setting renders with.</summary>
    public const string DefaultId = "urn:bookproof:style:author-date";

    private const string ResourcePrefix = "BookProof.Csl.Styles.";
    private const string DerivedIdPrefix = "urn:bookproof:style:";
    private const int DerivedIdBytes = 16;

    private static readonly Lazy<ImmutableArray<CitationStyleOption>> BundledStyles = new( ReadBundled );

    /// <summary>The bundled styles ordered by title; reading them the first time parses each once.</summary>
    public static ImmutableArray<CitationStyleOption> Bundled => BundledStyles.Value;

    /// <summary>The style of a project without a style setting.</summary>
    public static CitationStyleOption Default => Bundled.Single( option => option.Id == DefaultId );

    /// <summary>The locales the processor bundles; another saved locale renders with the en-US fallback and a finding.</summary>
    public static ImmutableArray<string> Locales => CslLocale.BundledLanguages;

    /// <summary>
    /// Reads a local CSL file as an independent style within <see cref="CslLimits"/>. A dependent style is refused with its
    /// parent's ID, and a malformed or unsupported file with the processor's message.
    /// </summary>
    public static CitationStyleOption Import( ReadOnlyMemory<byte> utf8, CancellationToken ct = default )
    {
        var source = CslXml.Decode( utf8, CslLimits.MaximumStyleCharacters, CslStyle.StyleTooLarge, ReferenceUiText.CslStyleMalformed );
        var style = CslStyle.Parse( source, ct );
        return new( style, CitationStyleOrigin.Imported, StyleId( style, source ), source );
    }

    /// <summary>The saved style of the project: its imported source, the bundled style with its ID, or the default without a setting.</summary>
    public static CitationStyleResolution Resolve( CitationLibrary library, CancellationToken ct = default )
    {
        if ( library.Style is not { } id )
            return new( Default );
        if ( library.CustomStyle is { } source )
        {
            try
            {
                return new( new( CslStyle.Parse( source, ct ), CitationStyleOrigin.Imported, id, source ) );
            }
            catch ( InvalidDataException error )
            {
                return new( null, ReferenceUiText.Format( ReferenceUiText.CitationStyleUnreadable, id, error.Message ) );
            }
        }

        var bundled = Bundled.FirstOrDefault( option => option.Id == id );
        if ( bundled is null )
            return new( null, ReferenceUiText.Format( ReferenceUiText.CitationStyleUnavailable, id ) );
        return new( bundled, VersionChanged: library.StyleVersion is not null && library.StyleVersion != bundled.Style.Updated );
    }

    /// <summary>The library with the chosen style as its setting; references, citations and the book are unchanged.</summary>
    public static CitationLibrary Choose( CitationLibrary library, CitationStyleChoice choice ) => library with
    {
        Style = choice.Option.Id,
        StyleVersion = string.IsNullOrWhiteSpace( choice.Option.Style.Updated ) ? null : choice.Option.Style.Updated,
        StyleLocale = string.IsNullOrWhiteSpace( choice.Locale ) ? null : choice.Locale,
        CustomStyle = choice.Option.Source
    };

    /// <summary>The style's CSL ID, or for a style without one an ID derived from its source so that the same file keeps one ID.</summary>
    private static string StyleId( CslStyle style, string source )
    {
        if ( !string.IsNullOrWhiteSpace( style.Id ) )
            return style.Id;
        var hash = SHA256.HashData( Encoding.UTF8.GetBytes( source ) );
        return DerivedIdPrefix + Convert.ToHexStringLower( hash.AsSpan( 0, DerivedIdBytes ) );
    }

    private static ImmutableArray<CitationStyleOption> ReadBundled()
    {
        var assembly = typeof( CitationStyleCatalog ).Assembly;
        var styles = new List<CitationStyleOption>();
        foreach ( var name in assembly.GetManifestResourceNames().Where( name => name.StartsWith( ResourcePrefix, StringComparison.Ordinal ) ) )
        {
            using var stream = assembly.GetManifestResourceStream( name )!;
            using var reader = new StreamReader( stream, Encoding.UTF8 );
            var style = CslStyle.Parse( reader.ReadToEnd() );
            styles.Add( new( style, CitationStyleOrigin.Bundled, style.Id! ) );
        }
        return [ .. styles.OrderBy( option => option.Title, StringComparer.Ordinal ) ];
    }
}
