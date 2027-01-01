namespace Vipl.BookProof.App.Tests;

public sealed partial class ShellChecks
{
    // #709. Book privacy remains available offline. Closing the dialog without Apply must keep the previous choice.
    [ AvaloniaFact( DisplayName = "Assistant privacy can hide the current book offline and cancel a later change" ) ]
    public void AssistantPrivacy()
    {
        var studio = StartupDemo();
        var ( dialog, command ) = OpenViewDialog<AssistantPrivacyDialog>( studio, AssistantPrivacyDialog.Command );
        var hidden = Find<CheckBox>( dialog, "AssistantHideBook" );
        Assert.False( hidden.IsChecked );
        hidden.IsChecked = true;
        ClickNamed( dialog, "AssistantPrivacyApply" );
        Pump( command );

        ( dialog, command ) = OpenViewDialog<AssistantPrivacyDialog>( studio, AssistantPrivacyDialog.Command );
        hidden = Find<CheckBox>( dialog, "AssistantHideBook" );
        Assert.True( hidden.IsChecked );
        hidden.IsChecked = false;
        dialog.Close();
        Pump( command );

        ( dialog, command ) = OpenViewDialog<AssistantPrivacyDialog>( studio, AssistantPrivacyDialog.Command );
        Assert.True( Find<CheckBox>( dialog, "AssistantHideBook" ).IsChecked );
        dialog.Close();
        Pump( command );
        studio.CloseTestSession();
    }
}
