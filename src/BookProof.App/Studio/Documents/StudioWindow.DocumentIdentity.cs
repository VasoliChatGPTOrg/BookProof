using System.Globalization;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private static string PdfSourceCaption => UiText.OriginalPDF.ToUpper( CultureInfo.CurrentUICulture );

    private static string DesignSourceCaption => UiText.Design.ToUpper( CultureInfo.CurrentUICulture );

    private static string SideSourceCaption( BookSide side ) => UiText.Caption( side ).ToUpper( CultureInfo.CurrentUICulture );
}
