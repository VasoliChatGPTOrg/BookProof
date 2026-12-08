using Avalonia.Automation;

namespace Vipl.BookProof.App.Dialogs;

internal sealed class SourceTagDialog : StudioDialog
{
    internal SourceTagDialog( bool wrap )
    {
        Classes.Add( StudioClasses.SourceTagDialog );
        Title = wrap ? UiText.WrapSourceSelection : UiText.RenameSourceElement;
        SizeToContent = SizeToContent.Height;
        var tag = new ComboBox
        {
            ItemsSource = wrap ? SourceStructure.InlineTags : SourceStructure.InlineTags.Concat( SourceStructure.ParagraphTags ).ToArray(),
            SelectedItem = wrap ? "span" : "strong",
            Classes = { StudioClasses.SourceTagTagChoice }
        };
        AutomationProperties.SetName( tag, UiText.XHTMLTag );
        var apply = new Button
        {
            Content = wrap ? UiText.WrapSelection : UiText.RenameElement,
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
        Content = ScrollingForm( [ DialogTitle( Title ), WrappedText( wrap ? UiText.WrapSelectionHelp : UiText.RenameElementHelp ) ], apply, FormFields( tag ) );
    }
}
