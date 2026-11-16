using BookProof.Core;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    internal Func<SourceViewChoice,Task<SourceViewChoice?>>? SourceViewDialogOverride;
    private async Task EditSourceViewAsync()
    {
        if(CommandUnavailable("source-view-preferences") is {} reason){GlobalStatus.Text=reason;return;}
        var side=State.ActiveSide;var path=State.ActivePath!;var view=State.ViewFor(side,path);
        var current=new SourceViewChoice(view.SourceFontSize,view.SourceZoom,State.StackedSplits.GetValueOrDefault(side),view.ShowSourceOverview,view.SourceWordWrap,view.SourceIndentationSize,view.SourceTabsToSpaces,view.SourceFolding,view.SourceIndentationGuides,view.SourceMatchBrackets);
        var choice=SourceViewDialogOverride!=null?await SourceViewDialogOverride(current):await new SourceViewDialog(current).ShowDialog<SourceViewChoice?>(this);
        if(choice==null||_closed)return;
        CaptureWorkspaceReading();view.SourceFontSize=double.IsFinite(choice.FontSize)?Math.Clamp(choice.FontSize,8,72):13;
        view.SourceZoom=double.IsFinite(choice.Zoom)?Math.Clamp(choice.Zoom,.1,5):1;view.ShowSourceOverview=choice.Overview;view.SourceWordWrap=choice.WordWrap;view.SourceIndentationSize=Math.Clamp(choice.IndentationSize,2,8);view.SourceTabsToSpaces=choice.TabsToSpaces;view.SourceFolding=choice.Folding;view.SourceIndentationGuides=choice.Guides;view.SourceMatchBrackets=choice.MatchBrackets;State.StackedSplits[side]=choice.Stacked;
        await RefreshLiveAsync(false);GlobalStatus.Text="Code and Split view preferences updated";
    }
}
