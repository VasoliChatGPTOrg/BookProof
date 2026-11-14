using Avalonia.Controls;
using Avalonia.Automation;
using BookProof.Core;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private void FilterLiveChanges()
    {
        var list=this.FindControl<ListBox>("StudioChanges")!;
        var filter=this.FindControl<ComboBox>("StudioReviewFilter")!.SelectedIndex;
        var query=this.FindControl<TextBox>("StudioChangeSearch")!.Text??"";
        var all=_liveComparison?.Changes??[];
        var visible=all.Where(c=>filter==0||(filter==1?!Session.Project.Reviewed.Contains(c.Fingerprint):Session.Project.Reviewed.Contains(c.Fingerprint)))
            .Where(c=>(c.BeforeText+" "+c.AfterText+" "+c.Kind).Contains(query,StringComparison.OrdinalIgnoreCase)).ToList();
        var wasRendering=_rendering;_rendering=true;
        try
        {
            list.ItemsSource=null;list.Items.Clear();list.ItemsSource=visible;
            _liveChange=visible.FirstOrDefault(c=>c.Fingerprint==_liveChange?.Fingerprint)??visible.FirstOrDefault();
            list.SelectedItem=_liveChange;
            this.FindControl<TextBlock>("StudioChangeCount")!.Text=$"{visible.Count} of {all.Count} changes";
            var reviewed=all.Count(c=>Session.Project.Reviewed.Contains(c.Fingerprint));
            this.FindControl<TextBlock>("StudioReviewedCount")!.Text=$"{reviewed} reviewed";
            this.FindControl<TextBlock>("StudioReviewProgressLabel")!.Text=$"{reviewed} of {all.Count} reviewed";
            this.FindControl<ProgressBar>("StudioReviewProgress")!.Value=all.Count==0?0:100d*reviewed/all.Count;
        }
        finally{_rendering=wasRendering;}
        if(!wasRendering)UpdateLiveCorrection();
    }
    private void UpdateLiveCorrection()
    {
        this.FindControl<TextBox>("StudioBeforeChange")!.Text=_liveChange?.BeforeText??"";
        this.FindControl<TextBox>("StudioAfterChange")!.Text=_liveChange?.AfterText??"";
        this.FindControl<TextBlock>("StudioCorrectionCaption")!.Text=_liveChange==null?"No selected change":$"Change {_liveChange.Number} of {_liveComparison?.Changes.Count??0} · {_liveChange.Kind} · {(Session.Project.Reviewed.Contains(_liveChange.Fingerprint)?"Reviewed":"Pending")}";
        foreach(var button in (Commands.GetValueOrDefault("reviewed")??[]).OfType<Button>())
        {
            var label=_liveChange!=null&&Session.Project.Reviewed.Contains(_liveChange.Fingerprint)?"Mark pending":"Mark reviewed";
            button.Content=Row(Glyph("reviewed"),Text(label));AutomationProperties.SetName(button,label);ToolTip.SetTip(button,label);
        }
        foreach(var id in new[]{"accept","reviewed","restore","apply-next"})
            foreach(var control in Commands.GetValueOrDefault(id)??[])control.IsEnabled=_liveChange!=null;
    }
    private void MoveLiveChange(int delta)
    {
        var list=this.FindControl<ListBox>("StudioChanges")!;
        if(list.ItemCount==0)return;
        list.SelectedIndex=Math.Clamp(list.SelectedIndex+delta,0,list.ItemCount-1);
        if(list.SelectedItem!=null)list.ScrollIntoView(list.SelectedItem);
    }
}
