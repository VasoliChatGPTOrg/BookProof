using Avalonia.Automation;
using Vipl.BookProof.BlockEditing;

namespace Vipl.BookProof.SourceEditing;

public sealed class SourceTagDialog : DialogView
{
    public SourceTagDialog( bool wrap )
    {
        CanResize = true;
        Classes.Add( StudioClasses.SourceTagDialog );
        Title = wrap ? SourceEditingText.WrapSourceSelection : SourceEditingText.RenameSourceElement;
        SizeToContent = SizeToContent.Height;
        var tag = new ComboBox
        {
            ItemsSource = wrap ? SourceTags.InlineTags : SourceTags.InlineTags.Concat( SourceTags.ParagraphTags ).ToArray(),
            SelectedItem = wrap ? "span" : "strong",
            Classes = { StudioClasses.SourceTagTagChoice }
        };
        AutomationProperties.SetName( tag, SourceEditingText.XHTMLTag );
        var apply = new Button
        {
            Content = wrap ? SourceEditingText.WrapSelection : SourceEditingText.RenameElement,
            IsDefault = true,
            Classes = { StudioClasses.Primary }
        };
        apply.Click += ( _, _ ) =>
        {
            if ( tag.SelectedItem is string name )
            {
                Close( name );
            }
        };
        Content = Forms.ScrollingForm( [ DialogTitle( Title ), WrappedText( wrap ? SourceEditingText.WrapSelectionHelp : SourceEditingText.RenameElementHelp ) ], apply, FormFields( tag ) );
    }
}
