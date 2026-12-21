using TextEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private void UpdateSourceFeatureContext( TextEditor editor )
    {
        if ( !_closed && !_rendering.Suppressed && State.ActivePath is { } path && Views[ State.ActiveSide ].Editors.TryGetValue( path, out var active ) && ReferenceEquals( active, editor ) )
        {
            UpdateDocumentStatus();
        }
    }

    private SourceFolds? CurrentSourceFolds()
    {
        var editor = Views[ State.ActiveSide ].Editors[ State.ActivePath! ];
        var feature = CodeView.Tools.GetValueOrDefault( editor )?.Features;
        return feature?.Manager is { } manager ? new( feature.HasCurrentAnalysis, manager.AllFoldings.Any(), feature.AnalysisError ) : null;
    }

    private void ChangeSourceFolding( SourceAction action )
    {
        var feature = CodeView.Tools[ Views[ State.ActiveSide ].Editors[ State.ActivePath! ] ].Features;
        feature.Fold( action );
        GlobalStatus.Text = UiText.Format( UiText.SourceFoldingUpdatedBookTextAndDraftHistoryUnchanged, feature.Truncated ? UiText.Format( UiText.SourceFoldingLimitSuffix, SourceLayout.MaximumRegions ) : "" );
    }

    internal CodeSurface CodeView => field ??= new( new CodeSurfaceHost( this ) );

    private sealed class CodeSurfaceHost( StudioWindow window ) : ICodeSurfaceHost
    {
        public EditingSession Session => window.Session;

        public bool Closed => window._closed;

        public bool Writing => window.FileWriteInProgress;

        public bool Rendering => window._rendering.Suppressed;

        public bool Restoring => window._restoringLocations.Suppressed;

        public bool IsCurrent( SourceBuffer buffer, TextEditor editor ) => window.Views.IsCurrent( buffer, editor );

        public void OnDetach( Action cleanup ) => window.Views.Register( cleanup );

        public Control ThemeHost => window;

        public TimeSpan AnalysisDelay => TimeSpan.FromMilliseconds( window.Options.Timing.SourceAnalysisMilliseconds );

        public IBrush AnnotationBrush( string color ) => window.AnnotationBrush( color );

#if BOOKPROOF_REFERENCES
        IReadOnlyList<SourceMark> ICodeSurfaceHost.SourceMarks( SourceBuffer buffer ) => window.ReferenceMarks( buffer );
#endif

        public void ApplyGuides( TextEditor editor ) => window.ApplyCodeGuides( editor );

        public void UpdateFeatureContext( TextEditor editor ) => window.UpdateSourceFeatureContext( editor );

        public void UpdateDiagnostics() => window.UpdateSourceDiagnostics();

        public void AttachHistory( TextEditor editor, SourceBuffer buffer ) => window.DraftHistory.Attach( editor, buffer, EditorView.Code );

        public void AttachInput( TextEditor editor, SourceBuffer buffer, SourceGrammar syntax )
        {
            window.AttachTouchZoom( editor );
            DescribeCodeInput( editor );
            window.AttachSourceContextMenu( editor, buffer, syntax );
            window.Completion.AttachSourceCompletion( editor, buffer );
            window.AttachSourceNavigation( editor, buffer );
        }

        public void Register( TextEditor editor, SourceBuffer buffer, DocumentViewState state )
        {
            window.Linked.RestoreCodeSelection( buffer, editor, state );
            window.Views[ buffer.Side ].Editors[ buffer.Path ] = editor;
        }

        public void AttachAutocorrect( TextEditor editor, SourceBuffer buffer ) => window.AttachCodeAutocorrect( editor, buffer );

        public void Activate( SourceBuffer buffer ) => window.ActivateRenderedSubview( buffer.Side, buffer.Path, EditorView.Code );

        public void SelectParagraph( SourceBuffer buffer, int offset ) => window.SelectCodeParagraph( buffer, offset );

        public void QueueReading( BookSide side ) => window.QueueViewportReading( side, EditorView.Code );

        public void RevealCodeCaret( BookSide side, TextEditor editor ) => window.Linked.RevealCodeCaret( side, editor );

        public void CaptureCodeSelection( SourceBuffer buffer, TextEditor editor, DocumentViewState state ) => window.Linked.CaptureCodeSelection( buffer, editor, state );

        public void RestoreCodeViewport( BookSide side, ReadingPosition? reading ) => window.Linked.RestoreCodeViewport( side, reading );

        public void UpdateDocumentStatus() => window.UpdateDocumentStatus();

        public void ShowStatus( string message ) => window.GlobalStatus.Text = message;
    }

    private ImmutableArray<SourceDiagnostic> CurrentFindings( SourceBuffer buffer )
    {
        var findings = Views[ buffer.Side ].Editors.TryGetValue( buffer.Path, out var editor ) ? CodeView.Tools.GetValueOrDefault( editor )?.Markers.Findings : null;
        return SourceLint.Current( buffer, findings );
    }

    private readonly SourceDiagnosticsPanel _sourceDiagnostics;

    private void UpdateSourceDiagnostics() => _sourceDiagnostics.Refresh( Session.Buffers, CurrentFindings );

    internal async Task NavigateSourceDiagnosticAsync( SourceDiagnosticRow row )
    {
        if ( FileWriteInProgress || _closed )
            return;
        var session = Session;
        try
        {
            if ( !row.IsCurrent( session, CurrentFindings ) )
            {
                GlobalStatus.Text = UiText.SourceDiagnosticIsStaleSelectTheCurrentError;
                return;
            }
            State.ViewFor( row.Side, row.Path ).Editor = EditorView.Code;
            await OpenExplorerLocationAsync( new DocumentLocation( row.Side, row.Path )
            {
                SourceOffset = row.Diagnostic.Offset
            } );
            if ( _closed || FileWriteInProgress || !ReferenceEquals( session, Session ) || !Views[ row.Side ].Editors.TryGetValue( row.Path, out var editor ) || !row.TrySelect( session, editor ) )
                return;
            Linked.RevealCodeCaret( row.Side, editor );
            GlobalStatus.Text = UiText.Format( UiText.SourceError, row.Side, row.Path, row.Diagnostic.Line, row.Diagnostic.Column );
        }
        catch ( Exception ex )
        {
            ShowOperationFailure( ex, UiText.Source, UiText.CouldNotOpenSourceDiagnosticMessage );
        }
    }
}
