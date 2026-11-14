using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using BookProof.Core;
using NativeCodeEditor=AvaloniaEdit.TextEditor;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private readonly Dictionary<BookSide,ScrollViewer> _codeBookScrolls=[];
    private readonly Dictionary<BookSide,Book> _renderedBooks=[];
    private bool _restoringLocations,_focusRestoredDocument,_capturingWorkspaceReading;
    private async Task SetBookScopeAsync(BookViewScope scope)
    {
        CaptureWorkspaceReading();
        if(scope==BookViewScope.CurrentHtml)
            foreach(var (side,path) in State.ReadingResources)
                if(Session.BookFor(side) is {} book&&WorkspaceState.IsTextResource(book,path))
                {State.ActiveResources[side]=path;if(State.ActiveSide==side)State.ActivePath=path;}
        State.Scope=scope;await RefreshLiveAsync(false);
    }

    private void CaptureWorkspaceReading()
    {
        if(_restoringLocations||Mockup)return;
        _capturingWorkspaceReading=true;
        try
        {
        foreach(var side in Enum.GetValues<BookSide>())
        {
            if(!_renderedBooks.TryGetValue(side,out var book)||!ReferenceEquals(book,Session.BookFor(side)))continue;
            var path=State.ResourceFor(side,book);if(path==null)continue;var view=State.ViewFor(side,path);
            var code=CodeEditors.Values.Where(c=>c.Tag is DocumentLocation l&&l.Side==side).ToArray();
            if(code.Length>0&&(view.ActiveSubview==EditorView.Code||!_scrolls.Keys.Any(k=>k.StartsWith(side+":",StringComparison.Ordinal))))CaptureCodeReading(side);
            else if(_scrolls.FirstOrDefault(p=>p.Key.StartsWith(side+":",StringComparison.Ordinal)).Value is {} scroll)CaptureDesignReading(side,scroll);
        }
        CapturePdfReading();
        }
        finally{_capturingWorkspaceReading=false;}
    }
    private void StoreReading(ReadingPosition reading)
    {
        State.ViewFor(reading.Location.Side,reading.Location.Path).Reading=reading;
        State.ReadingResources[reading.Location.Side]=reading.Location.Path;
    }
    private void CaptureDesignReading(BookSide side,ScrollViewer scroll)
    {
        if(_rendering||_restoringLocations||scroll.Content is not DocumentFlowPanel flow||scroll.Bounds.Height<=0)return;
        var candidates=_designAnchors.Where(p=>p.Key.Side==side&&p.Value.GetVisualAncestors().Contains(flow))
            .Select(p=>(p.Key,Control:p.Value,Top:p.Value.TranslatePoint(default,flow)?.Y??0)).OrderBy(p=>p.Top).ToArray();
        var target=candidates.FirstOrDefault(p=>p.Top+p.Control.Bounds.Height>=scroll.Offset.Y);
        if(target.Control==null)return;
        var location=(DocumentLocation)target.Control.Tag!;
        StoreReading(new(location with {BlockIndex=target.Key.Index,SourceOffset=null},Math.Clamp((scroll.Offset.Y-target.Top)/Math.Max(1,target.Control.Bounds.Height),0,1)));
        NavigationChanged(side,true);
    }
    private void CaptureCodeReading(BookSide side)
    {
        if(_rendering||_restoringLocations)return;
        var editors=CodeEditors.Values.Where(c=>c.Tag is DocumentLocation l&&l.Side==side).ToArray();if(editors.Length==0)return;
        NativeCodeEditor editor;double offset;
        if(_codeBookScrolls.TryGetValue(side,out var outer)&&outer.Content is Control content)
        {
            editor=editors.OrderBy(e=>e.TranslatePoint(default,content)?.Y??0).FirstOrDefault(e=>(e.TranslatePoint(default,content)?.Y??0)+e.Bounds.Height>=outer.Offset.Y)??editors[^1];
            offset=Math.Max(0,outer.Offset.Y-(editor.TranslatePoint(default,content)?.Y??0))+editor.VerticalOffset;
        }
        else{editor=editors[0];offset=editor.VerticalOffset;}
        var location=(DocumentLocation)editor.Tag!;var buffer=Session.Buffers.FirstOrDefault(b=>b.Side==side&&b.Path==location.Path);if(buffer==null)return;
        var height=Math.Max(1,editor.TextArea.TextView.DefaultLineHeight);var line=Math.Clamp((int)(offset/height)+1,1,editor.Document.LineCount);
        var view=State.ViewFor(side,buffer.Path);view.SourceHorizontalOffset=editor.HorizontalOffset;
        StoreReading(new(SourceLocation(buffer,editor.Document.GetLineByNumber(line).Offset),(offset%height)/height));
        NavigationChanged(side,true);
    }
    private void CapturePdfReading()
    {
        if(_rendering||_restoringLocations||_livePdfViewport==null||_livePdfImage==null||!double.IsFinite(_livePdfImage.Width)||!double.IsFinite(_livePdfImage.Height)||_livePdfImage.Width<=0||_livePdfImage.Height<=0)return;
        State.PdfView=new() {Zoom=_livePdfZoom,FitWidth=_pdfFitWidth,FitPage=_pdfFitPage,Page=Session.Project.PdfPage,
            ViewportX=Math.Clamp(_livePdfViewport.Offset.X/_livePdfImage.Width,0,1),ViewportY=Math.Clamp(_livePdfViewport.Offset.Y/_livePdfImage.Height,0,1)};
    }

    private void RestoreWorkspaceReading()
    {
        UpdateLayout();
        foreach(var side in Enum.GetValues<BookSide>())
        {
            var book=Session.BookFor(side);if(book==null)continue;
            var active=State.ResourceFor(side,book);if(active==null)continue;
            var path=State.Scope==BookViewScope.EntireEpub&&State.ReadingResources.TryGetValue(side,out var remembered)&&book.Documents.Any(d=>d.Path==remembered)?remembered:active;
            var view=State.ViewFor(side,path);var reading=view.Reading??(view.Position==null?null:new ReadingPosition(view.Position));
            if(reading?.Location is {} location)
            {
                if(CodeEditors.TryGetValue(side+":"+path,out var code))
                {
                    var buffer=Session.Open(side,path);var offset=ResolveSourceOffset(buffer,location,0);var line=code.Document.GetLineByOffset(offset).LineNumber;
                    var y=(line-1+reading.Fraction)*code.TextArea.TextView.DefaultLineHeight;
                    if(_codeBookScrolls.TryGetValue(side,out var outer)&&outer.Content is Control content)
                        outer.Offset=new(outer.Offset.X,(code.TranslatePoint(default,content)?.Y??0)+y);
                    else code.ScrollToVerticalOffset(y);
                    code.ScrollToHorizontalOffset(view.SourceHorizontalOffset);
                }
                var semantic=location.BlockIndex==null&&location.ElementId==null&&view.Position is {BlockIndex:not null} caret?caret:location;
                var index=semantic.BlockIndex;
                if(index==null)
                {using var model=new DesignDocument(Session.Open(side,path).ValidPreview);index=model.BlockAtAnchor(semantic.ElementId,semantic.SourceOffset);}
                if(index is {} block&&_designAnchors.TryGetValue((side,path,block),out var target)&&target.GetVisualAncestors().OfType<ScrollViewer>().FirstOrDefault() is {} scroll&&scroll.Content is Control surface)
                    scroll.Offset=new(scroll.Offset.X,(target.TranslatePoint(default,surface)?.Y??0)+reading.Fraction*target.Bounds.Height);
            }
        }
        foreach(var (key,target) in _designAnchors)
        {
            var selection=State.ViewFor(key.Side,key.Path).Selection;if(selection==null)continue;
            if(selection.Anchor.BlockIndex!=key.Index||selection.Active.BlockIndex!=key.Index)continue;
            var display=target as SelectableTextBlock??(target as Grid)?.Children.OfType<SelectableTextBlock>().FirstOrDefault();
            if(display==null)continue;display.SelectionStart=selection.Anchor.TextOffset;display.SelectionEnd=selection.Active.TextOffset;
            var designFocused=State.Editor==EditorView.Design||State.Editor==EditorView.Split&&State.ViewFor(key.Side,key.Path).ActiveSubview==EditorView.Design;
            if(_focusRestoredDocument&&State.ActiveSide==key.Side&&State.ActivePath==key.Path&&designFocused&&target is Grid cell&&cell.Children.OfType<TextBox>().FirstOrDefault() is {} edit)
            {display.IsVisible=false;edit.IsVisible=true;edit.Focus();edit.SelectionStart=selection.Anchor.TextOffset;edit.SelectionEnd=selection.Active.TextOffset;edit.CaretIndex=selection.Active.TextOffset;}
        }
        if(_focusRestoredDocument&&State.ActivePath is {} selected&&(State.Editor==EditorView.Code||State.Editor==EditorView.Split&&State.ViewFor(State.ActiveSide,selected).ActiveSubview==EditorView.Code)&&CodeEditors.TryGetValue(State.ActiveSide+":"+selected,out var activeCode))activeCode.TextArea.Focus();
        UpdateLayout();RestorePdfReading();UpdateLayout();
    }
    private void RestorePdfReading()
    {
        if(_livePdfViewport!=null&&_livePdfImage!=null&&double.IsFinite(_livePdfImage.Width)&&double.IsFinite(_livePdfImage.Height)&&State.PdfView.Page==Session.Project.PdfPage)
            _livePdfViewport.Offset=new(State.PdfView.ViewportX*Math.Max(0,_livePdfImage.Width),State.PdfView.ViewportY*Math.Max(0,_livePdfImage.Height));
    }
}
