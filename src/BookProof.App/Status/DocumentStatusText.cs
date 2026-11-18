namespace BookProof.App.Status;

/// <summary>Localized status presentation; it never changes document or editor state.</summary>
internal static class DocumentStatusText
{
    internal static string Pdf( ReviewProject project, int count, bool nightColors ) => UiText.Format( UiText.PdfDocumentStatus,
        project.PdfName ?? UiText.NoPdf, project.PdfPage, count, nightColors ? UiText.PdfNightColors : UiText.PdfOriginalColors );

    internal static string Book( BookSide side, string path, SourceBuffer? buffer, EditorView editor, BookViewScope scope )
    {
        var text = UiText.Format( UiText.BookDocumentStatus,
            side == BookSide.Original ? UiText.Original : UiText.Revision,
            path,
            EditState( side == BookSide.Original || buffer?.ReadOnly == true, buffer?.Modified == true, buffer?.Error is not null ),
            EditorName( editor ),
            scope == BookViewScope.CurrentHtml ? UiText.CurrentHtml : UiText.EntireEpub );
        return buffer?.Error is { } error ? UiText.Format( UiText.DocumentStatusWithError, text, error ) : text;
    }

    internal static string EditState( bool readOnly, bool modified, bool invalid ) => ( readOnly, modified, invalid ) switch
    {
        ( true, _, true ) => UiText.ReadOnlyInvalidSource,
        ( false, true, true ) => UiText.InvalidDraft,
        ( false, false, true ) => UiText.InvalidSource,
        ( _, true, false ) => UiText.Draft,
        ( true, false, false ) => UiText.ReadOnly,
        _ => UiText.Editable
    };

    private static string EditorName( EditorView editor ) => editor switch
    {
        EditorView.Code => UiText.Code,
        EditorView.Split => UiText.Split,
        EditorView.Design => UiText.Design,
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
        var document = book.AllDocuments.FirstOrDefault( candidate => candidate.Path == path );
        var encoding = buffer?.Modified == true ? UiText.Utf8OnApply : document?.Dirty == true ? UiText.Utf8 : Core.Book.SourceEncodingName( book.Resources[ path ] ).ToUpperInvariant();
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
            return book.IsEpub ? UiText.Xhtml : UiText.Html;
        var extension = Path.GetExtension( path ).TrimStart( '.' ).ToUpperInvariant();
        if ( extension.Length != 0 )
            return extension;
        return book.GetResourceCatalog().First( resource => resource.Path == path ).Group == ResourceGroup.Styles ? UiText.Css : UiText.Text;
    }
}
