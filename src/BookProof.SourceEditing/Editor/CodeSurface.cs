using Avalonia.Automation;
using Avalonia.Input;
using Avalonia.Interactivity;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Rendering;
using NativeCodeEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.SourceEditing;

public interface ICodeSurfaceHost
{
    EditingSession Session { get; }
    bool Closed { get; }
    bool Writing { get; }
    bool Rendering { get; }
    SuppressionScope Restoring { get; }

    bool IsCurrent( SourceBuffer buffer, NativeCodeEditor editor );

    void OnDetach( Action cleanup );

    Control ThemeHost { get; }
    TimeSpan AnalysisDelay { get; }

    IBrush AnnotationBrush( string color );

    /// <summary>
    /// The labels a module places in the buffer's text as the editor shows it now (#686); none unless a host supplies them. A host
    /// returns none for a text whose offsets it cannot vouch for, such as a draft.
    /// </summary>
    IReadOnlyList<SourceMark> SourceMarks( SourceBuffer buffer ) => [];

    void ApplyGuides( NativeCodeEditor editor );

    void UpdateFeatureContext( NativeCodeEditor editor );

    void UpdateDiagnostics();

    void AttachHistory( NativeCodeEditor editor, SourceBuffer buffer );

    void AttachInput( NativeCodeEditor editor, SourceBuffer buffer, SourceGrammar syntax );

    void Register( NativeCodeEditor editor, SourceBuffer buffer, DocumentViewState state );

    void AttachAutocorrect( NativeCodeEditor editor, SourceBuffer buffer );

    void Activate( SourceBuffer buffer );

    void SelectParagraph( SourceBuffer buffer, int offset );

    void QueueReading( BookSide side );

    void RevealCodeCaret( BookSide side, NativeCodeEditor editor );

    void CaptureCodeSelection( SourceBuffer buffer, NativeCodeEditor editor, DocumentViewState state );

    void RestoreCodeViewport( BookSide side, ReadingPosition? reading );

    void UpdateDocumentStatus();

    void ShowStatus( string message );
}

public sealed record SourceEditorTools( SourceEditorFeatures Features, SourceDiagnosticMarkers Markers, SourceAnnotationMarkers Annotations, SourceMarkLabels Labels );

/// <summary>Keeps a Code editor, its overview, draft and caret synchronized for the lifetime of a document pane.</summary>
public sealed class CodeSurface( ICodeSurfaceHost host )
{
    private readonly Dictionary<NativeCodeEditor, SourceEditorTools> _tools = [];

    public IReadOnlyDictionary<NativeCodeEditor, SourceEditorTools> Tools => _tools;

    public void RedrawAnnotations()
    {
        foreach ( var editor in _tools.Keys )
        {
            editor.TextArea.TextView.InvalidateLayer( SourceAnnotationMarkers.DrawLayer );
        }
    }

    /// <summary>Draws the hosts' source marks again in every Code editor, after the marks or the choice to show them changed.</summary>
    public void RedrawSourceMarks()
    {
        foreach ( var tools in _tools.Values )
        {
            tools.Labels.InvalidateVisual();
        }
    }

    private void AttachTools( NativeCodeEditor editor, SourceBuffer buffer, SourceGrammar syntax )
    {
        var delay = host.AnalysisDelay;
        var features = new SourceEditorFeatures( host.ThemeHost, editor, State.ViewFor( buffer.Side, buffer.Path ), syntax, Current, () => host.UpdateFeatureContext( editor ), delay );
        var markers = new SourceDiagnosticMarkers( host.ThemeHost,
            editor,
            () => Current() ? ( SourceLint.Capture( buffer ), Session.BookFor( buffer.Side ) ) : null,
            host.UpdateDiagnostics,
            delay );
        var annotations = new SourceAnnotationMarkers( editor,
            () => State.AnnotationDisplay.Shown
            ? ReadingAnnotations.In( State.Annotations, buffer.Side, buffer.Path, Session.BookFor( buffer.Side )?.Name ).Select( annotation => ( annotation, host.AnnotationBrush( annotation.Color ) ) )
            : [] );
        var labels = new SourceMarkLabels( editor,
            () => Current() ? host.SourceMarks( buffer ) : [],
            () => host.ThemeHost.FindResource( host.ThemeHost.ActualThemeVariant, SourceMarkLabels.InkResource ) as IBrush ?? Brushes.Gray );
        editor.TextArea.TextView.BackgroundRenderers.Add( annotations );
        _tools.Add( editor, new( features, markers, annotations, labels ) );
        host.OnDetach( () =>
        {
            _tools.Remove( editor );
            editor.TextArea.TextView.BackgroundRenderers.Remove( annotations );
            labels.Detach();
            features.Dispose();
            markers.Dispose();
        } );
        return;

        bool Current() => !host.Closed && Session.Buffers.Contains( buffer ) && host.IsCurrent( buffer, editor );
    }

    private EditingSession Session => host.Session;

    private WorkspaceState State => Session.Workspace;

    private static string SideCaption( BookSide side ) => side == BookSide.Original ? ControlsText.Original : ControlsText.Revision;

    internal static NativeCodeEditor CreateEditor( SourceBuffer buffer, DocumentViewState state )
    {
        var editor = new SourceTextEditor
        {
            Text = buffer.Draft,
            IsReadOnly = buffer.ReadOnly,
            ShowLineNumbers = true,
            FontFamily = Mono,
            FontSize = state.SourceFontSize * state.SourceZoom * state.Zoom,
            Classes = { StudioClasses.CodeSurface },
            Tag = new DocumentLocation( buffer.Side, buffer.Path ),
            WordWrap = false
        };
        SourceTouchSelection.Attach( editor.TextArea );
        return editor;
    }

    public Control Render( SourceBuffer buffer )
    {
        var editor = LiveCode( buffer );
        if ( !State.ViewFor( buffer.Side, buffer.Path ).ShowSourceOverview )
            return editor;
        var overview = new SourceOverview( editor,
            buffer,
            line =>
        {
            if ( host.Closed || host.Rendering || host.Writing || !Session.Buffers.Contains( buffer ) || !host.IsCurrent( buffer, editor ) )
                return;
            host.Activate( buffer );
            var offset = editor.Document.GetLineByNumber( line ).Offset;
            editor.Select( offset, 0 );
            editor.CaretOffset = offset;
            editor.TextArea.Focus();
            host.RevealCodeCaret( buffer.Side, editor );
            host.ShowStatus( ControlsText.Format( SourceEditingText.SourceLineOverviewNavigation, SideCaption( buffer.Side ), buffer.Path, line ) );
        } );
        host.OnDetach( overview.Dispose );
        return new Grid
        {
            // The overview keeps its place beside the scroll bar of the source in every direction of the interface (#521).
            FlowDirection = FlowDirection.LeftToRight,
            ColumnDefinitions = new( "*,Auto" ),
            Children = { editor, AtOverview( overview ) }
        };
        static Control AtOverview( Control control )
        {
            Grid.SetColumn( control, 1 );
            return control;
        }
    }

    private NativeCodeEditor LiveCode( SourceBuffer buffer )
    {
        var state = State.ViewFor( buffer.Side, buffer.Path );
        var resource = Session.BookFor( buffer.Side )!.GetResource( buffer.Path );
        var syntax = SourceEditingSession.GrammarFor( resource );
        var source = CreateEditor( buffer, state );
        SourceEditorTheme.Attach( host.ThemeHost, source, syntax, host.OnDetach );
        host.ApplyGuides( source );
        AttachTools( source, buffer, syntax );
        source.Document.UndoStack.SizeLimit = 0;
        host.AttachHistory( source, buffer );
        source.AddHandler( InputElement.PointerWheelChangedEvent, ( _, _ ) => host.Activate( buffer ), RoutingStrategies.Tunnel, true );
        source.AddHandler( InputElement.PointerPressedEvent, ( _, _ ) => host.Activate( buffer ), RoutingStrategies.Tunnel, true );
        host.AttachInput( source, buffer, syntax );
        DescribeCodeEditor( source, buffer );
        host.Register( source, buffer, state );
        AttachCodeActivation( source, buffer );
        AttachCodeDraftSync( source, buffer, state );
        if ( Session.BookFor( buffer.Side )?.FindDocument( buffer.Path ) is not null )
        {
            host.AttachAutocorrect( source, buffer );
        }
        return source;
    }

    private static void DescribeCodeEditor( NativeCodeEditor source, SourceBuffer buffer )
    {
        var sourceName = ControlsText.Format( SourceEditingText.SourceEditorIdentity, SideCaption( buffer.Side ), buffer.Path, buffer.ReadOnly ? ControlsText.ReadOnly : SourceEditingText.EditableDraft );
        AutomationProperties.SetName( source, sourceName );
        AutomationProperties.SetName( source.TextArea, sourceName );
        AutomationProperties.SetHelpText( source.TextArea, ( buffer.ReadOnly ? SourceEditingText.ReadOnlyCodeHelpPrefix : "" ) + ControlsText.ResourceEditingHelp );
    }

    /// <summary>Focusing a Code surface activates its subview and paragraph; scrolling queues a viewport reading.</summary>
    private void AttachCodeActivation( NativeCodeEditor source, SourceBuffer buffer )
    {
        source.TextArea.GotFocus += ( _, _ ) =>
        {
            if ( host.Rendering || !host.IsCurrent( buffer, source ) )
                return;
            host.Activate( buffer );
            host.SelectParagraph( buffer, source.CaretOffset );
        };
        source.TextArea.TextView.ScrollOffsetChanged += ( _, _ ) => host.QueueReading( buffer.Side );
        source.AddHandler( Control.RequestBringIntoViewEvent, ( _, e ) => ReplaceCaretLineRequest( source, e ) );
    }

    /// <summary>
    /// Requests to show an editor's text area stop at the editor. AvaloniaEdit asks for the caret's line with the line number as
    /// a pixel offset, and focus asks for the whole text area; an outer viewport that stacks a book's editors would scroll to
    /// the wrong place for either and record it as a reading. A focused editor's caret request becomes a request for its
    /// actual caret rectangle; focus itself and editors placed by synchronization or a restored reading keep the viewport.
    /// </summary>
    private static void ReplaceCaretLineRequest( NativeCodeEditor source, RequestBringIntoViewEventArgs e )
    {
        if ( !ReferenceEquals( e.TargetObject, source.TextArea ) )
            return;
        e.Handled = true;
        var caretLineRequest = e.TargetRect is { Width: 0, Height: 1 };
        if ( caretLineRequest && source.TextArea.IsKeyboardFocusWithin )
        {
            RevealCaret( source.TextArea );
        }
    }

    /// <summary>Scrolls the outer viewport, which can stack the editors of a book, to the caret of one of them.</summary>
    private static void RevealCaret( TextArea area )
    {
        var textView = area.TextView;
        var caret = textView.GetVisualPosition( area.Caret.Position, VisualYPosition.LineTop ) - textView.ScrollOffset;
        textView.BringIntoView( new Rect( caret.X, caret.Y, 1, textView.DefaultLineHeight ) );
    }

    /// <summary>Scrolls an editor and the viewport around it until its caret shows.</summary>
    public static void ShowCaret( TextArea area )
    {
        area.Caret.BringCaretToView();
        RevealCaret( area );
    }

    /// <summary>Keeps the Code surface and its draft equal in both directions and publishes the selection after either changes.</summary>
    private void AttachCodeDraftSync( NativeCodeEditor source, SourceBuffer buffer, DocumentViewState state )
    {
        var syncing = false;
        source.TextArea.SelectionChanged += SelectionChanged;
        source.TextArea.Caret.PositionChanged += SelectionChanged;
        buffer.Changed += SyncSource;
        host.OnDetach( () => buffer.Changed -= SyncSource );
        source.TextChanged += ( _, _ ) =>
        {
            if ( host.Rendering || !host.IsCurrent( buffer, source ) || buffer.ReadOnly || source.Text == buffer.Draft )
                return;
            Session.UpdateDraft( buffer, source.Text );
            PublishSourceSelection();
        };
        return;

        void SelectionChanged( object? sender, EventArgs args )
        {
            if ( syncing || host.Rendering || host.Restoring.Suppressed || !host.IsCurrent( buffer, source ) || source.Text != buffer.Draft )
                return;
            PublishSourceSelection();
        }

        void SyncSource( object? sender, EventArgs args )
        {
            if ( source.Text == buffer.Draft )
                return;
            var before = SourceSelection.Capture( source );
            var transformation = buffer.CurrentTransformation is { } mapping && mapping.Before == source.Text ? mapping : null;
            var selection = transformation is null ? before.Through( source.Text, buffer.Draft )
                : new( transformation.MapOffset( before.Anchor ), transformation.MapOffset( before.Active ) );
            syncing = true;
            try
            {
                source.Text = buffer.Draft;
                selection.Clamp( source.Document.TextLength ).Restore( source );
                if ( transformation is not null )
                {
                    host.RestoreCodeViewport( buffer.Side, transformation.MapReading( state.CodeReading ) );
                }
            }
            finally
            {
                syncing = false;
            }
        }

        void PublishSourceSelection()
        {
            host.CaptureCodeSelection( buffer, source, state );
            if ( source.IsKeyboardFocusWithin )
            {
                host.SelectParagraph( buffer, source.CaretOffset );
            }

            if ( State.ActiveSide == buffer.Side && State.ActivePath == buffer.Path )
            {
                host.UpdateDocumentStatus();
            }
        }
    }
}
