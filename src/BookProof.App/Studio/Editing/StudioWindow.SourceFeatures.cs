using AvaloniaEdit.Editing;
using AvaloniaEdit.Rendering;
using TextEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App;

internal sealed record SourceDiagnosticRow( SourceBuffer Buffer, string Source, SourceDiagnostic Diagnostic, bool IsDraft )
{
    public BookSide Side => Buffer.Side;

    public string Path => Buffer.Path;

    public override string ToString() => UiText.Format( UiText.SourceFindingIdentity,
        Diagnostic.Severity == SourceDiagnosticSeverity.Error ? ControlsText.AccessibilityError : ControlsText.AccessibilityWarning,
        UiText.Format( UiText.SourceDiagnosticIdentity, IsDraft ? ControlsText.Draft : UiText.CommittedSource, UiText.Caption( Side ), Path, Diagnostic.Line, Diagnostic.Column, Diagnostic.Rule, Diagnostic.Message ) );
}

public sealed partial class StudioWindow
{
    internal readonly Dictionary<TextEditor, SourceEditorFeatures> SourceFeatures = [];

    internal readonly Dictionary<TextEditor, SourceDiagnosticMarkers> SourceMarkers = [];

    internal readonly Dictionary<TextEditor, SourceAnnotationMarkers> SourceAnnotations = [];

    private void AttachSourceFeatures( TextEditor editor, SourceBuffer buffer, SourceGrammar syntax )
    {
        var feature = new SourceEditorFeatures( this,
            editor,
            State.ViewFor( buffer.Side, buffer.Path ),
            syntax,
            () => !_closed && Session.Buffers.Contains( buffer ) && Views.IsCurrent( buffer, editor ),
            () => UpdateSourceFeatureContext( editor ),
            TimeSpan.FromMilliseconds( Options.Timing.SourceAnalysisMilliseconds ) );
        SourceFeatures.Add( editor, feature );
        var markers = new SourceDiagnosticMarkers( this,
            editor,
            () => !_closed && Session.Buffers.Contains( buffer ) && Views.IsCurrent( buffer, editor ) ? ( SourceLint.Capture( buffer ), Session.BookFor( buffer.Side ) ) : null,
            UpdateSourceDiagnostics,
            TimeSpan.FromMilliseconds( Options.Timing.SourceAnalysisMilliseconds ) );
        SourceMarkers.Add( editor, markers );
        var annotations = new SourceAnnotationMarkers( editor,
            () => State.AnnotationDisplay.Shown
            ? ReadingAnnotations.In( State.Annotations, buffer.Side, buffer.Path, Session.BookFor( buffer.Side )?.Name ).Select( annotation => ( annotation, AnnotationBrush( annotation.Color ) ) )
            : [] );
        editor.TextArea.TextView.BackgroundRenderers.Add( annotations );
        SourceAnnotations.Add( editor, annotations );
        Views.Register( () =>
        {
            editor.TextArea.TextView.BackgroundRenderers.Remove( annotations );
            SourceAnnotations.Remove( editor );
            SourceFeatures.Remove( editor );
            feature.Dispose();
            SourceMarkers.Remove( editor );
            markers.Dispose();
        } );
    }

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
        var feature = SourceFeatures.GetValueOrDefault( editor );
        return feature?.Manager is { } manager ? new( feature.HasCurrentAnalysis, manager.AllFoldings.Any(), feature.AnalysisError ) : null;
    }

    private void ChangeSourceFolding( SourceAction action )
    {
        var feature = SourceFeatures[ Views[ State.ActiveSide ].Editors[ State.ActivePath! ] ];
        feature.Fold( action );
        GlobalStatus.Text = UiText.Format( UiText.SourceFoldingUpdatedBookTextAndDraftHistoryUnchanged, feature.Truncated ? UiText.Format( UiText.SourceFoldingLimitSuffix, SourceLayout.MaximumRegions ) : "" );
    }

    private CodeSurface CodeView => field ??= new( new CodeSurfaceHost( this ) );

    private sealed class CodeSurfaceHost( StudioWindow window ) : ICodeSurfaceHost
    {
        public EditingSession Session => window.Session;
        public bool Closed => window._closed;
        public bool Writing => window.FileWriteInProgress;
        public bool Rendering => window._rendering.Suppressed;
        public bool Restoring => window._restoringLocations.Suppressed;

        public bool IsCurrent( SourceBuffer buffer, TextEditor editor ) => window.Views.IsCurrent( buffer, editor );

        public void OnDetach( Action cleanup ) => window.Views.Register( cleanup );

        public void Configure( TextEditor editor, SourceBuffer buffer, SourceGrammar syntax )
        {
            window.ApplySourceTheme( editor, syntax );
            window.ApplyCodeGuides( editor );
            window.AttachSourceFeatures( editor, buffer, syntax );
        }

        public void AttachHistory( TextEditor editor, SourceBuffer buffer ) => window.AttachDraftHistory( editor, buffer, EditorView.Code );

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

    /// <summary>
    /// A buffer's findings for its exact draft: those of its live Code editor once analyzed, otherwise its authoritative syntax
    /// diagnostic alone.
    /// </summary>
    private ImmutableArray<SourceDiagnostic> CurrentFindings( SourceBuffer buffer )
    {
        if ( Views[ buffer.Side ].Editors.TryGetValue( buffer.Path, out var editor ) && SourceMarkers.GetValueOrDefault( editor ) is { Findings: { } findings } && findings.Draft == buffer.Draft )
            return findings.Items;
        return buffer.Diagnostic is { } diagnostic ? [ diagnostic ] : [];
    }

    private readonly SuppressionScope _settingSourceDiagnostics = new();

    internal Task DiagnosticNavigationTask { get; private set; } = Task.CompletedTask;

    private StackPanel BuildSourceDiagnostics()
    {
        var list = _validation.Diagnostics;
        list.SelectionChanged += ( _, _ ) =>
        {
            if ( !_settingSourceDiagnostics.Suppressed && list.SelectedItem is SourceDiagnosticRow row )
            {
                DiagnosticNavigationTask = NavigateSourceDiagnosticAsync( row );
            }
        };
        return _validation.SourceDiagnostics;
    }

    private void UpdateSourceDiagnostics()
    {
        var list = _validation.Diagnostics;
        var old = list.SelectedItem as SourceDiagnosticRow;
        var rows = Session.Buffers
            .OrderBy( b => b.Path, StringComparer.Ordinal )
            .SelectMany( b => CurrentFindings( b ).Select( diagnostic => new SourceDiagnosticRow( b, b.Draft, diagnostic, b.Modified ) ) )
            .ToArray();
        using ( _settingSourceDiagnostics.Enter() )
        {
            list.ItemsSource = rows;
            list.SelectedItem = rows.FirstOrDefault( r => r == old );
        }
        _validation.SourceDiagnostics.IsVisible = rows.Length > 0;
    }

    internal async Task NavigateSourceDiagnosticAsync( SourceDiagnosticRow row )
    {
        if ( FileWriteInProgress || _closed )
            return;
        var session = Session;
        try
        {
            var buffer = Session.FindBuffer( row.Side, row.Path );
            if ( buffer is null || !ReferenceEquals( buffer, row.Buffer ) || buffer.Draft != row.Source || !CurrentFindings( buffer ).Contains( row.Diagnostic ) )
            {
                GlobalStatus.Text = UiText.SourceDiagnosticIsStaleSelectTheCurrentError;
                return;
            }
            State.ViewFor( row.Side, row.Path ).Editor = EditorView.Code;
            await OpenExplorerLocationAsync( new DocumentLocation( row.Side, row.Path )
            {
                SourceOffset = row.Diagnostic.Offset
            } );
            if ( !ReferenceEquals( session, Session ) || buffer.Draft != row.Source || !Views[ row.Side ].Editors.TryGetValue( row.Path, out var editor ) )
                return;
            editor.Select( row.Diagnostic.Offset, row.Diagnostic.Length );
            editor.CaretOffset = row.Diagnostic.Offset + row.Diagnostic.Length;
            editor.TextArea.Focus();
            Linked.RevealCodeCaret( row.Side, editor );
            GlobalStatus.Text = UiText.Format( UiText.SourceError, row.Side, row.Path, row.Diagnostic.Line, row.Diagnostic.Column );
        }
        catch ( Exception ex )
        {
            ShowOperationFailure( ex, UiText.Source, UiText.CouldNotOpenSourceDiagnosticMessage );
        }
    }

    private void ApplySourceTheme( TextEditor editor, SourceGrammar language )
    {
        var bindings = new[]
        {
            editor.Bind( BackgroundProperty, this.GetResourceObservable( "Studio.Editor.Background" ) ),
            editor.Bind( ForegroundProperty, this.GetResourceObservable( "Studio.Editor.Foreground" ) ),
            editor.Bind( TextEditor.LineNumbersForegroundProperty, this.GetResourceObservable( "Studio.Muted" ) ),
            editor.Bind( TextEditor.SearchResultsBrushProperty, this.GetResourceObservable( "Studio.Editor.Search" ) ),
            editor.TextArea.TextView.Bind( TextView.LinkTextForegroundBrushProperty, this.GetResourceObservable( "Studio.Syntax.Keyword" ) ),
            editor.TextArea.TextView.Bind( TextView.NonPrintableCharacterBrushProperty, this.GetResourceObservable( "Studio.Muted" ) ),
            editor.TextArea.Bind( BackgroundProperty, this.GetResourceObservable( "Studio.Editor.Background" ) ),
            editor.TextArea.Bind( ForegroundProperty, this.GetResourceObservable( "Studio.Editor.Foreground" ) ),
            editor.TextArea.Bind( TextArea.CaretBrushProperty, this.GetResourceObservable( "Studio.Editor.Caret" ) ),
            editor.TextArea.Bind( TextArea.SelectionBrushProperty, this.GetResourceObservable( "Studio.Editor.Selection" ) ),
            editor.TextArea.Bind( TextArea.SelectionForegroundProperty, this.GetResourceObservable( "Studio.Editor.SelectionInk" ) ),
            editor.TextArea.Bind( TextArea.SelectionBorderProperty, this.GetResourceObservable( "Studio.Editor.SelectionBorder" ) )
        };

        UpdateSyntax();
        ActualThemeVariantChanged += ThemeChanged;
        Views.Register( () =>
        {
            ActualThemeVariantChanged -= ThemeChanged;
            foreach ( var binding in bindings )
            {
                binding.Dispose();
            }
        } );
        return;

        void UpdateSyntax()
        {
            if ( language == SourceGrammar.PlainText )
            {
                editor.SyntaxHighlighting = null;
                return;
            }
            var palette = SourceSyntax.Roles.ToDictionary( role => role, role =>
                this.FindResource( ActualThemeVariant, "Studio.Syntax." + role ) is ISolidColorBrush brush ? brush.Color : throw new InvalidDataException( UiText.Format( UiText.MissingSourceSyntaxColor, role ) ) );
            editor.SyntaxHighlighting = SourceSyntax.Get( language, palette );
        }

        void ThemeChanged( object? sender, EventArgs args ) => UpdateSyntax();
    }
}
