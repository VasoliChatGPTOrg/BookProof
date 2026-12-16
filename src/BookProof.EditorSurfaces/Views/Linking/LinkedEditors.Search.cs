namespace Vipl.BookProof.EditorSurfaces;

/// <summary>Reveal a verified raw or rendered match in the active subview without feeding the restored range back to its peer.</summary>
public sealed partial class LinkedEditors
{
    public void SelectCodeMatch( SourceSearchMatch hit )
    {
        var editor = host.Views[ hit.Document.Side ].Editors[ hit.Document.Path ];
        editor.Select( hit.Offset, hit.Length );
        editor.TextArea.Focus();
        RevealCodeCaret( hit.Document.Side, editor );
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
            if ( renderer == EditorView.Design && selection.Active.BlockIndex is { } active && host.Views[ side ].TryGetDesignBlock( ( path, active ), out var target ) )
            {
                var display = EditableDesignParagraph.DisplayOf( target );
                display?.Focus();
            }
        }
    }
}
