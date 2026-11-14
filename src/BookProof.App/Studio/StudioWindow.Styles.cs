using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using BookProof.Core;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private string _selectedStyleId="body";
    internal Func<NamedStyle,Task<NamedStyle?>>? StyleDialogOverride;

    private Control StyleGalleryContent(IReadOnlyList<NamedStyle> styles)
    {
        var cards=new StackPanel { Orientation=Orientation.Horizontal, Spacing=4 };
        foreach(var id in new[]{"body","heading-1","quote"})
        {
            var style=styles.First(s=>s.Id==id);
            var button=Cmd("select-style:"+style.Id,style.Name);
            button.Content=new StackPanel { Spacing=3, Children={new TextBlock { Text=style.Id=="heading-1"?"AaBb":"AaBbCc", FontFamily=Serif, FontSize=style.Id=="heading-1"?19:16, FontWeight=style.Id=="heading-1"?FontWeight.Bold:FontWeight.Normal, FontStyle=style.Id=="quote"?FontStyle.Italic:FontStyle.Normal },new TextBlock { Text=style.Name, FontSize=10 } } };
            button.Classes.Remove("studio-command");button.Classes.Add("studio-style-card");button.Classes.Set("selected",_selectedStyleId==id);button.MinWidth=86;
            cards.Children.Add(button);
        }
        var choices=new ComboBox { ItemsSource=styles, SelectedItem=styles.FirstOrDefault(s=>s.Id==_selectedStyleId), Width=155, MinHeight=27 };
        Avalonia.Automation.AutomationProperties.SetName(choices,"All paragraph styles");
        choices.SelectionChanged+=(_,_)=>{if(!_rendering&&choices.SelectedItem is NamedStyle style)_selectedStyleId=style.Id;};
        cards.Children.Add(new StackPanel { Spacing=2, Children={choices,Row(Cmd("modify-style","Modify…","stylesheet"),Cmd("new-style","New…","plus"))} });
        return cards;
    }

    private void UpdateStyleCatalog()
    {
        var catalog=Session.Project.After is {} book?BookStyles.Catalog(book):BookStyles.Defaults;
        this.FindControl<ContentControl>("StudioStyleGallery")!.Content=StyleGalleryContent(catalog);
    }

    private async Task EditNamedStyleAsync(bool create)
    {
        var book=Session.Project.After??throw new InvalidOperationException("Open a revision EPUB first.");
        var style=BookStyles.Catalog(book).FirstOrDefault(s=>s.Id==_selectedStyleId)??BookStyles.Defaults[0];
        if(create)
        {
            var id=Guid.NewGuid().ToString("N");
            style=BookStyles.Copy(style) with { Id="user-"+id, Name="New style", ClassName="bp-user-"+id, Tag=style.Tag??"p" };
        }
        var selected=StyleDialogOverride!=null?await StyleDialogOverride(style):await new StyleEditorDialog(style,create).ShowDialog<NamedStyle?>(this);
        if(selected==null)return;
        await Session.ModifyStyleAsync(selected);_selectedStyleId=selected.Id;await RefreshLiveAsync();
        GlobalStatus.Text=$"Saved style: {selected.Name} · {selected.Selector} · reusable CSS";
    }
}
