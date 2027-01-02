namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private SelectionToolbar SelectionToolbar => field ??= new( new SelectionToolbarHost( this ) );

    private sealed class SelectionToolbarHost( StudioWindow window ) : FeatureHost( window ), ISelectionToolbarHost
    {
        public ImmutableArray<string> Offered { get; } = [
            .. InlineFormattingCommands.Toggles.Select( toggle => toggle.Id ),
            InlineFormattingCommands.Clear,
            LinkCommands.Link,
            AnnotationCommands.Highlight,
            AnnotationCommands.Note
        ];

        public ( int Start, int End )? SelectedText => Window.SelectedSourceText();

        public bool Offers( string command ) => Window.OffersCommand( command );

        public Control Button( string command ) => Window.Buttons.Keep( () => Window.ContentCommandControls( [ command ] ).Single() );

        public void ShowAbove( DialogView view, ( int Start, int End ) range ) => Window.ShowBesideText( view, range, true, () => SelectedText == range );
    }

    /// <summary>The source range of the text that the reader selected, unless a command works on it or the pointer draws.</summary>
    private ( int Start, int End )? SelectedSourceText()
    {
        if ( PdfFocused || ActiveInkMode is not null || _commandRouter.IsExecuting || SelectedContent() is not var ( model, range ) )
            return null;
        return SourceOffsetOf( model, range.Anchor ) is { } anchor && SourceOffsetOf( model, range.Active ) is { } active && anchor != active
            ? ( Math.Min( anchor, active ), Math.Max( anchor, active ) ) : null;
    }
}
