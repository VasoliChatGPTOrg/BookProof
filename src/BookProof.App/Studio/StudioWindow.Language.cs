using Avalonia.Controls;
using AvaloniaEdit.Editing;
using BookProof.Core;
using NativeEditor=AvaloniaEdit.TextEditor;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    internal Func<SourceLanguageTarget,Task<LanguageSetting?>>? LanguageDialogOverride;
    internal Task LanguageTask {get;private set;}=Task.CompletedTask;
    private sealed record LanguageContext(EditingSession Session,Book Book,SourceBuffer Buffer,string Text,int Revision,string Profile,EditorView Editor,int Anchor,int Active,NativeEditor? Code,int Caret,int Start,int Length,ParagraphSelection? Paragraph);
    private bool LanguageUsesCode=>State.Editor==EditorView.Code||State.Editor==EditorView.Split&&State.ViewFor(State.ActiveSide,State.ActivePath!).ActiveSubview==EditorView.Code;
    private string? LanguageUnavailable(bool document)
    {
        if(Mockup||Session==null)return "Open a live revision XHTML resource first.";
        if(_pdfFocused||State.ActiveSide!=BookSide.Revision||Session.Project.After is not {IsEpub:true} book||!book.AllDocuments.Any(item=>item.Path==State.ActivePath))return "Select a writable revision XHTML resource first.";
        var buffer=Session.Open(BookSide.Revision,State.ActivePath!);if(buffer.Error!=null)return "Fix the active XHTML draft before changing its language.";
        try{Session.Project.Profile.ValidateConfiguration();}catch(InvalidDataException ex){return ex.Message;}
        if(!document&&!LanguageUsesCode&&(StyleSelection is not {Side:BookSide.Revision} selection||selection.Path!=buffer.Path||selection.Revision!=buffer.Revision))return "Select a revision paragraph in Design, or place the Code caret in an element.";
        return null;
    }
    private Control LanguageMenu()
    {
        var button=Cmd("language","Language…","typography");var menu=new ContextMenu();
        foreach(var (title,id) in new[]{("Selected element language…","element-language"),("Current HTML document language…","document-language")}){var item=new MenuItem {Header=title,Tag=id};Track(id,item);menu.Items.Add(item);menu.Opening+=(_,_)=>item.IsEnabled=LanguageUnavailable(id=="document-language")==null;}
        button.ContextMenu=menu;return button;
    }
    private bool CurrentLanguageContext(LanguageContext context,bool document)=>!_closed&&!FileWriteInProgress&&!_pdfFocused&&ReferenceEquals(Session,context.Session)&&ReferenceEquals(Session.Project.After,context.Book)&&State.ActiveSide==BookSide.Revision&&State.ActivePath==context.Buffer.Path&&State.Editor==context.Editor&&context.Buffer.Revision==context.Revision&&context.Buffer.Draft==context.Text&&ValidationProfileKey()==context.Profile&&
        (document||(context.Code!=null?LanguageUsesCode&&CodeEditors.TryGetValue("Revision:"+context.Buffer.Path,out var code)&&ReferenceEquals(code,context.Code)&&code.CaretOffset==context.Caret&&code.SelectionStart==context.Start&&code.SelectionLength==context.Length:!LanguageUsesCode&&StyleSelection==context.Paragraph));
    private async Task EditLanguageAsync(bool document)
    {
        if(LanguageUnavailable(document) is {} reason){GlobalStatus.Text=reason;return;}
        CancelSynchronization();var buffer=Session.Open(BookSide.Revision,State.ActivePath!);var code=LanguageUsesCode?CodeEditors.GetValueOrDefault("Revision:"+buffer.Path):null;
        var anchor=code?.SelectionStart??0;var active=code==null?0:code.SelectionStart+code.SelectionLength;var paragraph=StyleSelection;
        if(code!=null){active=code.CaretOffset;anchor=code.SelectionLength==0?active:active<=code.SelectionStart?code.SelectionStart+code.SelectionLength:code.SelectionStart;}
        var context=new LanguageContext(Session,Session.Project.After!,buffer,buffer.Draft,buffer.Revision,ValidationProfileKey(),State.Editor,anchor,active,code,code?.CaretOffset??0,code?.SelectionStart??0,code?.SelectionLength??0,paragraph);
        GlobalStatus.Text="Reading the language target…";
        var target=await Task.Run(()=>
        {
            if(!document&&context.Code==null)
            {
                using var model=new DesignDocument(context.Text);if(context.Paragraph==null||context.Paragraph.Index<0||context.Paragraph.Index>=model.Blocks.Count||model.Blocks[context.Paragraph.Index].SourceReference?.Position.Index is not {} offset||offset<0)throw new InvalidDataException("The selected paragraph has no exact source target.");
                return SourceLanguage.Describe(context.Text,offset,offset);
            }
            return SourceLanguage.Describe(context.Text,context.Anchor,context.Active,document);
        });
        if(!CurrentLanguageContext(context,document)){GlobalStatus.Text="Language target changed; select the current target and retry.";return;}
        var profile=ValidationProfile.FromJson(context.Profile);var canSet=profile.AllowedElements.Contains(target.LocalName)&&profile.AllowedAttributes.Contains("lang")&&profile.AllowedAttributes.Contains("xml:lang");
        var choice=LanguageDialogOverride!=null?await LanguageDialogOverride(target):await new LanguageDialog(buffer.Path,target,canSet).ShowDialog<LanguageSetting?>(this);if(choice==null){GlobalStatus.Text="Language edit canceled.";return;}
        if(!CurrentLanguageContext(context,document)){GlobalStatus.Text="Source, profile or selection changed; the language edit was not applied.";return;}
        var preview=await Task.Run(()=>SourceLanguage.Preview(context.Text,target,choice,profile));
        if(!CurrentLanguageContext(context,document)){GlobalStatus.Text="Source, profile or selection changed; the language edit was not applied.";return;}
        if(preview.Changes.Count==0){GlobalStatus.Text="Target language is unchanged.";return;}
        Session.UpdateDraft(buffer,preview.After);
        if(context.Code!=null&&CodeEditors.TryGetValue("Revision:"+buffer.Path,out var editor)&&ReferenceEquals(editor,context.Code))
        {var mappedAnchor=preview.MapOffset(context.Anchor);var mappedActive=preview.MapOffset(context.Active);editor.TextArea.Selection=Selection.Create(editor.TextArea,mappedAnchor,mappedActive);editor.CaretOffset=mappedActive;editor.TextArea.Focus();}
        if(context.Paragraph!=null)StyleSelection=context.Paragraph with {Revision=buffer.Revision};UpdateDocumentStatus();UpdateStyleInspector();
        GlobalStatus.Text=(document?"Current HTML document":"Element <"+target.Name+">")+" language updated in the active draft · Undo restores it";
    }
}
