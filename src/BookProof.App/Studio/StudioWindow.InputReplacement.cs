using Avalonia;
using Avalonia.Controls;
using BookProof.Core;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    internal Func<string,string[],Task<string?>>? OpenPathOverride;
    internal Func<string,string,Task<string?>>? SavePathOverride;
    internal Func<Task<string>>? PdfReplacementChoiceOverride;
    private bool ReplacementSessionCurrent(EditingSession session)
    {
        if(!_closed&&!FileWriteInProgress&&ReferenceEquals(session,Session))return true;
        GlobalStatus.Text="Input opening canceled because the current session changed or a file write started.";return false;
    }
    internal async Task OpenBookFromPathAsync(BookSide side,string path)
    {
        if(FileWriteInProgress)return;var session=Session;var candidate=await Task.Run(()=>Book.LoadAsync(path));
        if(side==BookSide.Revision&&!candidate.IsEpub)throw new InvalidDataException("The revision must be an EPUB. The current session has not been changed.");
        if(!ReplacementSessionCurrent(session)||!await ConfirmLiveReplacementAsync()||!ReplacementSessionCurrent(session))return;
        await LoadBookAsync(side,candidate);
    }
    private static async Task<(int Count,string Identity)> PreparePdfAsync(byte[] bytes)
    {
        if(bytes.LongLength>768L*1024*1024)throw new InvalidDataException("PDF exceeds the 768 MiB limit.");
        var prepared=await Task.Run(()=>{using var stream=new MemoryStream(bytes);return (Count:PDFtoImage.Conversion.GetPageCount(stream),Identity:Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)));});
        if(prepared.Count<1)throw new InvalidDataException("PDF has no readable pages.");return prepared;
    }
    internal async Task OpenPdfFromPathAsync(string path)
    {
        if(FileWriteInProgress)return;var session=Session;
        if(new FileInfo(path).Length>768L*1024*1024)throw new InvalidDataException("PDF exceeds the 768 MiB limit.");
        var bytes=await File.ReadAllBytesAsync(path);var prepared=await PreparePdfAsync(bytes);if(!ReplacementSessionCurrent(session))return;
        if(session.Project.PdfBytes!=null&&(session.Dirty||session.HasDrafts))
        {
            var version=session.ChangeVersion;var choice=PdfReplacementChoiceOverride!=null?await PdfReplacementChoiceOverride():await ShowPdfReplacementDialogAsync();
            if(!ReplacementSessionCurrent(session)||session.ChangeVersion!=version){GlobalStatus.Text="Project changed while confirming PDF replacement. Open again.";return;}
            if(choice=="save"){await SaveLiveAsync();if(!ReplacementSessionCurrent(session)||session.Dirty||session.HasDrafts)return;}
            else if(choice!="replace")return;
        }
        if(ReplacementSessionCurrent(session))await LoadLivePdfAsync(bytes,Path.GetFileName(path),sourcePath:path,prepared:prepared);
    }
    private Task<string> ShowPdfReplacementDialogAsync()
    {
        var dialog=new Window {Name="StudioReplacePdfDialog",Classes={"studio"},Title="Replace source PDF",Width=540,SizeToContent=SizeToContent.Height,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var panel=new StackPanel {Margin=new Thickness(20),Spacing=16};panel.Children.Add(new TextBlock {Text="Save the current project before replacing the PDF? Replace without saving retains all book drafts, but resets calibration and PDF verification for the new scan.",TextWrapping=Avalonia.Media.TextWrapping.Wrap});var choices=Row();
        foreach(var (label,value) in new[]{("Save project","save"),("Replace without saving","replace"),("Cancel","cancel")}){var button=new Button {Content=label};button.Click+=(_,_)=>dialog.Close(value);choices.Children.Add(button);}panel.Children.Add(choices);dialog.Content=panel;return dialog.ShowDialog<string>(this);
    }
}
