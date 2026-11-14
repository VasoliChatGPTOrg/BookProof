using Avalonia.Automation;
using Avalonia.Controls;
using BookProof.Core;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private static readonly (string Id,string Label,SyncPanes Group)[] SyncGroups=[
        ("sync-books","Original + Revision",SyncPanes.Books),
        ("sync-pdf-original","PDF + Original",SyncPanes.Pdf|SyncPanes.Original),
        ("sync-pdf-revision","PDF + Revision",SyncPanes.Pdf|SyncPanes.Revision),
        ("sync-all","PDF + Original + Revision",SyncPanes.All)];

    private Control SyncControl()
    {
        var button=EditorModeButton("sync","Sync");
        var menu=new ContextMenu();
        foreach(var (id,label,_) in SyncGroups)
        {
            var item=new MenuItem {Header=label,Tag=id,ToggleType=MenuItemToggleType.Radio};
            Track(id,item);menu.Items.Add(item);
        }
        button.ContextMenu=menu;return button;
    }
    private SyncPanes ActiveSyncPane=>_pdfFocused?SyncPanes.Pdf:State.ActiveSide==BookSide.Original?SyncPanes.Original:SyncPanes.Revision;
    private void SelectSyncGroup(SyncPanes group)
    {
        State.SyncGroup=group;State.FollowPdf=group.HasFlag(SyncPanes.Pdf);
        UpdateSyncControls();UpdateLivePdfControls();
        GlobalStatus.Text="Sync group: "+SyncGroups.Single(g=>g.Group==group).Label+" · excluded panes remain independent";
    }
    private void UpdateSyncControls()
    {
        var group=State.EffectiveSyncGroup;
        foreach(var (id,_,value) in SyncGroups)
            foreach(var item in (Commands.GetValueOrDefault(id)??[]).OfType<MenuItem>())item.IsChecked=value==group;
        var text="Sync group: "+SyncGroups.Single(g=>g.Group==group).Label+". Hidden or unloaded sources retain their preference.";
        foreach(var control in Commands.GetValueOrDefault("sync")??[])
        {ToolTip.SetTip(control,text);AutomationProperties.SetName(control,"Synchronization options");AutomationProperties.SetHelpText(control,text);}
    }
}
