namespace Vipl.BookProof.Core;

/// <summary>Previews explicit, language-scoped author-text corrections without rewriting markup or attributes.</summary>
public static class SourceTypography
{
    public const string SubstitutionSeparator = "=>";

    public static string? LanguageAt( string source, int anchor, int active, CancellationToken ct = default )
    {
        var elements = SourceStructure.ReadRange( source, anchor, active, ct );
        return SourceXml.At( elements, anchor, active )?.Effective;
    }

    public static ImmutableArray<OcrSubstitution> ParseSubstitutions( string text )
    {
        var rules = ImmutableArray.CreateBuilder<OcrSubstitution>();
        foreach ( var line in text.Split( '\n' ).Select( line => line.Trim() ).Where( line => line.Length > 0 ) )
        {
            var separator = line.IndexOf( SubstitutionSeparator, StringComparison.Ordinal );
            if ( separator <= 0 )
            {
                throw new InvalidDataException( ErrorText.InvalidTypographySubstitution );
            }
            rules.Add( new( line[ .. separator ].Trim(), line[ ( separator + SubstitutionSeparator.Length ) .. ].Trim() ) );
        }
        return rules.ToImmutable();
    }

    public static TypographyPreview Preview( string source, int anchor, int active, TypographyOptions options, CancellationToken ct = default )
    {
        SourceStructure.CheckRange( source, anchor, active, ct );
        options = TypographySettings.Validate( options );
        var start = options.Scope == TypographyScope.CurrentHtml ? 0 : Math.Min( anchor, active );
        var end = options.Scope == TypographyScope.CurrentHtml ? source.Length : Math.Max( anchor, active );
        if ( start == end )
        {
            throw new InvalidDataException( ErrorText.SelectTypographyTextOrCurrentHtml );
        }
        SourceTextRuns.CheckBoundary( source, start );
        SourceTextRuns.CheckBoundary( source, end );
        return new TypographyPreviewBuilder( source, start, end, options, ct ).Build();
    }

    /// <summary>
    /// Previews a punctuation style for the author text between <paramref name="anchor"/> and <paramref name="active"/>, in the language of
    /// each text: its nearest xml:lang or lang, else <paramref name="fallbackLanguage"/>. Smart punctuation pairs straight quotation marks
    /// into the marks of the language (Serbian „…“ and ‚…‘, English “…” and ‘…’), writes apostrophes as ’ and follows the dash and ellipsis
    /// rule; plain punctuation writes every quotation mark, ellipsis and dash in ASCII. Markup, attributes, comments, code and addresses
    /// stay as written. A mark without a partner, a language without a known quotation convention and a change that markup would split are
    /// listed as unchanged instead of guessed.
    /// </summary>
    public static SourceCleanupPreview PreviewPunctuation( string source, int anchor, int active, PunctuationStyle style, string? fallbackLanguage = null,
        CancellationToken ct = default )
    {
        if ( !Enum.IsDefined( style ) )
        {
            throw new InvalidDataException( ErrorText.InvalidTypographyOptions );
        }
        var review = new TextReview( source );
        foreach ( var group in TypographyText.ReadSelection( source, anchor, active, ct ) )
        {
            ct.ThrowIfCancellationRequested();
            var addresses = group.Addresses();
            switch ( style )
            {
                case PunctuationStyle.Plain:
                    ReviewEach( review, group, addresses, TypographyRules.PlainPunctuation( group.Text ), _ => ErrorText.PlainPunctuationChange );
                    break;
                case PunctuationStyle.Smart:
                    ReviewSmart( review, group, addresses, group.Language.Length > 0 ? group.Language : LanguageTag.NormalizeOrNull( fallbackLanguage ) ?? "" );
                    break;
                case PunctuationStyle.Preserve:
                default:
                    break;
            }
        }
        return review.Preview( ct );
    }

    private static void ReviewSmart( TextReview review, TypographyText group, List<( int Start, int End )> addresses, string language )
    {
        var quotes = TypographyRules.LanguageQuotes( language );
        var ( replacements, unresolved ) = QuotePairing.Pair( group.Text, quotes, addresses );
        ReviewEach( review, group, addresses, replacements, replacement => replacement.Text == QuotePairing.Apostrophe.ToString()
            ? ErrorText.TypographyStraightApostrophe
            : ErrorText.TypographyStraightQuote );
        foreach ( var index in unresolved )
        {
            review.Keep( group, index, 1, ErrorText.TypographyStraightQuote, quotes is null ? ErrorText.PunctuationUnknownQuoteConvention : ErrorText.PunctuationUnpairedQuote );
        }
        ReviewEach( review, group, addresses, TypographyRules.DashesAndEllipses( group.Text ), replacement => replacement.Text == TypographyRules.Ellipsis
            ? ErrorText.TypographyThreeDots
            : ErrorText.TypographyHyphenAsDash );
    }

    private static void ReviewEach( TextReview review, TypographyText group, List<( int Start, int End )> addresses, IEnumerable<TypographyReplacement> replacements,
        Func<TypographyReplacement, string> describe )
    {
        foreach ( var replacement in replacements )
        {
            if ( !TypographyText.Overlaps( addresses, replacement.Start, replacement.Start + replacement.Length ) )
            {
                review.Change( group, replacement.Start, replacement.Length, [ replacement ], describe( replacement ), null );
            }
        }
    }
}
