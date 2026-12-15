namespace Vipl.BookProof.App.Dialogs.Source;

internal sealed class ScopedSourceCleanupOptionsDialog : StudioDialog
{
    internal ScopedSourceCleanupOptionsDialog()
    {
        Title = UiText.PreviewCleanHTML;
        Classes.Add( StudioClasses.PresentationDialog );
        var fields = new SourceCleanupOptionsFields();
        Content = ScrollingForm( [ DialogTitle( Title ) ], PrimaryButton( ControlsText.Preview, () => fields.Options ), fields );
    }
}
