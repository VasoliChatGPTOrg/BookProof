namespace Vipl.BookProof.App.Dialogs.Clipboard;

internal sealed class PasteDialog : StudioDialog
{
    internal PasteDialog( SanitizedClipboard content )
    {
        Classes.Add( "studio-paste-dialog" );
        Title = UiText.PasteWithOptions;
        SizeToContent = SizeToContent.Height;
        var modes = ChoiceField( "PasteMode",
            new DialogOption<PasteMode>[]
        {
            new( PasteMode.PlainText, UiText.PastePlainText ),
            new( PasteMode.SupportedFormatting, UiText.PasteSupportedFormatting ),
            new( PasteMode.MatchTargetStyle, UiText.PasteMatchTargetStyle )
        },
            PasteMode.MatchTargetStyle,
            UiText.PasteMode );
        var preview = TextField( "PastePreview", content.Text, UiText.PastePreview );
        preview.IsReadOnly = true;
        preview.AcceptsReturn = true;
        preview.TextWrapping = TextWrapping.Wrap;
        preview.Classes.Add( "studio-paste-preview" );
        var apply = new Button
        {
            Content = UiText.Paste,
            Classes = { "studio-primary" },
            IsDefault = true
        };
        apply.Click += ( _, _ ) => Close( ( ( DialogOption<PasteMode> ) modes.SelectedItem! ).Value );
        Content = ScrollingForm( [ DialogTitle( Title ), WrappedText( UiText.PasteSanitizationHelp ) ], apply, FormFields( modes, preview ) );
    }
}
