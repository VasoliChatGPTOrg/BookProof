using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using BookProof.Core;

namespace BookProof.App;

internal sealed class SourceTagDialog:StudioDialog
{
    internal SourceTagDialog( bool wrap )
    {
        Title = wrap ? "Wrap source selection":"Rename source element";
        Width = 490;
        SizeToContent = SizeToContent.Height;
        var tag = new ComboBox
        {
            ItemsSource = wrap ? SourceStructure.InlineTags:SourceStructure.InlineTags.Concat( SourceStructure.ParagraphTags ).ToArray( ),
            SelectedItem = wrap ? "span":"strong",
            MinWidth = 150
        };
        AutomationProperties.SetName( tag, "XHTML tag" );
        var apply = new Button
        {
            Content = wrap ? "Wrap selection":"Rename element",
            IsDefault = true,
            Classes =
            {
                "studio-primary"
            }
        };
        var cancel = CancelButton( );
        apply.Click += ( _, _ )=>
        {
            if ( tag.SelectedItem is string name )
            {
                Close( name );
            }
        };
        Content = new StackPanel
        {
            Margin = new Thickness( 24 ),
            Spacing = 16,
            Children =
            {
                new TextBlock
                {
                    Text = Title,
                    FontSize = 20
                },
                new TextBlock
                {
                    Text = wrap ? "Wrap complete phrasing content inside the XHTML body. Text and existing markup are retained. The new semantic tag can change styling.":"Rename the element containing the source selection. Inline tags can become other supported inline tags; paragraphs and headings can become other paragraph/heading tags. IDs and all attributes are retained. CSS matching and semantics can change.",
                    TextWrapping = TextWrapping.Wrap
                },
                tag,
                StudioControls.Row( cancel, apply )
            }
        };
    }
}
