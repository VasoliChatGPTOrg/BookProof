namespace Vipl.BookProof.Shell.Dialogs;

/// <summary>Book visibility stays editable offline. Activity never displays book content.</summary>
public sealed class AssistantPrivacyDialog : DialogView
{
    public const string Command = "assistant-privacy";

    public AssistantPrivacyDialog( AssistantAccess access )
    {
        ArgumentNullException.ThrowIfNull( access );
        CanResize = true;
        Title = ShellText.AssistantPrivacy;
        SizeToContent = SizeToContent.Height;
        Classes.Add( StudioClasses.RenameStyleDialog );
        var hidden = Forms.Register( "AssistantHideBook", new CheckBox
        {
            Content = WrappedText( ShellText.AssistantHideBook ),
            IsChecked = access.Hidden
        }, ShellText.AssistantHideBook );
        var activity = access.Activity;
        var granted = activity.Count( request => request.Granted );
        var summary = ControlsText.Format( ShellText.AssistantActivitySummary, granted, activity.Count - granted );
        var apply = Forms.Register( "AssistantPrivacyApply", Forms.PrimaryButton( ControlsText.Apply, () => hidden.IsChecked ) );
        Content = Forms.ScrollingForm( [ DialogTitle( Title ) ], apply,
            FormFields( WrappedText( ShellText.AssistantOffline ), hidden, WrappedText( summary ) ) );
    }
}
