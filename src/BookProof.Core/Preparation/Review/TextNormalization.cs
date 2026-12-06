namespace Vipl.BookProof.Core;

/// <summary>One reversible or lossy normalization of author text (#451) that a reviewed preview runs over the whole Revision.</summary>
public enum TextNormalizationKind
{
    /// <summary>Serbian text in Latin letters to Cyrillic.</summary>
    LatinToCyrillic,

    /// <summary>Serbian text in Cyrillic letters to Latin.</summary>
    CyrillicToLatin,

    /// <summary>Quotation marks, apostrophes, dashes and ellipses in the typographic marks of each text's language.</summary>
    SmartPunctuation,

    /// <summary>Every quotation mark, ellipsis and dash in ASCII.</summary>
    PlainPunctuation,

    /// <summary>Opt-in, lossy ASCII spelling of letters with marks, such as đ as dj.</summary>
    AsciiFolding
}

/// <summary>What a text normalization run does and to which text.</summary>
/// <param name="IncludeUnspecifiedLanguage">
/// Whether Serbian script conversion also converts text without a declared language; text in another language never converts.
/// </param>
public sealed record TextNormalizationOptions( TextNormalizationKind Kind, bool IncludeUnspecifiedLanguage = false );

/// <summary>What one proposed normalization does, and why the author should check it, when there is a reason.</summary>
public sealed record TextNormalizationFinding( string Description, string? Warning );

/// <summary>
/// Runs one text normalization (#451) over copies of content documents through the shared source previews: Serbian
/// transliteration, the punctuation styles and ASCII folding. Only author text changes; markup, attributes, comments,
/// code and addresses stay byte for byte, and each place left as written is listed with its reason.
/// </summary>
public static class TextNormalization
{
    /// <summary>The proposed changes and kept places of the normalization <paramref name="options"/> names in every document of <paramref name="sources"/>, which stay as they are.</summary>
    /// <param name="sources">The content documents to read; none of them is changed.</param>
    /// <param name="options">Which normalization runs and which text it converts.</param>
    /// <param name="bookLanguage">The language of text that declares none, which smart punctuation follows.</param>
    /// <param name="ct">Cancels the run.</param>
    /// <exception cref="BookOperationRefusedException">A document is not well-formed XHTML or the run lists too many changes; the message names the document.</exception>
    public static PreparationPreview<TextNormalizationOptions, TextNormalizationFinding> Preview( IEnumerable<TransformSource> sources, TextNormalizationOptions options, string? bookLanguage,
        CancellationToken ct = default ) => Preview( null, sources, options, bookLanguage, ct );

    internal static PreparationPreview<TextNormalizationOptions, TextNormalizationFinding> Preview( EditingSession? owner, IEnumerable<TransformSource> sources,
        TextNormalizationOptions options, string? bookLanguage, CancellationToken ct )
    {
        ArgumentNullException.ThrowIfNull( options );
        if ( !Enum.IsDefined( options.Kind ) )
        {
            throw new ArgumentOutOfRangeException( nameof( options ) );
        }

        var documents = new List<PreparationDocument>();
        var changes = new List<( string, ImmutableArray<SourceCleanupChange>, TextNormalizationFinding )>();
        var notes = new List<PreparationNote>();
        foreach ( var source in sources )
        {
            ct.ThrowIfCancellationRequested();
            var preview = Run( source, options, bookLanguage, ct );
            documents.Add( new( source.Path, source.Source ) );
            changes.AddRange( PreparationPreview<TextNormalizationOptions, TextNormalizationFinding>.GroupSplitByMarkup( source.Source, preview.Changes )
                .Select( edits => ( source.Path, edits, Finding( edits ) ) ) );
            notes.AddRange( preview.Unchanged.Select( place => new PreparationNote( source.Path, place.Start, place.Before, place.Warning ?? place.Description ) ) );
        }

        return PreparationPreview<TextNormalizationOptions, TextNormalizationFinding>.Create( owner, options, documents, changes, notes );
    }

    /// <summary>The language a book's package declares first, or null.</summary>
    public static string? BookLanguage( IEnumerable<MetadataItem> metadata ) =>
        metadata.FirstOrDefault( item => item.Name == EpubElements.Language && item.Value.Trim().Length > 0 )?.Value.Trim();

    /// <summary>Whether a language tag is Serbian, in either script.</summary>
    public static bool IsSerbian( string? language ) => language is not null &&
        ( language.Equals( "sr", StringComparison.OrdinalIgnoreCase ) || language.StartsWith( "sr-", StringComparison.OrdinalIgnoreCase ) );

    private static SourceCleanupPreview Run( TransformSource source, TextNormalizationOptions options, string? bookLanguage, CancellationToken ct )
    {
        var text = source.Source;
        try
        {
            return options.Kind switch
            {
                TextNormalizationKind.LatinToCyrillic => SerbianTransliteration.Preview( text, 0, text.Length, true, options.IncludeUnspecifiedLanguage, ct ),
                TextNormalizationKind.CyrillicToLatin => SerbianTransliteration.Preview( text, 0, text.Length, false, options.IncludeUnspecifiedLanguage, ct ),
                TextNormalizationKind.SmartPunctuation => SourceTypography.PreviewPunctuation( text, 0, text.Length, PunctuationStyle.Smart, bookLanguage, ct ),
                TextNormalizationKind.PlainPunctuation => SourceTypography.PreviewPunctuation( text, 0, text.Length, PunctuationStyle.Plain, bookLanguage, ct ),
                _ => SourceTextTransform.PreviewAsciiFolding( text, 0, text.Length, ct )
            };
        }
        catch ( InvalidDataException refused )
        {
            throw new BookOperationRefusedException( ErrorText.Format( ErrorText.PreparationDocumentRefused, source.Path, refused.Message ) );
        }
    }

    /// <summary>What a change does, with the first warning one of its edits carries.</summary>
    private static TextNormalizationFinding Finding( ImmutableArray<SourceCleanupChange> edits ) =>
        new( edits[ 0 ].Description, edits.Select( edit => edit.Warning ).FirstOrDefault( warning => warning is not null ) );
}
