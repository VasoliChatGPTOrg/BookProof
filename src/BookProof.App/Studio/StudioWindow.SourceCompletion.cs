using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using AvaloniaEdit.CodeCompletion;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using BookProof.Core;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    internal CompletionWindow? ActiveSourceCompletion {get;private set;}
    private sealed class SourceCompletionData(SourceCompletionEntry entry,Action<ISegment,SourceCompletionEntry> insert):ICompletionData
    {
        public IImage? Image=>null;
        public string Text=>entry.Text;
        public object Content=>new TextBlock {Text=entry.Text};
        public object Description=>entry.Description;
        public double Priority=>0;
        public void Complete(TextArea textArea,ISegment completionSegment,EventArgs args)=>insert(completionSegment,entry);
    }
    private async Task CompleteSourceAsync()
    {
        if(CommandUnavailable("source-complete") is {} reason){GlobalStatus.Text=reason;return;}
        ActiveSourceCompletion?.Close();var session=Session;var path=State.ActivePath!;var editor=CodeEditors["Revision:"+path];var buffer=Session.Open(BookSide.Revision,path);
        var source=buffer.Draft;var revision=buffer.Revision;var caret=editor.CaretOffset;var book=Session.Project.After!;var profile=ValidationProfileKey();var catalog=SourceCompletionCatalog.Capture(book,Session.Project.Profile,path);
        GlobalStatus.Text="Collecting local XHTML suggestions…";
        var result=await Task.Run(()=>SourceCompletion.Suggest(catalog,source,path,caret));
        if(_closed||!ReferenceEquals(session,Session)||!ReferenceEquals(book,Session.Project.After)||profile!=ValidationProfileKey()||buffer.Revision!=revision||editor.CaretOffset!=caret||CommandUnavailable("source-complete")!=null||State.ActivePath!=path||!CodeEditors.TryGetValue("Revision:"+path,out var current)||!ReferenceEquals(current,editor))return;
        if(result==null||result.Entries.Count==0){GlobalStatus.Text="No local XHTML completions in this source context";return;}
        var before=source[..result.Start];var after=source[result.End..];var window=new CompletionWindow(editor.TextArea) {StartOffset=result.Start,EndOffset=result.End};ActiveSourceCompletion=window;
        void Insert(ISegment segment,SourceCompletionEntry entry)
        {
            if(_closed||!ReferenceEquals(session,Session)||!ReferenceEquals(book,Session.Project.After)||profile!=ValidationProfileKey()||State.ActivePath!=path||CommandUnavailable("source-complete")!=null||!CodeEditors.TryGetValue("Revision:"+path,out var current)||!ReferenceEquals(current,editor)||segment.Offset<0||segment.EndOffset>buffer.Draft.Length||buffer.Draft[..segment.Offset]!=before||buffer.Draft[segment.EndOffset..]!=after)
            {GlobalStatus.Text="Source context changed; request completion again.";return;}
            editor.Document.Replace(segment.Offset,segment.Length,entry.Text);editor.CaretOffset=segment.Offset+entry.Text.Length;
        }
        foreach(var entry in result.Entries)window.CompletionList.CompletionData.Add(new SourceCompletionData(entry,Insert));
        window.Closed+=(_,_)=>{if(ReferenceEquals(ActiveSourceCompletion,window))ActiveSourceCompletion=null;};
        editor.TextArea.Focus();window.Show();GlobalStatus.Text=result.Context+" · "+result.Entries.Count+" local suggestions"+(result.Total>result.Entries.Count?$" of {result.Total}; type more to narrow":"")+" · Enter/Tab inserts, Escape cancels";
    }
    private void AttachSourceCompletion(AvaloniaEdit.TextEditor editor,SourceBuffer buffer)
    {
        editor.AddHandler(KeyDownEvent,async(_,e)=>
        {
            if(e.Key!=Key.Space||!(e.KeyModifiers.HasFlag(KeyModifiers.Control)||e.KeyModifiers.HasFlag(KeyModifiers.Meta)))return;
            e.Handled=true;ActivateRenderedSubview(buffer.Side,buffer.Path,EditorView.Code);await ExecuteAsync("source-complete");
        },Avalonia.Interactivity.RoutingStrategies.Tunnel,true);
    }
}
