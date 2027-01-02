using Vipl.BookProof.Core;

namespace Vipl.BookProof.Shell.Dialogs;

/// <summary>A connection allows a client to ask. Only a separate affirmative decision releases a field.</summary>
public sealed class AssistantConsentDialog : DialogView
{
    public AssistantConsentDialog( AssistantReadRequest? request = null )
    {
        Title = request is null ? ShellText.AssistantConnect : ShellText.AssistantPermissions;
        SizeToContent = SizeToContent.Height;
        CanResize = true;
        Classes.Add( StudioClasses.RenameStyleDialog );
        var approve = Forms.Register( "AssistantAllow", Forms.PrimaryButton( request is null ? ShellText.AssistantConnect : ShellText.AssistantAllowOnce, () => true ) );
        approve.IsDefault = false;
        var deny = Forms.Register( "AssistantDeny", Forms.CancelButton() );
        deny.Content = ShellText.AssistantDeny;
        deny.IsDefault = true;
        var scope = request is null
            ? string.Join( " · ", ShellText.AssistantBookTitle, ShellText.AssistantDocumentCount )
            : Describe( request );
        Content = ChoiceForm( [
            DialogTitle( Title ),
            WrappedText( ShellText.AssistantLocal ),
            WrappedText( scope ),
            WrappedText( ControlsText.ReadOnly ),
            WrappedText( ShellText.AssistantAskEveryTime ),
            WrappedText( ShellText.AssistantClientWarning )
        ],
            null,
            deny,
            approve );
        Opened += ( _, _ ) => deny.Focus();
    }

    internal static string Describe( AssistantReadRequest request )
    {
        var ( endpoint, side, command ) = request;
        var field = command == AssistantRead.BookTitle ? ShellText.AssistantBookTitle : ShellText.AssistantDocumentCount;
        var source = side == BookSide.Revision ? ControlsText.Revision : ControlsText.Original;
        return string.Join( " · ", endpoint.Actor, endpoint.Destination.AbsoluteUri, source, field );
    }
}
