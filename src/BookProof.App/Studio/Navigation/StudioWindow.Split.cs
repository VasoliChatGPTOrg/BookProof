namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private Grid LinkedSplitLayout( SourceBuffer[] buffers, Control code, Control preview )
    {
        var side = buffers[ 0 ].Side;
        var book = Session.BookFor( side )!;
        var path = State.ResourceFor( side, book ) ?? buffers[ 0 ].Path;
        var view = State.ViewFor( side, path );
        var layout = new LinkedSplitLayout( State.StackedSplits.GetValueOrDefault( side ),
            DocumentViewState.NormalizeSplit( view.SplitRatio ),
            SourcePane( SourcePaneKind.Code, UiText.HtmlSourceHeading, path, code ),
            SourcePane( SourcePaneKind.Design, DesignSourceCaption, buffers.All( b => b.ReadOnly ) ? UiText.ReadOnlyOriginal : UiText.EditableSharedDraft, preview ),
            ratio => view.SplitRatio = DocumentViewState.NormalizeSplit( ratio ) );
        layout.Grid.Tag = new DocumentLocation( side, path );
        Views.Register( layout.Dispose );
        return layout.Grid;
    }
}
