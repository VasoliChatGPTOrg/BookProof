namespace Vipl.BookProof.EditorSurfaces;

/// <summary>Reveal a verified raw or rendered match in the active subview without feeding the restored range back to its peer.</summary>
public sealed partial class LinkedEditors
{
    public void SelectCodeMatch( SourceSearchMatch hit )
    {
        if ( Session.FindBuffer( hit.Document.Side, hit.Document.Path ) is not { } buffer || host.Views.CodeInUse( State, buffer ) is not { } editor )
            return;
        editor.Select( hit.Offset, hit.Length );
        editor.TextArea.Focus();
        RevealCodeCaret( hit.Document.Side, editor );
    }

    /// <summary>Selects the marked text of a document like a rendered match, while its page stays where a jump has put it (#414).</summary>
    public void SelectOnPage( SourceBuffer buffer )
    {
        var view = State.ViewFor( buffer.Side, buffer.Path );
        if ( view.Selection is not { } selection )
            return;
        var pane = host.Views[ buffer.Side ];
        var page = pane.DesignScroll?.Offset;
        using ( host.Restoring.Enter() )
        {
            SelectRenderedMatch( buffer, selection, view );
            // The focus scrolls its whole paragraph into sight.
            host.UpdateLayout();
            if ( page is not { } kept )
                return;
            pane.DesignScroll!.Offset = kept;
            host.UpdateLayout();
        }
    }

    public void SelectRenderedMatch( SourceBuffer buffer, DocumentSelection selection, DocumentViewState view )
    {
        var side = buffer.Side;
        var path = buffer.Path;
        var renderer = view.ActiveSubview;
        using ( host.Restoring.Enter() )
        {
            if ( host.Views[ side ].Editors.TryGetValue( path, out var code ) )
            {
                RestoreCodeSelection( buffer, code, view );
                RevealCodeCaret( side, code );
                if ( renderer == EditorView.Code )
                {
                    code.TextArea.Focus();
                }
            }
            HighlightDesignSelection( buffer, true, expandCaretElement: false );
            if ( renderer != EditorView.Design || selection.Active.BlockIndex is not { } active || !host.Views[ side ].TryGetDesignBlock( ( path, active ), out var target ) )
                return;
            var display = EditableDesignParagraph.DisplayOf( target );
            display?.Focus();
        }
    }
}
