using Avalonia.Media.TextFormatting;

namespace Vipl.BookProof.UI.Typesetting;

/// <summary>
/// Gives the text formatter of the platform the adjacent spaces of a bidirectional paragraph one by one. When a line wraps at several spaces
/// whose text runs against the paragraph, Avalonia 12.2 turns the direction of these spaces without turning their order, and then throws
/// "Covered length must be greater than zero" for every range that reaches into them. A selection asks for such a range in each frame, and an
/// error while drawing ends the program. A single space has no order that could be wrong, so the lines, places and widths stay the same.
/// </summary>
public sealed class SeparateSpaceFormatter : TextFormatter
{
    private readonly TextFormatter _platform;

    private SeparateSpaceFormatter( TextFormatter platform ) => _platform = platform;

    /// <summary>Lays out every text of the application with this formatter.</summary>
    public static AppBuilder Use( AppBuilder builder ) => builder.With<TextFormatter>( Current as SeparateSpaceFormatter ?? new( Current ) );

    public override TextLine? FormatLine( ITextSource textSource, int firstTextSourceIndex, double paragraphWidth, TextParagraphProperties paragraphProperties,
        TextLineBreak? previousLineBreak = null ) =>
        _platform.FormatLine( Separate( textSource, paragraphProperties ), firstTextSourceIndex, paragraphWidth, paragraphProperties, previousLineBreak );

    public override TextLine? FormatLine( ITextSource textSource, int firstTextSourceIndex, double paragraphWidth, TextParagraphProperties paragraphProperties,
        TextLineBreak? previousLineBreak, TextRunCache? textRunCache ) =>
        _platform.FormatLine( Separate( textSource, paragraphProperties ), firstTextSourceIndex, paragraphWidth, paragraphProperties, previousLineBreak, textRunCache );

    private static SeparateSpaceSource Separate( ITextSource source, TextParagraphProperties paragraph ) =>
        new( source, paragraph.FlowDirection == FlowDirection.RightToLeft );
}
