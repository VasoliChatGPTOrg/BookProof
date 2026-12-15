namespace Vipl.BookProof.SourceEditing;

public sealed class ScopedSourceCleanupOptionsDialog : DialogView
{
    public ScopedSourceCleanupOptionsDialog()
    {
        Title = SourceEditingText.PreviewCleanHTML;
        Classes.Add( StudioClasses.PresentationDialog );
        var fields = new SourceCleanupOptionsFields();
        Content = Forms.ScrollingForm( [ DialogTitle( Title ) ], Forms.PrimaryButton( ControlsText.Preview, () => fields.Options ), fields );
    }
}
