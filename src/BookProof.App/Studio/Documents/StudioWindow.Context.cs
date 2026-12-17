using Avalonia.Automation;
using Vipl.BookProof.Review.Localization;
using TextEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private void UpdateDocumentStatus()
    {
        RefreshDocumentCommands();
        var element = RibbonElement();
        UpdateRibbonContext( element );

        var path = State.ActivePath;
        var buffer = ActiveBuffer;
        var scope = Session.BookFor( State.ActiveSide ) is { } book ? State.ScopeFor( State.ActiveSide, book ) : State.Scope;
        var text = PdfFocused
            ? DocumentStatusText.Pdf( Session.Project, _scan.PageCount, State.PdfView.NightColors )
            : path is null ? UiText.NoDocumentSelected : DocumentStatusText.Book( State.ActiveSide, path, buffer, State.Editor, scope );

        var language = EffectiveLanguage( element );
        _status.ShowContext( new( language, State.Mode == WorkMode.Compare && LiveComparison is { } comparison ? ( Session.Project.Reviewed.Count, comparison.Changes.Count ) : null ) );
        if ( language is { Length: > 0 } )
        {
            text = UiText.Format( ControlsText.TwoPartDetail, text, UiText.Format( UiText.StatusProofLanguage, language ) );
        }
        _proofContext.Text = path ?? UiText.NoDocumentSelected;
        _sourceTool?.Refresh();
        _proofLanguage.Text = language ?? ControlsText.NotSpecified;
        _proofSelection.Text = SelectedTextControl() switch
        {
            TextEditor editor => editor.SelectedText,
            TextBox box => box.SelectedText,
            SelectableTextBlock display => display.SelectedText,
            _ => UiText.NoSelectedText
        };
        var drafts = Session.Buffers.Count( source => source.Modified );
        if ( drafts > 0 )
        {
            text = UiText.Format( ControlsText.TwoPartDetail, text, UiText.Format( UiText.RibbonDraftCount, drafts ) );
        }
        if ( State.Mode == WorkMode.Compare && LiveComparison is not null )
        {
            text = UiText.Format( ControlsText.TwoPartDetail, text, UiText.Format( ReviewText.ReviewedCount, Session.Project.Reviewed.Count ) );
        }
        DocumentStatus.Text = text;
        Describe( DocumentStatus, text );
        AutomationProperties.SetHelpText( DocumentStatus, DocumentStatusText.ComparisonHelp( State.Mode, LiveComparison is not null, PdfFocused, State.Editor, buffer ) );
        UpdateSourcePositionStatus( path, buffer );
    }

    private void RefreshDocumentCommands()
    {
        Views.UpdateHeaders( Session, PdfFocused );
        UpdateDocumentTabStates();
        UpdateSourceDiagnostics();
        UpdateHistoryCommands();
        UpdateContentCommands();
        QueueFind();
        UpdateZoomStatus();
        AlignmentMenu.Refresh();
        UpdateSourceColumnCommands();
        PositionIndicator.Queue();
    }

    private void UpdateSourcePositionStatus( string? path, SourceBuffer? buffer )
    {
        SourcePositionStatus.IsVisible = false;
        if ( PdfFocused || State.Editor is not ( EditorView.Code or EditorView.Split ) || path is null ||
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
