using TextEditor=AvaloniaEdit.TextEditor;
using BookProof.Core;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    internal readonly Dictionary<TextEditor,SourceEditorFeatures> SourceFeatures=[];
    private void AttachSourceFeatures(TextEditor editor,SourceBuffer buffer,string? syntax)
    {
        var feature=new SourceEditorFeatures(this,editor,State.ViewFor(buffer.Side,buffer.Path),syntax==null?null:syntax=="CSS",()=>!_closed&&Session.Buffers.Contains(buffer)&&CodeEditors.TryGetValue(buffer.Side+":"+buffer.Path,out var current)&&ReferenceEquals(current,editor));
        SourceFeatures.Add(editor,feature);RegisterViewCleanup(()=>{SourceFeatures.Remove(editor);feature.Dispose();});
    }
    internal void UpdateSourceFeatureContext(TextEditor editor)
    {
        if(!_closed&&!_rendering&&State.ActivePath is {} path&&CodeEditors.TryGetValue(State.ActiveSide+":"+path,out var active)&&ReferenceEquals(active,editor))UpdateDocumentStatus();
    }
    private string? SourceFoldingUnavailable()
    {
        if(SourceNavigationUnavailable("source-go-line") is {} reason)return reason;
        var editor=CodeEditors[State.ActiveSide+":"+State.ActivePath];var feature=SourceFeatures.GetValueOrDefault(editor);
        if(feature?.Manager==null)return "Enable folding in Code and Split preferences for this XML/CSS resource.";
        if(feature.AnalysisError!=null)return feature.AnalysisError;
        return !feature.HasCurrentAnalysis?"Source folding is refreshing; retry shortly.":!feature.Manager.AllFoldings.Any()?"This source has no complete multiline foldable regions.":null;
    }
    private void ChangeSourceFolding(string command)
    {
        if(SourceFoldingUnavailable() is {} reason){GlobalStatus.Text=reason;return;}
        var feature=SourceFeatures[CodeEditors[State.ActiveSide+":"+State.ActivePath]];feature.Fold(command);
        GlobalStatus.Text="Source folding updated · book text and draft history unchanged"+(feature.Truncated?$" · limited to {SourceLayout.MaximumRegions} regions":"");
    }
}
