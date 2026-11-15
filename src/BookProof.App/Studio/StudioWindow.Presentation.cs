using BookProof.Core;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    internal Func<DocumentPresentation,double,Task<PresentationChoice?>>? PresentationDialogOverride;
    private async Task EditPresentationAsync(bool reset)
    {
        if(CommandUnavailable("document-view-preferences") is {} reason){GlobalStatus.Text=reason;return;}
        var side=State.ActiveSide;var paper=DocumentPresentation.Normalize(State.PresentationFor(side));
        var zoom=State.ViewFor(side,State.ActivePath!).Zoom;
        var choice=reset?new PresentationChoice(new(),1):PresentationDialogOverride!=null?await PresentationDialogOverride(paper,zoom):await new PresentationDialog(paper,zoom).ShowDialog<PresentationChoice?>(this);
        if(choice==null||_closed)return;
        CaptureWorkspaceReading();State.Presentations[side]=DocumentPresentation.Normalize(choice.Paper);
        foreach(var resource in Session.BookFor(side)!.GetResourceCatalog().Where(r=>r.IsText))State.ViewFor(side,resource.Path).Zoom=double.IsFinite(choice.Zoom)?Math.Clamp(choice.Zoom,.1,5):1;
        await RefreshLiveAsync(false);GlobalStatus.Text=reset?"Document paper and zoom reset":"Document view preferences updated · EPUB content unchanged";
    }
}
