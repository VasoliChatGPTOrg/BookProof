namespace Vipl.BookProof.RichContent;

/// <summary>Previews the lines a generated list will hold; nothing is written until Insert.</summary>
public sealed class GeneratedListDialog : DialogView
{
    public GeneratedListDialog( string title, string message, IReadOnlyList<string> lines )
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
        Content = Forms.ScrollingForm( [ DialogTitle( Title ), WrappedText( message ) ], Forms.PrimaryButton( ControlsText.Insert, () => true ), preview );
    }
}
