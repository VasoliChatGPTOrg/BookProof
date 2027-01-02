namespace Vipl.BookProof.Formatting;

public sealed record SelectedCssValue( string? Value, bool Mixed );

/// <summary>Computed author formatting shared by all paragraphs in the current text selection.</summary>
public sealed record ParagraphFormatting( int Count, ImmutableDictionary<string, SelectedCssValue> Values )
{
    private static ImmutableArray<string> Properties { get; } =
    [
        CssProperties.FontFamily, CssProperties.FontSize, CssProperties.LineHeight, CssProperties.TextAlign,
        CssProperties.MarginLeft, CssProperties.MarginRight, CssProperties.TextIndent,
        CssProperties.MarginTop, CssProperties.MarginBottom
    ];

    public static ParagraphFormatting Read( DesignDocument model, DocumentSelection? selection, int fallback = - 1 ) =>
        ReadBlocks( model, model.SelectedBlockIndices( selection, fallback ) );

    internal static ParagraphFormatting ReadBlocks( DesignDocument model, ImmutableArray<int> indices )
    {
        var formatting = indices.Select( index => DesignDocument.Formatting( model.Blocks[ index ] ) ).ToArray();
        var values = Properties.ToImmutableDictionary( property => property,
            property =>
        {
            var distinct = formatting.Select( css => css.GetValueOrDefault( property ) )
                .Select( value => string.IsNullOrEmpty( value ) ? null : value )
                .Distinct( StringComparer.Ordinal )
                .ToArray();
            return new SelectedCssValue( distinct.Length == 1 ? distinct[ 0 ] : null, distinct.Length > 1 );
        },
            StringComparer.Ordinal );
        return new( indices.Length, values );
    }
}
