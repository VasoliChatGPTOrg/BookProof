using AngleSharp.Dom;
using Avalonia.Input;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private DesignSurfaceHost SurfaceHost => field ??= new( this );

    private DesignSurface DesignView => field ??= new( SurfaceHost );

    private SplitSurface SplitView => field ??= new( SurfaceHost, DesignView );

    private DocumentPanes Panes => field ??= new( SurfaceHost, SplitView, DesignView );

    private sealed class DesignSurfaceHost( StudioWindow window ) : IDesignSurfaceHost, ISplitSurfaceHost, IDocumentPaneHost
    {
        public bool PdfFocused => window.PdfFocused;
        public string Caption( string key ) => UiText.Lookup( key );
        public bool Enabled( string id ) => window.CommandUnavailable( id ) is null;
        public Task ExecuteAsync( string id ) => window.ExecuteAsync( id );
        public Button Command( string id, string label, string icon ) => window.Cmd( id, label, icon );
        public Control WithFloatingDocument( SourceBuffer[] buffers, Func<Control> views ) => window.WithFloatingDocument( buffers, views );
        public void CancelChangeNavigation() => window.CancelChangeNavigation();
        public void EndReveal( BookSide side ) => window.Positions.EndReveal( side );
        public void ActivateBookSource( BookSide side, string path ) => window.ActivateBookSource( side, path );

        public int DraftPreviewMilliseconds => window.Options.Timing.DraftPreviewMilliseconds;

        public Control CodeEditor( SourceBuffer buffer ) => window.CodeView.Render( buffer );

        public TextBlock CodeBoundary( SourceBuffer buffer ) => window.Panes.ResourceBoundary( buffer );

        public Border CodePane( string path, Control content ) => window.Panes.Frame( SourcePaneKind.Code, UiText.HtmlSourceHeading, path, content );

        public Border DesignPane( bool isReadOnly, Control content ) => window.Panes.Frame( SourcePaneKind.Design, DesignSourceCaption, isReadOnly ? UiText.ReadOnlyOriginal : UiText.EditableSharedDraft, content );

        public void UpdateLayout() => window.UpdateLayout();

        public Control Theme => window;
        public EditingSession Session => window.Session;
        public DocumentViews Views => window.Views;
        public EventWork Events => window.Events;
        public ReadingPreferences Reading => window._runtime.Reading.Current;
        public Comparison? LiveComparison => window.LiveComparison;
        public UniformComparison? ActiveUniformComparison => window.ActiveUniformComparison;
        public LinkedEditors Linked => window.Linked;
        public DesignInkController InkInput => window.InkInput;
        public DesignRangeController DesignRanges => window.DesignRanges;
        public int VirtualizationThreshold => window.Options.Design.VirtualizationThreshold;
        public double OverscanViewports => window.Options.Design.OverscanViewports;
        public bool Closed => window._closed;
        public bool Rendering => window._rendering.Suppressed;
        public bool RestoringLocations => window._restoringLocations.Suppressed;
        public string CopyShortcut => ShortcutConvention.Current.Describe( Key.C, ShortcutKeys.Command );

        public void QueueUniformComparisonWidth() => window.QueueUniformComparisonWidth();
        public void QueueViewportReading( BookSide side, EditorView renderer ) => window.QueueViewportReading( side, renderer );
        public void AttachTouchZoom( Control surface ) => window.AttachTouchZoom( surface );
        public void ActivateRenderedSubview( BookSide side, string path, EditorView renderer ) => window.ActivateRenderedSubview( side, path, renderer );
        public TextBlock ResourceBoundary( SourceBuffer buffer ) => window.Panes.ResourceBoundary( buffer, design: true );
        public void AddAnnotationNotes( DocumentFlowPanel flow, RenderedDesignDocument document ) => window.AddAnnotationNotes( flow, document );
        public void ApplyAnnotationMarks( RenderedDesignDocument document, int index, SelectableTextBlock display ) => window.ApplyAnnotationMarks( document, index, display );
        public void ActivateBookSource( BookSide side, string path ) => window.ActivateBookSource( side, path );
        public Task SetActiveEditorAsync( EditorView editor ) => window.SetActiveEditorAsync( editor );
        public void NavigateToBookLocation( DocumentLocation location, SourceBuffer buffer ) => window.NavigateToBookLocation( location, buffer );
        public void UpdateDocumentStatus() => window.UpdateDocumentStatus();
        public void SelectParagraph( SourceBuffer buffer, int index ) => window.SelectParagraph( buffer, index );
        public void AttachDraftHistory( Control control, SourceBuffer buffer, EditorView renderer ) => window.DraftHistory.Attach( control, buffer, renderer );
        public void AttachAutocorrect( DesignParagraphTextBox editor, SourceBuffer buffer, IElement element ) => window.AttachDesignAutocorrect( editor, buffer, () => EffectiveLanguage( element ) );
        public void AttachDesignDraftMenu( TextBox edit, SourceBuffer buffer ) => window.AttachDesignDraftMenu( edit, buffer );
        public void AttachDesignParagraphKeys( DesignParagraphTextBox editor, RenderedDesignDocument document, IElement element ) => window.AttachDesignParagraphKeys( editor, document, element );
        public void ActivateEditor( TextBox editor ) => window._activeText = editor;
        public void ShowStatus( string message ) => window.DocumentStatus.Text = message;
    }
}
