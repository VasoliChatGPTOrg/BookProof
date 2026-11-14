using System.Globalization;
using Avalonia.Automation;
using Avalonia.Controls;
using BookProof.Core;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private bool _updatingZoom;
    private void AttachZoomActions()
    {
        ZoomSlider.PropertyChanged+=async(_,e)=>{if(e.Property==Slider.ValueProperty&&!_updatingZoom)await ExecuteAsync("zoom-active");};
    }
    private void UpdateZoomStatus()
    {
        if(Mockup||Session==null)return;
        _updatingZoom=true;
        try
        {
            var available=State.PdfFocused?Session.Project.PdfBytes!=null:State.ActivePath!=null&&Session.BookFor(State.ActiveSide)!=null;
            var zoom=State.PdfFocused?_livePdfZoom:State.ActivePath is {} path?State.ViewFor(State.ActiveSide,path).Zoom:1;
            ZoomSlider.IsEnabled=available&&!FileWriteInProgress;ZoomSlider.Maximum=Math.Max(State.PdfFocused?400:500,Math.Ceiling(zoom*100));ZoomSlider.Value=zoom*100;
            ZoomLabel.Text=Math.Round(zoom*100).ToString(CultureInfo.InvariantCulture)+"%";
            var label=(State.PdfFocused?"PDF":State.ActiveSide.ToString())+" zoom · "+ZoomLabel.Text;
            ToolTip.SetTip(ZoomSlider,label);AutomationProperties.SetName(ZoomSlider,label);AutomationProperties.SetName(ZoomLabel,label);
        }
        finally{_updatingZoom=false;}
    }
    private async Task SetActiveZoomAsync(double zoom)
    {
        CaptureWorkspaceReading();
        if(State.PdfFocused)
        {_pdfFitWidth=_pdfFitPage=false;_livePdfZoom=Math.Clamp(zoom,.1,4);ApplyLivePdfZoom();RestorePdfReading();}
        else if(State.ActivePath is {} path&&Session.BookFor(State.ActiveSide) is {} book)
        {
            foreach(var resource in book.GetResourceCatalog().Where(r=>r.IsText))State.ViewFor(State.ActiveSide,resource.Path).Zoom=Math.Clamp(zoom,.1,5);
            await RefreshLiveAsync(false);
        }
        UpdateZoomStatus();
    }
}
