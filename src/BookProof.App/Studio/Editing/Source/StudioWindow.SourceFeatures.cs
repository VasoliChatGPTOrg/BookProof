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

    private sealed class CodeSurfaceHost( StudioWindow window ) : FeatureHost( window ), ICodeSurfaceHost
    {
        public bool Restoring => Window._restoringLocations.Suppressed;

        public bool IsCurrent( SourceBuffer buffer, TextEditor editor ) => Window.Views.IsCurrent( buffer, editor );

        public void OnDetach( Action cleanup ) => Window.Views.Register( cleanup );

        public Control ThemeHost => Window;

        public TimeSpan AnalysisDelay => TimeSpan.FromMilliseconds( Window.Options.Timing.SourceAnalysisMilliseconds );

        public IBrush AnnotationBrush( string color ) => Window.AnnotationBrush( color );

#if BOOKPROOF_REFERENCES
        IReadOnlyList<SourceMark> ICodeSurfaceHost.SourceMarks( SourceBuffer buffer ) => Window.ReferenceMarks.In( buffer );
#endif

        public void ApplyGuides( TextEditor editor ) => Window.ApplyCodeGuides( editor );

        public void UpdateFeatureContext( TextEditor editor ) => Window.UpdateSourceFeatureContext( editor );

        public void UpdateDiagnostics() => Window.UpdateSourceDiagnostics();

        public void AttachHistory( TextEditor editor, SourceBuffer buffer ) => Window.DraftHistory.Attach( editor, buffer, EditorView.Code );

        public void AttachInput( TextEditor editor, SourceBuffer buffer, SourceGrammar syntax )
        {
            Window.AttachTouchZoom( editor );
            DescribeCodeInput( editor );
            Window.AttachSourceContextMenu( editor, buffer, syntax );
            Window.Completion.AttachSourceCompletion( editor, buffer );
            Window.AttachSourceNavigation( editor, buffer );
        }

        public void Register( TextEditor editor, SourceBuffer buffer, DocumentViewState state )
        {
            Window.Linked.RestoreCodeSelection( buffer, editor, state );
            Window.Views[ buffer.Side ].Editors[ buffer.Path ] = editor;
        }

        public void AttachAutocorrect( TextEditor editor, SourceBuffer buffer ) => Window.AttachCodeAutocorrect( editor, buffer );

        public void Activate( SourceBuffer buffer ) => Window.ActivateRenderedSubview( buffer.Side, buffer.Path, EditorView.Code );

        public void SelectParagraph( SourceBuffer buffer, int offset ) => Window.SelectCodeParagraph( buffer, offset );

        public void QueueReading( BookSide side ) => Window.QueueViewportReading( side, EditorView.Code );

        public void RevealCodeCaret( BookSide side, TextEditor editor ) => Window.Linked.RevealCodeCaret( side, editor );

        public void CaptureCodeSelection( SourceBuffer buffer, TextEditor editor, DocumentViewState state ) => Window.Linked.CaptureCodeSelection( buffer, editor, state );

        public void RestoreCodeViewport( BookSide side, ReadingPosition? reading ) => Window.Linked.RestoreCodeViewport( side, reading );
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
