using Avalonia.Controls;
using AvaloniaEdit.Editing;
using BookProof.Core;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    internal Func<bool,Task<string?>>? SourceTagDialogOverride;
    private async Task EditSourceStructureAsync(string command)
    {
        if(CommandUnavailable(command) is {} reason){GlobalStatus.Text=reason;return;}
        var session=Session;var buffer=Session.Open(BookSide.Revision,State.ActivePath!);var revision=buffer.Revision;var editor=CodeEditors["Revision:"+buffer.Path];
        var active=editor.CaretOffset;var start=editor.SelectionStart;var end=start+editor.SelectionLength;var anchor=editor.SelectionLength==0?active:active<=start?end:start;
        string? tag=null;
        if(command!="source-unwrap")
        {
            var wrap=command=="source-wrap";tag=SourceTagDialogOverride!=null?await SourceTagDialogOverride(wrap):await new SourceTagDialog(wrap).ShowDialog<string?>(this);if(tag==null||_closed)return;
        }
        if(!ReferenceEquals(Session,session)||buffer.Revision!=revision||CommandUnavailable(command)!=null||!CodeEditors.TryGetValue("Revision:"+buffer.Path,out var current)||!ReferenceEquals(current,editor)||State.ActivePath!=buffer.Path||editor.CaretOffset!=active||editor.SelectionStart!=start||editor.SelectionLength!=end-start)
        {GlobalStatus.Text="Source or selection changed; retry the structural command from the current selection.";return;}
        var result=command switch {"source-wrap"=>SourceStructure.Wrap(buffer.Draft,anchor,active,tag!),"source-rename"=>SourceStructure.Rename(buffer.Draft,anchor,active,tag!),_=>SourceStructure.Unwrap(buffer.Draft,anchor,active)};
        if(result.Text==buffer.Draft){GlobalStatus.Text="Source structure is unchanged";return;}
        editor.Document.Replace(0,editor.Document.TextLength,result.Text);editor.TextArea.Selection=Selection.Create(editor.TextArea,result.Anchor,result.Active);editor.CaretOffset=result.Active;editor.TextArea.Focus();
        GlobalStatus.Text="Source structure updated in the active draft · Ctrl/Cmd+Z undoes this edit";
    }
    private void AttachSourceContextMenu(AvaloniaEdit.TextEditor editor,SourceBuffer buffer)
    {
        var menu=new ContextMenu();AddDraftHistoryMenu(menu,buffer,EditorView.Code);var copy=new MenuItem {Header="Copy selected source"};var all=new MenuItem {Header="Select resource source"};copy.Click+=(_,_)=>editor.Copy();all.Click+=(_,_)=>editor.SelectAll();
        menu.Items.Add(copy);menu.Items.Add(all);menu.Items.Add(new Separator());menu.Opening+=(_,_)=>copy.IsEnabled=editor.SelectionLength>0;
        var css=Session.BookFor(buffer.Side)!.GetResourceCatalog().First(resource=>resource.Path==buffer.Path).Group==ResourceGroup.Styles;
        foreach(var (title,id) in new[]{("Go to line and column…","source-go-line"),(css?"Go to matching CSS bracket":"Go to matching XML tag",css?"source-match-bracket":"source-match-tag"),("Open local reference","source-open-reference"),("Find in current source…","source-find"),("Replace in current source…","source-replace")})Add(menu,title,id);
        var folding=new MenuItem {Header="Folding"};menu.Items.Add(folding);
        foreach(var (title,id) in new[]{("Toggle current fold","source-toggle-fold"),("Collapse source folds","source-collapse-folds"),("Expand source folds","source-expand-folds")})Add(folding,title,id);
        menu.Items.Add(new Separator());
        foreach(var (title,id) in new[]{("Complete XHTML…","source-complete"),("Format source attributes","format-source"),("Preview Clean HTML…","clean-html"),("Element language…","element-language"),("Current HTML document language…","document-language"),("Wrap selection…","source-wrap"),("Unwrap containing inline element","source-unwrap"),("Rename containing element…","source-rename")})Add(menu,title,id);
        void Add(ItemsControl parent,string title,string id)
        {
            var item=new MenuItem {Header=title};item.Click+=async(_,_)=>{ActivateRenderedSubview(buffer.Side,buffer.Path,EditorView.Code);await ExecuteAsync(id);};
            menu.Opening+=(_,_)=>{ActivateRenderedSubview(buffer.Side,buffer.Path,EditorView.Code);item.IsEnabled=CommandUnavailable(id)==null;};parent.Items.Add(item);
        }
        editor.ContextMenu=menu;
    }
}
