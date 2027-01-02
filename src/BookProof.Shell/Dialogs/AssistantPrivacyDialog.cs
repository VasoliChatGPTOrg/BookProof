using Avalonia.Automation;

namespace Vipl.BookProof.Shell.Dialogs;

/// <summary>Book visibility stays editable offline. Activity never displays book content.</summary>
public sealed class AssistantPrivacyDialog : DialogView
{
    public AssistantPrivacyDialog( AssistantAccess access, bool activityFirst = false )
    {
        ArgumentNullException.ThrowIfNull( access );
        CanResize = true;
        Title = activityFirst ? ShellText.AssistantActivity : ShellText.AssistantPrivacy;
        SizeToContent = SizeToContent.Height;
        Classes.Add( StudioClasses.RenameStyleDialog );
        var hidden = Forms.Register( "AssistantHideBook", new CheckBox
        {
            Content = WrappedText( ShellText.AssistantHideBook ),
            IsChecked = access.Hidden
        }, ShellText.AssistantHideBook );
        DialogOption<AssistantLimit>[] limits = [
            new( AssistantLimit.Connection, ShellText.AssistantConnectionSettings ),
            new( AssistantLimit.Ask, ShellText.AssistantAskEveryTime ),
            new( AssistantLimit.Block, ControlsText.Off )
        ];
        var settings = access.Settings;
        var title = Forms.ChoiceField( "AssistantTitleLimit", limits, settings.BookTitle, ShellText.AssistantBookTitle );
        var count = Forms.ChoiceField( "AssistantCountLimit", limits, settings.DocumentCount, ShellText.AssistantDocumentCount );
        var activity = access.Activity;
        var granted = activity.Count( request => request.Granted );
        var summary = ControlsText.Format( ShellText.AssistantActivitySummary, granted, activity.Count - granted );
        var history = Forms.Register( "AssistantRequests", new ListBox
        {
            IsVisible = activity.Count > 0
        }, ShellText.AssistantActivity );
        foreach ( var entry in activity.Reverse() )
        {
            var result = entry.Granted ? ShellText.AssistantGranted : ShellText.AssistantDenied;
            var text = string.Join( " · ", AssistantConsentDialog.Describe( entry.Request ), ControlsText.ReadOnly, result );
            var item = new ListBoxItem
            {
                Content = WrappedText( text )
            };
            AutomationProperties.SetName( item, text );
            history.Items.Add( item );
        }
        var apply = Forms.Register( "AssistantPrivacyApply", Forms.PrimaryButton( ControlsText.Apply, () => new AssistantPrivacySettings( hidden.IsChecked == true, Selected( title ), Selected( count ) ) ) );
        var settingsFields = FormFields( hidden, Field( ShellText.AssistantBookTitle, title ), Field( ShellText.AssistantDocumentCount, count ) );
        var decisions = FormFields( WrappedText( summary ), history );
        Content = Forms.ScrollingForm( [ DialogTitle( Title ) ], apply,
            FormFields( WrappedText( access.ConnectionStatus ), activityFirst ? decisions : settingsFields, activityFirst ? settingsFields : decisions ) );
    }

    private static AssistantLimit Selected( ComboBox field ) => ( field.SelectedItem as DialogOption<AssistantLimit> )?.Value ?? AssistantLimit.Block;
}
