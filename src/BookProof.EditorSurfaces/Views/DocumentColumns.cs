namespace Vipl.BookProof.EditorSurfaces;

/// <summary>One layout snapshot drives pane order, divider actions and width persistence for a single rebuild.</summary>
public sealed class DocumentColumns( WorkspaceState state, bool hasRevision, bool previewOffered )
{
    public bool Scan { get; } = state is { ThreeWay: true, Mode: WorkMode.Compare };
    public IReadOnlyList<BookSide> Books { get; } = DocumentPanes.VisibleSides( state, hasRevision );
    public bool Preview { get; } = previewOffered && hasRevision && state.Mode == WorkMode.Edit;

    public int Count => Books.Count + ( Scan ? 1 : 0 ) + ( Preview ? 1 : 0 );

    public bool BetweenBooks( int before ) => Books.Count == 2 && before == ( Scan ? 1 : 0 );

    public IReadOnlyList<double> Weights => Preview ? state.PrintPreviewWeights() : state.SourcePaneWeights( Count );

    // #591: resizing a print preview must leave Compare's two book columns alone.
    public void Resize( IReadOnlyList<double> weights )
    {
        if ( Preview )
        {
            state.PrintPreviewPaneWeights = [ .. weights ];
            return;
        }

        switch ( Count )
        {
            case 3:
                state.ThreeWayPaneWeights = [ .. weights ];
                break;
            case 2:
                state.TwoWayPaneWeights = [ .. weights ];
                break;
        }
    }
}
