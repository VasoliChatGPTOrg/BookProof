namespace Vipl.BookProof.Core;

/// <summary>
/// The CSL style that citation commands render with. Until the project style settings (#392) choose one, a project uses the
/// bundled BookProof author-date style; this is the one place that resolves the project's style, so those settings replace it here.
/// </summary>
public static class CitationStyles
{
    private const string BundledResource = "BookProof.Csl.Styles.bookproof-author-date.csl";

    private static readonly Lazy<CslStyle> BundledStyle = new( LoadBundled );

    /// <summary>The bundled author-date style, the style of a project that has not chosen one.</summary>
    public static CslStyle Bundled => BundledStyle.Value;

    /// <summary>The style the library names, refusing one this build cannot resolve instead of rendering with another style.</summary>
    public static CslStyle For( CitationLibrary library )
    {
        ArgumentNullException.ThrowIfNull( library );
        if ( library.Style is null || library.Style == Bundled.Id )
            return Bundled;
        throw new BookOperationRefusedException( ErrorText.Format( ErrorText.CitationStyleUnavailable, library.Style ) );
    }

    private static CslStyle LoadBundled()
    {
        using var stream = typeof( CitationStyles ).Assembly.GetManifestResourceStream( BundledResource )
            ?? throw new InvalidOperationException( BundledResource );
        using var reader = new StreamReader( stream );
        return CslStyle.Parse( reader.ReadToEnd() );
    }
}
