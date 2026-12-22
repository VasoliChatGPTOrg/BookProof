using AngleSharp.Dom;
using Avalonia.Input;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private DesignSurfaceHost SurfaceHost => field ??= new( this );

    private DesignSurface DesignView => field ??= new( SurfaceHost );

    private SplitSurface SplitView => field ??= new( SurfaceHost, DesignView );

    private DocumentPanes Panes => field ??= new( SurfaceHost, SplitView, DesignView );

    private sealed class DesignSurfaceHost( StudioWindow window ) : FeatureHost( window ), IDesignSurfaceHost, ISplitSurfaceHost, IDocumentPaneHost
    {
        public string Caption( string key ) => UiText.Lookup( key );

        public bool Enabled( string id ) => Window.CommandUnavailable( id ) is null;

        public Control WithFloatingDocument( SourceBuffer[] buffers, Func<Control> views ) => Window.WithFloatingDocument( buffers, views );

        public void EndReveal( BookSide side ) => Window.Positions.EndReveal( side );

        public int DraftPreviewMilliseconds => Window.Options.Timing.DraftPreviewMilliseconds;

        public Control CodeEditor( SourceBuffer buffer ) => Window.CodeView.Render( buffer );

#if BOOKPROOF_REFERENCES
        IReadOnlyList<SourceMark> IDesignSurfaceHost.SourceMarks( SourceBuffer buffer ) => Window.ReferenceMarks.In( buffer );
#endif

        public TextBlock CodeBoundary( SourceBuffer buffer ) => Window.Panes.ResourceBoundary( buffer );

        public Border CodePane( string path, Control content ) => Window.Panes.Frame( SourcePaneKind.Code, UiText.HtmlSourceHeading, path, content );

        public Border DesignPane( bool isReadOnly, Control content ) => Window.Panes.Frame( SourcePaneKind.Design, Capitals( UiText.Design ), isReadOnly ? UiText.ReadOnlyOriginal : UiText.EditableSharedDraft, content );

        public Control Theme => Window;

        public ReadingPreferences Reading => Window._runtime.Reading.Current;

        public Comparison? LiveComparison => Window.LiveComparison;

        public UniformComparison? ActiveUniformComparison => Window.ActiveUniformComparison;

        public DesignInkController InkInput => Window.InkInput;

        public DesignRangeController DesignRanges => Window.DesignRanges;

        public int VirtualizationThreshold => Window.Options.Design.VirtualizationThreshold;

        public double OverscanViewports => Window.Options.Design.OverscanViewports;

        public bool RestoringLocations => Window._restoringLocations.Suppressed;

        public string CopyShortcut => ShortcutConvention.Current.Describe( Key.C, ShortcutKeys.Command );

        public void QueueUniformComparisonWidth() => Window.QueueUniformComparisonWidth();

        public void QueueViewportReading( BookSide side, EditorView renderer ) => Window.QueueViewportReading( side, renderer );

        public void AttachTouchZoom( Control surface ) => Window.AttachTouchZoom( surface );

        public void ActivateRenderedSubview( BookSide side, string path, EditorView renderer ) => Window.ActivateRenderedSubview( side, path, renderer );

        public TextBlock ResourceBoundary( SourceBuffer buffer ) => Window.Panes.ResourceBoundary( buffer, design: true );

        public Task SetActiveEditorAsync( EditorView editor ) => Window.SetActiveEditorAsync( editor );

        public void NavigateToBookLocation( DocumentLocation location, SourceBuffer buffer ) => Window.NavigateToBookLocation( location, buffer );

        public void SelectParagraph( SourceBuffer buffer, int index ) => Window.SelectParagraph( buffer, index );

        public void AttachDraftHistory( Control control, SourceBuffer buffer, EditorView renderer ) => Window.DraftHistory.Attach( control, buffer, renderer );

        public void AttachAutocorrect( DesignParagraphTextBox editor, SourceBuffer buffer, IElement element ) => Window.AttachDesignAutocorrect( editor, buffer, () => EffectiveLanguage( element ) );

        public void AttachDesignDraftMenu( TextBox edit, SourceBuffer buffer ) => Window.AttachDesignDraftMenu( edit, buffer );

        public void AttachDesignParagraphKeys( DesignParagraphTextBox editor, RenderedDesignDocument document, IElement element ) => Window.AttachDesignParagraphKeys( editor, document, element );

        public void ActivateEditor( TextBox editor ) => Window._activeText = editor;

        void IDesignSurfaceHost.ShowStatus( string message ) => Window.DocumentStatus.Text = message;
    }
}
