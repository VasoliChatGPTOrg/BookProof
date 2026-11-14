namespace BookProof.Core;

public sealed partial class WorkspaceState
{
    /// <summary>Copy view preferences against the actual books; stale locations never select unrelated resources.</summary>
    public static WorkspaceState Restore(WorkspaceState? saved,Book? before,Book? after,bool hasPdf)
    {
        var fallbackMode=before==null&&after!=null?WorkMode.Edit:WorkMode.Compare;
        if(saved?.Version!=CurrentVersion)saved=null;
        var state=new WorkspaceState {
            Mode=Known(saved?.Mode,fallbackMode),Editor=Known(saved?.Editor,EditorView.Design),
            Flow=Known(saved?.Flow,DocumentFlow.Pages),Scope=Known(saved?.Scope,BookViewScope.CurrentHtml),
            ActiveSide=Known(saved?.ActiveSide,after!=null?BookSide.Revision:BookSide.Original),ActivePath=saved?.ActivePath,
            ThreeWay=saved?.ThreeWay??false,SyncScrolling=saved?.SyncScrolling??true,FollowPdf=saved?.FollowPdf??true,
            ShowRuler=saved?.ShowRuler??false,DarkPaper=saved?.DarkPaper??false,RibbonCollapsed=saved?.RibbonCollapsed??false,InspectorPinned=saved?.InspectorPinned??false,NavigatorPinned=saved?.NavigatorPinned??false,
            RibbonTab=saved?.RibbonTab is >=0 and <=6?saved.RibbonTab:fallbackMode==WorkMode.Edit?1:3
        };
        if(state.Mode==WorkMode.Edit&&after==null)state.Mode=WorkMode.Compare;
        if(state.Mode==WorkMode.Edit&&after!=null)state.ActiveSide=BookSide.Revision;
        if(state.ActiveSide==BookSide.Original&&before==null)state.ActiveSide=BookSide.Revision;
        if(state.ActiveSide==BookSide.Revision&&after==null&&before!=null)state.ActiveSide=BookSide.Original;
        foreach(var (side,book) in new[]{(BookSide.Original,before),(BookSide.Revision,after)})
        {
            if(book==null)continue;
            foreach(var pair in saved?.Documents??[])
            {
                var prefix=side+":";
                if(!pair.Key.StartsWith(prefix,StringComparison.Ordinal)||pair.Value==null)continue;
                var path=pair.Key[prefix.Length..];if(!IsTextResource(book,path))continue;
                var document=book.AllDocuments.FirstOrDefault(d=>d.Path==path);
                var source=document?.Serialize()??Book.Decode(book.Resources[path]);var view=pair.Value;
                DocumentLocation? position=null;
                if(view.Position!=null)
                {
                    var id=view.Position.ElementId;
                    var target=string.IsNullOrEmpty(id)?null:document?.Dom.GetElementById(id);
                    position=new(side,path,target?.Id,Math.Clamp(view.Position.TextOffset,0,target?.TextContent.Length??document?.Dom.Body?.TextContent.Length??source.Length)) {
                        SourceOffset=view.Position.SourceOffset is {} offset?Math.Clamp(offset,0,source.Length):null };
                }
                state.Documents[pair.Key]=new() {
                    Editor=view.Editor is {} editor&&Enum.IsDefined(editor)?editor:null,
                    SelectionStart=Math.Clamp(view.SelectionStart,0,source.Length),SelectionEnd=Math.Clamp(view.SelectionEnd,0,source.Length),
                    SourceFontSize=Finite(view.SourceFontSize,8,72,13),Zoom=Finite(view.Zoom,.1,5,1),SplitRatio=Finite(view.SplitRatio,.15,.85,.5),Position=position
                };
            }
        }
        var active=state.ActiveSide==BookSide.Original?before:after;
        if(active==null||!IsTextResource(active,state.ActivePath))state.ActivePath=active?.Documents.FirstOrDefault()?.Path;
        foreach(var (side,book) in new[]{(BookSide.Original,before),(BookSide.Revision,after)})
        {
            if(book==null)continue;
            if(saved?.ActiveResources?.TryGetValue(side,out var path)==true&&IsTextResource(book,path))state.ActiveResources[side]=path;
            state.ResourceFor(side,book);
        }
        if(state.ActivePath is {} selected)
        {
            var view=state.ViewFor(state.ActiveSide,selected);
            view.Editor=active!.AllDocuments.Any(d=>d.Path==selected)?view.Editor??state.Editor:EditorView.Code;
            state.Editor=view.Editor.Value;
        }
        state.PdfFocused=saved?.PdfFocused==true&&hasPdf&&state.ThreeWay&&state.Mode==WorkMode.Compare;
        return state;
    }

    public string? ResourceFor(BookSide side,Book book)
    {
        bool Available(string? candidate)=>Scope==BookViewScope.EntireEpub?book.Documents.Any(d=>d.Path==candidate):IsTextResource(book,candidate);
        var path=side==ActiveSide&&Available(ActivePath)?ActivePath:
            ActiveResources.TryGetValue(side,out var saved)&&Available(saved)?saved:
            Available(ActivePath)?ActivePath:book.Documents.FirstOrDefault()?.Path;
        if(path!=null){ActiveResources[side]=path;if(side==ActiveSide)ActivePath=path;}return path;
    }

    public static bool IsTextResource(Book book,string? path)=>path!=null&&book.Resources.ContainsKey(path)&&
        (book.AllDocuments.Any(d=>d.Path==path)||new[]{".css",".opf",".xml",".ncx",".svg"}.Contains(Path.GetExtension(path).ToLowerInvariant())||book.GetResourceCatalog().Any(r=>r.Path==path&&r.IsText));
    private static T Known<T>(T? value,T fallback) where T:struct,Enum=>value is {} present&&Enum.IsDefined(present)?present:fallback;
    private static double Finite(double value,double min,double max,double fallback)=>double.IsFinite(value)?Math.Clamp(value,min,max):fallback;
}
