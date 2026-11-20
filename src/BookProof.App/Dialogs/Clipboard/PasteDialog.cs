namespace BookProof.App.Dialogs.Clipboard;

internal sealed class PasteDialog : StudioDialog
{
    private sealed record ModeChoice( PasteMode Mode, string Label )
    {
        public override string ToString() => Label;
    }

    internal PasteDialog( SanitizedClipboard content )
    {
        Classes.Add( "studio-paste-dialog" );
        Title = UiText.PasteWithOptions;
        SizeToContent = SizeToContent.Height;
        var modes = Register( "PasteMode",
            new ComboBox
            {
                ItemsSource = new ModeChoice[]
            {
                new( PasteMode.PlainText, UiText.PastePlainText ),
                new( PasteMode.SupportedFormatting, UiText.PasteSupportedFormatting ),
                new( PasteMode.MatchTargetStyle, UiText.PasteMatchTargetStyle )
            },
                SelectedIndex = 2,
                HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch
            },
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
        apply.Click += ( _, _ ) => Close( ( ( ModeChoice ) modes.SelectedItem! ).Mode );
        Content = new StackPanel
        {
            Classes = { "studio-dialog-panel", "studio-dialog-panel-loose" },
            Children =
            {
                DialogTitle( UiText.PasteWithOptions ),
                WrappedText( UiText.PasteSanitizationHelp ),
                modes,
                preview,
                StudioControls.Row( CancelButton(), apply )
            }
        };
    }
}
