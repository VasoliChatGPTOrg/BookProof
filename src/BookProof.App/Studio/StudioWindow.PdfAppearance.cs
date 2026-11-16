using Avalonia.Automation;
using Avalonia.Controls;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private readonly SemaphoreSlim _pdfDisplayGate=new(1,1);
    private MenuItem PdfMenuItem(string id,string label,bool check=false)
    {
        var item=new MenuItem {Header=label};if(check)item.ToggleType=MenuItemToggleType.CheckBox;
        Track(id,item);item.Click+=async(_,_)=>await ExecuteAsync(id);RegisterViewCleanup(()=>Commands[id].Remove(item));return item;
    }
    private async Task TogglePdfNightColorsAsync()
    {
        if(Session.Project.PdfBytes==null){GlobalStatus.Text="Open a PDF first.";return;}
        CapturePdfReading();State.PdfView.NightColors=!State.PdfView.NightColors;Session.Touch();UpdatePdfAppearanceControls();
        await RenderLivePdfAsync();GlobalStatus.Text=State.PdfView.NightColors?"PDF night colors · display only · original PDF unchanged":"PDF original colors restored · original PDF unchanged";
    }
    private void UpdatePdfAppearanceControls()
    {
        UpdatePdfInspector();
        foreach(var item in (Commands.GetValueOrDefault("pdf-night-colors")??[]).OfType<MenuItem>())item.IsChecked=State.PdfView.NightColors;
        var appearance=State.PdfView.NightColors?"Night colors (display only; turn off to inspect original scan colors)":"Original scan colors";
        if(_livePdfZoomLabel!=null)
        {
            _livePdfZoomLabel.Text=(_pdfFitPage?"Fit page":_pdfFitWidth?"Fit width":$"{_livePdfZoom:P0}")+(State.PdfView.NightColors?" · Night colors (display only)":"");
            ToolTip.SetTip(_livePdfZoomLabel,appearance);AutomationProperties.SetHelpText(_livePdfZoomLabel,appearance);
        }
        if(_livePdfImage!=null)UpdatePdfReferenceRegion();
    }
}
