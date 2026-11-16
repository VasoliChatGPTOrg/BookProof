using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using BookProof.Core;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    internal Task MoveDocumentTabAsync(DocumentLocation location,int direction)
    {
        if(Session.BookFor(location.Side) is not {} book)return Task.CompletedTask;
        var paths=State.OpenDocumentPathsFor(location.Side,book);return ReorderDocumentTabAsync(location,paths.ToList().IndexOf(location.Path)+direction);
    }
    internal Task ReorderDocumentTabAsync(DocumentLocation location,int index)
    {
        if(FileWriteInProgress||_closingDocument||Session.BookFor(location.Side) is not {} book)return Task.CompletedTask;
        var paths=State.OpenDocumentPathsFor(location.Side,book).ToList();var old=paths.IndexOf(location.Path);if(old<0||index<0||index>=paths.Count||old==index)return Task.CompletedTask;
        CaptureWorkspaceReading();CancelSynchronization();paths.RemoveAt(old);paths.Insert(index,location.Path);State.OpenDocuments[location.Side]=paths;
        UpdateActiveDocumentTabs();GlobalStatus.Text=$"Moved {location.Path} to tab {index+1} · drafts retained";return Task.CompletedTask;
    }
    internal async Task OpenDocumentTabAsync(DocumentLocation location)
    {
        if(FileWriteInProgress||_closingDocument||Session.BookFor(location.Side) is not {} book||!WorkspaceState.IsTextResource(book,location.Path))return;
        CaptureWorkspaceReading();CancelSynchronization();ActivateBookSource(location.Side,location.Path);State.OpenDocumentPathsFor(location.Side,book);_focusRestoredDocument=true;await RefreshLiveAsync(false);
    }
    private void AttachDocumentTabOrdering(TabItem tab,DocumentLocation location)
    {
        var left=new MenuItem {Header="Move tab left",InputGesture=new KeyGesture(Key.PageUp,KeyModifiers.Control|KeyModifiers.Shift)};
        var right=new MenuItem {Header="Move tab right",InputGesture=new KeyGesture(Key.PageDown,KeyModifiers.Control|KeyModifiers.Shift)};
        left.Click+=async(_,_)=>{DocumentTabActionTask=MoveDocumentTabAsync(location,-1);await DocumentTabActionTask;};right.Click+=async(_,_)=>{DocumentTabActionTask=MoveDocumentTabAsync(location,1);await DocumentTabActionTask;};
        tab.ContextMenu!.Items.Add(new Separator());tab.ContextMenu.Items.Add(left);tab.ContextMenu.Items.Add(right);
        tab.ContextMenu.Opening+=(_,_)=>
        {
            var paths=Session.BookFor(location.Side) is {} book?State.OpenDocumentPathsFor(location.Side,book):[];var index=paths.ToList().IndexOf(location.Path);
            left.IsEnabled=!FileWriteInProgress&&!_closingDocument&&index>0;right.IsEnabled=!FileWriteInProgress&&!_closingDocument&&index>=0&&index<paths.Count-1;
        };
        if(tab.Header is not Control handle)return;
        Point? start=null;var dragging=false;
        handle.PointerPressed+=(_,e)=>
        {
            if(FileWriteInProgress||_closingDocument||!e.GetCurrentPoint(handle).Properties.IsLeftButtonPressed)return;
            start=e.GetPosition(DocumentTabs);dragging=false;e.Pointer.Capture(handle);e.Handled=true;
        };
        handle.PointerMoved+=(_,e)=>
        {
            if(start is not {} origin)return;var point=e.GetPosition(DocumentTabs);dragging|=Math.Abs(point.X-origin.X)+Math.Abs(point.Y-origin.Y)>8;tab.Classes.Set("studio-tab-dragging",dragging);
        };
        handle.PointerReleased+=async(_,e)=>
        {
            if(start==null)return;var moved=dragging;var point=e.GetPosition(DocumentTabs);start=null;dragging=false;tab.Classes.Remove("studio-tab-dragging");e.Pointer.Capture(null);e.Handled=true;
            if(!moved){DocumentTabActionTask=OpenDocumentTabAsync(location);await DocumentTabActionTask;return;}
            if(!new Rect(DocumentTabs.Bounds.Size).Contains(point))return;
            var tabs=DocumentTabs.Items.OfType<TabItem>().ToArray();var old=Array.IndexOf(tabs,tab);var insertion=tabs.TakeWhile(item=>item.TranslatePoint(new(item.Bounds.Width/2,0),DocumentTabs) is not {} center||point.X>center.X).Count();
            if(insertion>old)insertion--;DocumentTabActionTask=ReorderDocumentTabAsync(location,Math.Clamp(insertion,0,tabs.Length-1));await DocumentTabActionTask;
        };
        handle.PointerCaptureLost+=(_,_)=>{start=null;dragging=false;tab.Classes.Remove("studio-tab-dragging");};
    }
}
