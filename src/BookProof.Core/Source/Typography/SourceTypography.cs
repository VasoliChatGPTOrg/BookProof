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
}
