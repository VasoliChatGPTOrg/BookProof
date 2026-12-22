namespace Vipl.BookProof.App.Status;

/// <summary>Localized status presentation; it never changes document or editor state.</summary>
internal static class DocumentStatusText
{
    internal static string Pdf( ReviewProject project, int count, bool nightColors ) => UiText.Format( UiText.PdfDocumentStatus,
        project.PdfName ?? UiText.NoPdf, project.PdfPage, count, nightColors ? PdfEvidenceText.PdfNightColors : PdfEvidenceText.PdfOriginalColors );

    internal static string Book( BookSide side, string path, SourceBuffer? buffer, EditorView editor, BookViewScope scope )
    {
        var text = UiText.Format( UiText.BookDocumentStatus,
            side == BookSide.Original ? ControlsText.Original : ControlsText.Revision,
            path,
            DocumentEditState.Caption( side == BookSide.Original || buffer?.ReadOnly == true, buffer?.Modified == true, buffer?.Error is not null ),
            EditorName( editor ),
            scope == BookViewScope.CurrentHtml ? ControlsText.CurrentHtml : RibbonText.EntireEpub );
        return buffer?.Error is { } error ? UiText.Format( UiText.DocumentStatusWithError, text, error ) : text;
    }

    private static string EditorName( EditorView editor ) => editor switch
    {
        EditorView.Code => DocumentSurfacesText.Code,
        EditorView.Split => DocumentSurfacesText.Split,
        EditorView.Design => DocumentSurfacesText.Design,
        _ => throw new ArgumentOutOfRangeException( nameof( editor ) )
    };

    internal static string ComparisonHelp( WorkMode mode, bool hasComparison, bool pdfFocused, EditorView editor, SourceBuffer? draft )
    {
        if ( mode != WorkMode.Compare || !hasComparison || pdfFocused )
            return string.Empty;
        if ( editor == EditorView.Code )
            return UiText.CodeComparisonHelp;
        return draft?.Modified == true ? UiText.DraftComparisonHelp : UiText.DesignComparisonHelp;
    }

    internal static ( string Text, string Detail ) Source( Book book, string path, SourceBuffer? buffer, int line, int column, bool truncated, string? analysisError )
    {
        var document = book.FindDocument( path );
        var encoding = buffer?.Modified == true ? UiText.Utf8OnApply : document?.Dirty == true ? UiText.Utf8 : BookModel.Book.SourceEncodingName( book.Resources[ path ] ).ToUpperInvariant();
        var text = UiText.Format( UiText.SourcePosition, ResourceKind( book, path, document is not null ), encoding, line, column );
        if ( truncated )
        {
            text += UiText.SourceRegionLimitSuffix;
        }
        if ( analysisError is not null )
        {
            text += UiText.SourceAnalysisUnavailableSuffix;
        }
        var detail = analysisError is not null ? Environment.NewLine + analysisError : truncated ? UiText.Format( UiText.SourceRegionLimitHelp, SourceLayout.MaximumRegions ) : string.Empty;
        return ( text, text + detail );
    }

    private static string ResourceKind( Book book, string path, bool content )
    {
        if ( content )
            return book.IsEpub ? UiText.Xhtml : RibbonText.Html;
        var extension = Path.GetExtension( path ).TrimStart( '.' ).ToUpperInvariant();
        if ( extension.Length != 0 )
            return extension;
        return book.GetResource( path ).Group == ResourceGroup.Styles ? ControlsText.Css : ControlsText.Text;
    }
}
