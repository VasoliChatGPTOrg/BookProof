using Avalonia;
using Avalonia.Controls;
using Avalonia.Automation;
using Avalonia.Media;
using BookProof.Core;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private bool _findReplacementComplete;
    private DraftReplacementPlan? _replacementUndo;

    private async Task PreviewFindReplacementAsync(bool all)
    {
        await FindTask;
        if(!ReferenceEquals(_findSession,Session))throw new InvalidOperationException("Run Find in the current session before replacing.");
        if(all&&!_findReplacementComplete)throw new InvalidOperationException("Replace all requires complete results without truncation, skipped resources or cross-file/unmapped matches. Narrow the search and retry.");
        var list=this.FindControl<ListBox>("StudioFindResults")!;
        var hits=(all?list.Items.OfType<FindPanelResult>():list.SelectedItem is FindPanelResult selected?[selected]:Array.Empty<FindPanelResult>()).Select(row=>row.Target).OfType<SourceSearchMatch>().ToArray();
        var plan=Session.PreviewReplacement(hits,this.FindControl<TextBox>("StudioReplace")!.Text??"");
        var dialog=new Window {Name="StudioReplacementPreview",Title="Preview replacement",Width=900,Height=620,MinWidth=600,MinHeight=400,WindowStartupLocation=WindowStartupLocation.CenterOwner,Classes={"studio"}};
        var names=new NameScope();NameScope.SetNameScope(dialog,names);var pages=new TabControl();
        foreach(var edit in plan.Edits)
        {
            var grid=new Grid {ColumnDefinitions=new("*,*"),Margin=new Thickness(8)};
            var before=new TextBox {Text=edit.Before,IsReadOnly=true,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,PlaceholderText="Before",Margin=new Thickness(0,0,4,0)};AutomationProperties.SetName(before,"Before · "+edit.Path);grid.Children.Add(before);
            var after=new TextBox {Text=edit.After,IsReadOnly=true,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,PlaceholderText="After",Margin=new Thickness(4,0,0,0)};AutomationProperties.SetName(after,"After · "+edit.Path);Grid.SetColumn(after,1);grid.Children.Add(after);
            var first=0;while(first<edit.Before.Length&&first<edit.After.Length&&edit.Before[first]==edit.After[first])first++;before.CaretIndex=Math.Min(first,edit.Before.Length);after.CaretIndex=Math.Min(first,edit.After.Length);
            pages.Items.Add(new TabItem {Header=edit.Path+$" · {edit.Matches}",Content=grid});
        }
        var apply=new Button {Name="StudioConfirmReplacement",Content="Apply to drafts",IsDefault=true};var cancel=new Button {Name="StudioCancelReplacement",Content="Cancel",IsCancel=true};
        names.Register(apply.Name!,apply);names.Register(cancel.Name!,cancel);apply.Click+=(_,_)=>dialog.Close(true);cancel.Click+=(_,_)=>dialog.Close(false);
        var layout=new Grid {RowDefinitions=new("Auto,*,Auto"),Margin=new Thickness(12)};
        layout.Children.Add(new TextBlock {Text=$"{plan.Matches} matches · {plan.Edits.Count} files · Before / After · literal replacement text (no regex substitution)\nChanges remain source drafts. Undo replacement restores this entire batch; Apply drafts commits it.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,8)});
        Grid.SetRow(pages,1);layout.Children.Add(pages);var buttons=new StackPanel {Orientation=Avalonia.Layout.Orientation.Horizontal,Spacing=8,HorizontalAlignment=Avalonia.Layout.HorizontalAlignment.Right,Children={cancel,apply}};Grid.SetRow(buttons,2);layout.Children.Add(buttons);dialog.Content=layout;
        if(!await dialog.ShowDialog<bool>(this))return;
        _replacementUndo=Session.ApplyReplacement(plan);UpdateReplacementUndo();await RefreshLiveAsync();QueueFind(true);
        GlobalStatus.Text=$"Replaced {plan.Matches} matches in {plan.Edits.Count} revision draft files · Undo replacement restores the batch";
    }

    private async Task UndoFindReplacementAsync()
    {
        if(_replacementUndo==null)return;
        Session.ApplyReplacement(_replacementUndo);_replacementUndo=null;UpdateReplacementUndo();await RefreshLiveAsync();QueueFind(true);GlobalStatus.Text="Replacement batch undone · other drafts retained";
    }
    private void UpdateReplacementUndo()
    {foreach(var control in Commands.GetValueOrDefault("undo-replacement")??[])control.IsEnabled=_replacementUndo!=null;}
}
