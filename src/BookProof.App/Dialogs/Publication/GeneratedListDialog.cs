namespace Vipl.BookProof.App.Dialogs.Publication;

/// <summary>Previews the lines a generated list will hold; nothing is written until Insert.</summary>
internal sealed class GeneratedListDialog : StudioDialog
{
    internal GeneratedListDialog( string title, string message, IReadOnlyList<string> lines )
    {
        Title = title;
        Name = "StudioGeneratedListDialog";
        Classes.Add( "studio-rename-style-dialog" );
        SizeToContent = SizeToContent.Height;
        var preview = new ListBox
        {
            Name = "GeneratedListPreview",
            ItemsSource = lines
        };
        StudioControls.Describe( preview, title );
        Content = ScrollingForm( [ DialogTitle( Title ), StudioControls.WrappedText( message ) ], PrimaryButton( UiText.Insert, () => true ), preview );
    }
}
