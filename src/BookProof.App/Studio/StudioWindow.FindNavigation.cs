using Avalonia.Controls;
using BookProof.Core;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private async Task NavigateRenderedFindAsync(SourceSearchMatch hit,SourceBuffer buffer)
    {
        var selection=hit.Selection!;var side=hit.Document.Side;var path=hit.Document.Path;var view=State.ViewFor(side,path);
        if(view.Editor==null)
        {
            var previous=State.ActiveResources.GetValueOrDefault(side);var prior=previous==null?null:State.ViewFor(side,previous);
            view.Editor=prior?.Editor??(State.ActiveSide==side?State.Editor:EditorView.Design);view.ActiveSubview=prior?.ActiveSubview??EditorView.Design;
        }
        var renderer=view.Editor==EditorView.Code?EditorView.Code:view.Editor==EditorView.Design?EditorView.Design:view.ActiveSubview;
        await OpenExplorerLocationAsync(selection.Anchor);
        if(buffer.Draft!=hit.Document.Source)return;
        var restoring=_restoringLocations;_restoringLocations=true;
        try
        {
            view.Selection=selection;view.Position=selection.Active;view.SelectionStart=hit.Offset;view.SelectionEnd=hit.Offset+hit.Length;view.ActiveSubview=renderer;
            if(CodeEditors.TryGetValue(side+":"+path,out var code))
            {
                RestoreCodeSelection(buffer,code,view);RevealCodeCaret(side,code);
                if(renderer==EditorView.Code)code.TextArea.Focus();
            }
            HighlightDesignSelection(buffer,true,expandCaretElement:false);
            if(renderer==EditorView.Design&&selection.Active.BlockIndex is {} active&&_designAnchors.TryGetValue((side,path,active),out var target))
            {
                var display=target as SelectableTextBlock??(target as Grid)?.Children.OfType<SelectableTextBlock>().FirstOrDefault();display?.Focus();
            }
        }
        finally{_restoringLocations=restoring;}
        if(selection.Active.BlockIndex is {} block){StyleSelection=new(side,path,block,buffer.Revision);UpdateStyleInspector();}
        StoreReading(new(selection.Active));SuppressBookRevealReads(side);NavigationChanged(side,false,true);UpdateDocumentStatus();
        GlobalStatus.Text=$"{side} · {path} · rendered text match · {view.Editor} · source {hit.Line}:{hit.Column}";
    }
}
