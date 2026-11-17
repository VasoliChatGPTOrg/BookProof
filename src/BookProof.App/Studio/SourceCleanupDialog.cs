using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using BookProof.Core;

namespace BookProof.App;

internal sealed class SourceCleanupDialog:StudioDialog
{
    internal SourceCleanupDialog( string source )
    {
        Title = "Preview Clean HTML";
        Width = 1040;
        Height = 720;
        MinWidth = 680;
        MinHeight = 460;
        var empty = new CheckBox
        {
            Content = "Remove empty class attributes",
            IsChecked = true
        };
        var duplicate = new CheckBox
        {
            Content = "Remove repeated class tokens"
        };
        var emphasis = new CheckBox
        {
            Content = "Convert b/i to semantic strong/em"
        };
        var summary = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap
        };
        var changes = new ListBox
        {
            MinHeight = 70,
            MaxHeight = 150
        };
        TextBox Source( string name, string value )
        {
            var box = new TextBox
            {
                Text = value,
                IsReadOnly = true,
                AcceptsReturn = true,
                TextWrapping = TextWrapping.NoWrap,
                FontFamily = new FontFamily( "monospace" )
            };
            AutomationProperties.SetName( box, name );
            ScrollViewer.SetHorizontalScrollBarVisibility( box, Avalonia.Controls.Primitives.ScrollBarVisibility.Auto );
            return box;
        }
        var before = Source( "Current XHTML source", source );
        var after = Source( "Proposed XHTML source", source );
        var columns = new Grid
        {
            ColumnDefinitions = new( "*,*" ),
            ColumnSpacing = 12
        };
        columns.Children.Add( before );
        Grid.SetColumn( after, 1 );
        columns.Children.Add( after );
        var apply = new Button
        {
            Content = "Use preview as draft",
            IsDefault = true,
            Classes =
            {
                "studio-primary"
            }
        };
        var cancel = CancelButton();
        SourceCleanupPreview? preview = null;
        void Refresh()
        {
            preview = SourceCleanup.Preview( source, new( empty.IsChecked == true, duplicate.IsChecked == true, emphasis.IsChecked == true ) );
            after.Text = preview.After;
            changes.ItemsSource = preview.Changes.Select( c => $"Source offset {c.Start}: {c.Description} · {c.Before} → {c.After}" ).ToArray();
            summary.Text = $"{preview.Changes.Count} proposed edits · text nodes unchanged · no elements removed or reordered. Class attributes and emphasis tags may change CSS matching, accessibility semantics and appearance. Review the exact source below. Committed EPUB stays unchanged until Apply drafts.";
            apply.IsEnabled = preview.Changes.Count > 0;
        }
        empty.IsCheckedChanged += ( _, _ ) => Refresh();
        duplicate.IsCheckedChanged += ( _, _ ) => Refresh();
        emphasis.IsCheckedChanged += ( _, _ ) => Refresh();
        apply.Click += ( _, _ ) => Close( preview );
        var panel = new Grid
        {
            Margin = new Thickness( 20 ),
            RowDefinitions = new( "Auto,Auto,Auto,Auto,*,Auto" ),
            RowSpacing = 10
        };
        panel.Children.Add( new TextBlock
        {
            Text = "Clean HTML · review before changing the draft",
            FontSize = 20
        } );
        void Add( Control control, int row )
        {
            Grid.SetRow( control, row );
            panel.Children.Add( control );
        }
        Add( new WrapPanel
        {
            Children =
            {
                empty,
                duplicate,
                emphasis
            }
        }, 1 );
        Add( summary, 2 );
        Add( changes, 3 );
        Add( columns, 4 );
        Add( StudioControls.Row( cancel, apply ), 5 );
        Content = panel;
        Refresh();
    }
}
