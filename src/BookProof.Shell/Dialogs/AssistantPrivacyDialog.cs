using Avalonia.Automation;
using Vipl.BookProof.Core;

namespace Vipl.BookProof.Shell.Dialogs;

/// <summary>Book visibility stays editable offline. Activity never displays book content.</summary>
public sealed class AssistantPrivacyDialog : DialogView
{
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
        var history = Forms.Register( "AssistantRequests", new ListBox
        {
            IsVisible = activity.Count > 0
        }, ShellText.AssistantActivity );
        foreach ( var entry in activity.Reverse() )
        {
            var ( endpoint, side, command ) = entry.Request;
            var field = command == AssistantRead.BookTitle ? ShellText.AssistantBookTitle : ShellText.AssistantDocumentCount;
            var result = entry.Granted ? ShellText.AssistantGranted : ShellText.AssistantDenied;
            var source = side == BookSide.Revision ? ControlsText.Revision : ControlsText.Original;
            var text = string.Join( " · ", endpoint.Actor, endpoint.Destination.AbsoluteUri, source, field, ControlsText.ReadOnly, result );
            var item = new ListBoxItem
            {
                Content = WrappedText( text )
            };
            AutomationProperties.SetName( item, text );
            history.Items.Add( item );
        }
        var apply = Forms.Register( "AssistantPrivacyApply", Forms.PrimaryButton( ControlsText.Apply, () => hidden.IsChecked ) );
        Content = Forms.ScrollingForm( [ DialogTitle( Title ) ], apply,
            FormFields( WrappedText( ShellText.AssistantOffline ), hidden, WrappedText( summary ), history ) );
    }
}
