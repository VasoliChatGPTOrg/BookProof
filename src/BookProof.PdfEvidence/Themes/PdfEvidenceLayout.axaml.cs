using Avalonia.Markup.Xaml;
using Avalonia.Styling;

namespace Vipl.BookProof.PdfEvidence.Themes;

/// <summary>The geometry and the colors of the PDF pages, toolbars and panels PdfEvidence owns.</summary>
public sealed class PdfEvidenceLayout : Styles
{
    public PdfEvidenceLayout() => AvaloniaXamlLoader.Load( this );
}
