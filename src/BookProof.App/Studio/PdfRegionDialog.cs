using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using BookProof.Core;

namespace BookProof.App;

internal sealed class PdfRegionDialog : Window
{
    internal PdfRegionDialog(PdfReferenceRegion current,int pages)
    {
        Classes.Add("studio");Title="PDF reference region";Width=460;Height=500;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var names=new NameScope();NameScope.SetNameScope(this,names);var fields=new Dictionary<string,NumericUpDown>();
        var form=new StackPanel {Margin=new Thickness(24),Spacing=10};
        form.Children.Add(new TextBlock {Text=$"Reference rectangle · PDF page {current.Page}",FontSize=20});
        form.Children.Add(new TextBlock {Text="Enter percentages of the scanned page measured from its top-left corner. This is a manual reference, not OCR or proof of textual equivalence.",TextWrapping=TextWrapping.Wrap});
        foreach(var (key,value) in new[]{("X",current.X),("Y",current.Y),("Width",current.Width),("Height",current.Height)})
        {
            var field=new NumericUpDown {Minimum=0,Maximum=100,Value=(decimal)(value*100),Increment=1,Name="Region"+key};names.Register(field.Name,field);AutomationProperties.SetName(field,key+" percent of PDF image");fields[key]=field;
            form.Children.Add(StudioWindow.Row(new TextBlock {Text=key+" (%)",Width=90},field));
        }
        var error=new TextBlock {TextWrapping=TextWrapping.Wrap};form.Children.Add(error);
        var apply=new Button {Content="Set reference rectangle",IsDefault=true,Name="RegionApply",Classes={"studio-primary"}};names.Register(apply.Name,apply);
        PdfReferenceRegion Candidate()=>current with {X=(double)(fields["X"].Value??0)/100,Y=(double)(fields["Y"].Value??0)/100,Width=(double)(fields["Width"].Value??0)/100,Height=(double)(fields["Height"].Value??0)/100};
        void Validate(){var valid=fields.Values.All(f=>f.Value!=null)&&Candidate().IsValid(pages);apply.IsEnabled=valid;error.Text=valid?"":"Use a nonempty rectangle completely inside the page.";}
        var cancel=new Button {Content="Cancel",IsCancel=true};cancel.Click+=(_,_)=>Close();apply.Click+=(_,_)=>{if(Candidate().IsValid(pages))Close(Candidate());};
        form.Children.Add(StudioWindow.Row(cancel,apply));Content=form;foreach(var field in fields.Values)field.ValueChanged+=(_,_)=>Validate();Validate();
    }
}
