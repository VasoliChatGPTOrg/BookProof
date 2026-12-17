namespace Vipl.BookProof.EditorSurfaces;

public sealed partial class DocumentPanes
{
    private Action? _balanceColumns;

    public void BalanceColumns() => _balanceColumns?.Invoke();

    public Grid Compose( DocumentColumns columns, Func<Control> scan, string scanCaption, Func<Control> preview, string previewCaption,
        Func<bool, Control> divider, Action clearDividers )
    {
        List<Control> panes = [];
        List<string> names = [];
        if ( columns.Scan )
        {
            panes.Add( scan() );
            names.Add( scanCaption );
        }
        foreach ( var side in columns.Books )
        {
            panes.Add( LivePane( side ) );
            names.Add( side == BookSide.Original ? ControlsText.Original : ControlsText.Revision );
        }
        if ( columns.Preview )
        {
            panes.Add( preview() );
            names.Add( previewCaption );
        }

        var layout = new SourceColumnLayout( panes, columns.Weights, names, columns.Resize, before => divider( columns.BetweenBooks( before ) ) );
        Views.Own( layout );
        _balanceColumns = layout.Balance;
        Views.Register( () =>
        {
            _balanceColumns = null;
            clearDividers();
        } );
        return layout.Grid;
    }
}
