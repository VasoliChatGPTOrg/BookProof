namespace Vipl.BookProof.App.Dialogs.Publication;

/// <summary>Previews the lines a generated list will hold; nothing is written until Insert.</summary>
internal sealed class GeneratedListDialog : StudioDialog
{
    internal GeneratedListDialog( string title, string message, IReadOnlyList<string> lines )
    {
        Title = title;
        Name = "StudioGeneratedListDialog";
        Classes.Add( StudioClasses.RenameStyleDialog );
        SizeToContent = SizeToContent.Height;
        var preview = new ListBox
        {
            Name = "GeneratedListPreview",
            ItemsSource = lines
        };
        Describe( preview, title );
        Content = ScrollingForm( [ DialogTitle( Title ), WrappedText( message ) ], PrimaryButton( ControlsText.Insert, () => true ), preview );
    }
}
