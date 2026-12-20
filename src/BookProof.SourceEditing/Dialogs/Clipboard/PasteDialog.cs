using Vipl.BookProof.BlockEditing;

namespace Vipl.BookProof.SourceEditing;

public sealed class PasteDialog : DialogView
{
    public PasteDialog( SanitizedClipboard content )
    {
        CanResize = true;
        Classes.Add( StudioClasses.PasteDialog );
        Title = ControlsText.PasteWithOptions;
        SizeToContent = SizeToContent.Height;
        var modes = Forms.ChoiceField( "PasteMode",
            [
                new( PasteMode.PlainText, SourceEditingText.PastePlainText ),
                new( PasteMode.SupportedFormatting, SourceEditingText.PasteSupportedFormatting ),
                new( PasteMode.MatchTargetStyle, SourceEditingText.PasteMatchTargetStyle )
            ],
            PasteMode.MatchTargetStyle,
            SourceEditingText.PasteMode );
        var preview = Forms.TextField( "PastePreview", content.Text, SourceEditingText.PastePreview );
        preview.IsReadOnly = true;
        preview.AcceptsReturn = true;
        preview.TextWrapping = TextWrapping.Wrap;
        preview.Classes.Add( StudioClasses.PastePreview );
        var apply = new Button
        {
            Content = SourceEditingText.Paste,
            Classes = { StudioClasses.Primary },
            IsDefault = true
        };
        apply.Click += ( _, _ ) => Close( ( ( DialogOption<PasteMode> ) modes.SelectedItem! ).Value );
        Content = Forms.ScrollingForm( [ DialogTitle( Title ), WrappedText( SourceEditingText.PasteSanitizationHelp ) ], apply, FormFields( modes, preview ) );
    }
}
