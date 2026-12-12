namespace Vipl.BookProof.References;

/// <summary>The saved choice and the styles offered over one unchanged citation preview (#392).</summary>
public sealed class CitationStyleOptions
{
    private readonly List<CitationStyleOption> _styles = [ .. CitationStyleCatalog.Bundled ];

    private CitationStyleOptions( CitationLibrary library, Book revision, CancellationToken ct )
    {
        Saved = CitationStyleCatalog.Resolve( library, ct );
        Locale = library.StyleLocale;
        Preview = new( library, revision, ct );
        if ( Saved.Option is { Origin: CitationStyleOrigin.Imported } imported )
        {
            _styles.Add( imported );
        }
    }

    public CitationStyleResolution Saved { get; }
    public string? Locale { get; }
    public CitationStylePreview Preview { get; }

    /// <summary>A saved locale remains selectable even when the processor must fall back for its terms.</summary>
    public ImmutableArray<string> Locales => Locale is not null && !CitationStyleCatalog.Locales.Contains( Locale )
        ? CitationStyleCatalog.Locales.Add( Locale ) : CitationStyleCatalog.Locales;

    public static CitationStyleOptions Read( CitationLibrary library, Book revision, CancellationToken ct ) => new( library, revision, ct );

    public bool CanChoose( CitationStyleChoice? choice ) =>
        choice is not null && ( choice.Option != Saved.Option || choice.Locale != Locale || Saved.VersionChanged );

    public IEnumerable<CitationStyleOption> Search( string? text )
    {
        var query = text?.Trim() ?? "";
        return _styles.Where( style => style.Title.Contains( query, StringComparison.CurrentCultureIgnoreCase ) || style.Id.Contains( query, StringComparison.OrdinalIgnoreCase ) );
    }

    public string Caption( CitationStyleOption style )
    {
        var title = style.Origin == CitationStyleOrigin.Imported ? ReferenceUiText.Format( ReferenceUiText.CitationStyleImported, style.Title ) : style.Title;
        return style == Saved.Option ? ReferenceUiText.Format( ReferenceUiText.CitationStyleProjectMarker, title ) : title;
    }

    /// <summary>Keep the saved import available and at most one replacement for each style ID.</summary>
    public CitationStyleOption Offer( CitationStyleOption imported )
    {
        if ( imported.Origin != CitationStyleOrigin.Imported )
        {
            throw new ArgumentException( null, nameof( imported ) );
        }

        if ( Saved.Option is { Origin: CitationStyleOrigin.Imported } saved && saved.Id == imported.Id && saved.Source == imported.Source )
        {
            imported = saved;
        }

        _styles.RemoveAll( style => style.Origin == CitationStyleOrigin.Imported && style.Id == imported.Id && style != Saved.Option );
        if ( !_styles.Contains( imported ) )
        {
            _styles.Add( imported );
        }

        return imported;
    }
}
