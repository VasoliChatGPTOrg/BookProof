using Avalonia.Automation;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private void UpdateDocumentStatus()
    {
        RefreshDocumentCommands();

        var path = State.ActivePath;
        var buffer = path is null ? null : Session.Buffers.FirstOrDefault( candidate => candidate.Side == State.ActiveSide && candidate.Path == path );
        var text = _pdfFocused
            ? DocumentStatusText.Pdf( Session.Project, _livePdfCount, State.PdfView.NightColors )
            : path is null ? UiText.NoDocumentSelected : DocumentStatusText.Book( State.ActiveSide, path, buffer, State.Editor, State.Scope );

        DocumentStatus.Text = text;
        Describe( DocumentStatus, text );
        AutomationProperties.SetHelpText( DocumentStatus, DocumentStatusText.ComparisonHelp( State.Mode, _liveComparison is not null, _pdfFocused, State.Editor, buffer ) );
        UpdateSourcePositionStatus( path, buffer );
    }

    private void RefreshDocumentCommands()
    {
        UpdateBookSourceHeaders();
        UpdateDocumentTabStates();
        UpdateSourceDiagnostics();
        UpdateHistoryCommands();
        QueueFind();
        UpdateZoomStatus();
        UpdateSyncControls();
        UpdateSourceColumnCommands();
        QueuePositionStatus();
    }

    private void UpdateSourcePositionStatus( string? path, SourceBuffer? buffer )
    {
        SourcePositionStatus.IsVisible = false;
        if ( _pdfFocused || State.Editor is not ( EditorView.Code or EditorView.Split ) || path is null ||
            !Views[ State.ActiveSide ].Editors.TryGetValue( path, out var editor ) || Session.BookFor( State.ActiveSide ) is not { } book )
            return;

        var feature = SourceFeatures.GetValueOrDefault( editor );
        var ( text, detail ) = DocumentStatusText.Source( book, path, buffer, editor.TextArea.Caret.Line, editor.TextArea.Caret.Column, feature?.Truncated == true, feature?.AnalysisError );

        SourcePositionStatus.Text = text;
        SourcePositionStatus.IsVisible = true;
        ToolTip.SetTip( SourcePositionStatus, detail );
        AutomationProperties.SetName( SourcePositionStatus, text );
    }
}
