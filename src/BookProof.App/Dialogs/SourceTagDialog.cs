using Avalonia.Automation;

namespace BookProof.App.Dialogs;

internal sealed class SourceTagDialog : StudioDialog
{
    internal SourceTagDialog( bool wrap )
    {
        Classes.Add( "studio-source-tag-dialog" );
        Title = wrap ? UiText.WrapSourceSelection : UiText.RenameSourceElement;
        SizeToContent = SizeToContent.Height;
        var tag = new ComboBox
        {
            ItemsSource = wrap ? SourceStructure.InlineTags : SourceStructure.InlineTags.Concat( SourceStructure.ParagraphTags ).ToArray(),
            SelectedItem = wrap ? "span" : "strong",
            Classes = { "studio-source-tag-tag-choice" }
        };
        AutomationProperties.SetName( tag, UiText.XHTMLTag );
        var apply = new Button
        {
            Content = wrap ? UiText.WrapSelection : UiText.RenameElement,
            IsDefault = true,
            Classes = { "studio-primary" }
        };
        var cancel = CancelButton();
        apply.Click += ( _, _ ) =>
        {
            if ( tag.SelectedItem is string name )
            {
                Close( name );
            }
        };
        Content = new StackPanel
        {
            Classes = { "studio-dialog-panel", "studio-dialog-panel-loose" },
            Children =
            {
                new TextBlock
                {
                    Text = Title,
                    Classes = { "studio-dialog-title" }
                },
                new TextBlock
                {
                    Text = wrap ? UiText.WrapSelectionHelp : UiText.RenameElementHelp,
                    TextWrapping = TextWrapping.Wrap
                },
                tag,
                StudioControls.Row( cancel, apply )
            }
        };
    }
}
