using Avalonia.Controls;
using Avalonia.Layout;
using BookProof.Core;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private Menu CompareOptionsMenu()
    {
        var root=Named("StudioComparisonOptions",new MenuItem { Header="Options ▾" });
        var scope=new MenuItem { Header="Text content" };
        foreach(var (label,id) in new[]{("Main text","compare-main"),("Footnotes/endnotes","compare-notes"),("Main text + footnotes","compare-all")})
        {
            var item=new MenuItem { Header=label,Tag=id,ToggleType=MenuItemToggleType.Radio,IsChecked=id=="compare-main" };
            scope.Items.Add(item);Track(id,item);
        }
        root.Items.Add(scope);
        var grouping=new MenuItem {Header="Group changes by file",ToggleType=MenuItemToggleType.CheckBox};Track("group-changes-file",grouping);root.Items.Add(grouping);
        foreach(var (label,id) in new[]{("Semantic text","semantic"),("Source diff","source-diff"),("Ignore whitespace","ignore-whitespace"),("Include hidden","include-hidden")})
        {var item=new MenuItem { Header=label,Tag=id };root.Items.Add(item);Track(id,item);}
        return new Menu { Items={root},VerticalAlignment=VerticalAlignment.Center };
    }

    private static string ContentScopeLabel(TextScope scope)=>scope switch {TextScope.Footnotes=>"Footnotes",TextScope.All=>"Main text + footnotes",_=>"Main text"};

    private void UpdateCompareScopeControls()
    {
        var scope=Session.Project.Options.Scope;
        foreach(var (id,value) in new[]{("compare-main",TextScope.MainText),("compare-notes",TextScope.Footnotes),("compare-all",TextScope.All)})
            foreach(var item in (Commands.GetValueOrDefault(id)??[]).OfType<MenuItem>())item.IsChecked=scope==value;
        var parent=this.FindControl<MenuItem>("StudioComparisonOptions")!;
        parent.Header=scope==TextScope.MainText?"Options ▾":scope==TextScope.Footnotes?"Options · Notes ▾":"Options · All text ▾";
        ToolTip.SetTip(parent,"Comparison content: "+ContentScopeLabel(scope)+". Current HTML / Entire EPUB only controls the document view.");
    }

    private async Task SetComparisonContentAsync(TextScope scope)
    {
        Session.Project.Options=Session.Project.Options with {Scope=scope};Session.Touch();
        await RefreshLiveAsync();
        GlobalStatus.Text="Comparison content: "+ContentScopeLabel(scope)+" · committed sources";
    }
}
