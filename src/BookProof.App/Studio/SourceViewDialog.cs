using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;

namespace BookProof.App;

internal sealed record SourceViewChoice( double FontSize,
double Zoom,
bool Stacked,
bool Overview = false,
bool WordWrap = false,
int IndentationSize = 4,
bool TabsToSpaces = true,
bool Folding = false,
bool Guides = false,
bool MatchBrackets = true );
internal sealed class SourceViewDialog:StudioDialog
{
    internal SourceViewDialog( SourceViewChoice current )
    {
        Title = "Code and Split preferences";
        Width = 500;
        Height = 650;
        MinHeight = 420;
        MinWidth = 420;
        T Field<T>( string name, T field ) where T:Control
        {
            Register( name, field );
            AutomationProperties.SetName( field, field is ContentControl { Content:string label } ? label:name switch
            {
                "SourceFontSize" => "Code font size",
                "SourceZoom" => "Code scale percent",
                "SourceLayout" => "Split layout",
                "SourceIndentationSize" => "Indentation size in columns",
                _ => name
            } );
            return field;
        }
        var font = Field( "SourceFontSize", new NumericUpDown
        {
            Minimum = 8,
            Maximum = 72,
            Value = ( decimal ) current.FontSize
        } );
        var zoom = Field( "SourceZoom", new NumericUpDown
        {
            Minimum = 10,
            Maximum = 500,
            Value = ( decimal ) ( current.Zoom * 100 )
        } );
        var layout = Field( "SourceLayout", new ComboBox
        {
            ItemsSource = new[]
            {
                "Code beside Design",
                "Code above Design"
            },
            SelectedIndex = current.Stacked ? 1:0,
            HorizontalAlignment = HorizontalAlignment.Stretch
        } );
        var overview = Field( "SourceOverview", new CheckBox
        {
            Content = "Show source overview (line map)",
            IsChecked = current.Overview
        } );
        AutomationProperties.SetName( overview, "Show source overview" );
        ToolTip.SetTip( overview, "Optional line map for this resource. Click or use arrow keys to navigate source lines without changing text." );
        var wrap = Field( "SourceWordWrap", new CheckBox
        {
            Content = "Wrap source lines",
            IsChecked = current.WordWrap
        } );
        var indent = Field( "SourceIndentationSize",
new ComboBox
{
    ItemsSource = Enumerable.Range( 2, 7 ).ToArray(),
    SelectedItem = Math.Clamp( current.IndentationSize, 2, 8 ),
    HorizontalAlignment = HorizontalAlignment.Stretch
} );
        AutomationProperties.SetName( indent, "Indentation size in columns" );
        var spaces = Field( "SourceTabsToSpaces", new CheckBox
        {
            Content = "Use spaces when indenting",
            IsChecked = current.TabsToSpaces
        } );
        var folding = Field( "SourceFolding", new CheckBox
        {
            Content = "Enable XML/CSS folding",
            IsChecked = current.Folding
        } );
        var guides = Field( "SourceIndentationGuides", new CheckBox
        {
            Content = "Show indentation guides",
            IsChecked = current.Guides
        } );
        var matching = Field( "SourceMatchBrackets", new CheckBox
        {
            Content = "Highlight matching XML tags / CSS brackets",
            IsChecked = current.MatchBrackets
        } );
        var apply = Field( "SourceViewApply", new Button
        {
            Content = "Apply view",
            IsDefault = true,
            Classes =
            {
                "studio-primary"
            }
        } );
        var cancel = CancelButton();
        apply.Click += ( _, _ ) =>
        {
            if ( font.Value != null && zoom.Value != null )
            {
                Close( new SourceViewChoice( ( double ) font.Value.Value,
                ( double ) zoom.Value.Value / 100,
                layout.SelectedIndex == 1,
                overview.IsChecked == true,
                wrap.IsChecked == true,
                indent.SelectedItem is int size ? size:4,
                spaces.IsChecked == true,
                folding.IsChecked == true,
                guides.IsChecked == true,
                matching.IsChecked == true ) );
            }
        };
        var fields = new ScrollViewer
        {
            Content = new StackPanel
            {
                Margin = new Thickness( 24, 20 ),
                Spacing = 8,
                Children =
                {
                    new TextBlock
                    {
                        Text = "Code font size · active resource"
                    },
                    font,
                    new TextBlock
                    {
                        Text = "Code scale (%) · multiplies document zoom"
                    },
                    zoom,
                    new TextBlock
                    {
                        Text = "Split layout · active book source"
                    },
                    layout,
                    wrap,
                    new TextBlock
                    {
                        Text = "Indentation columns · Tab / Shift+Tab edit the draft"
                    },
                    indent,
                    spaces,
                    folding,
                    guides,
                    matching,
                    overview
                }
            }
        };
        var actions = StudioControls.Row( cancel, apply );
        actions.Margin = new Thickness( 24, 8, 24, 20 );
        actions.HorizontalAlignment = HorizontalAlignment.Right;
        Grid.SetRow( actions, 1 );
        Content = new Grid
        {
            RowDefinitions = new( "*,Auto" ),
            Children =
            {
                fields,
                actions
            }
        };
    }
}
