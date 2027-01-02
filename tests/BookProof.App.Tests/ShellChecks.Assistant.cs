namespace Vipl.BookProof.App.Tests;

public sealed partial class ShellChecks
{
    // #709. Book privacy remains available offline. Closing the dialog without Apply must keep the previous choice.
    [ AvaloniaFact( DisplayName = "Assistant privacy can hide the current book offline and cancel a later change" ) ]
    public void AssistantPrivacy()
    {
        var studio = StartupDemo();
        var ( dialog, command ) = OpenViewDialog<AssistantPrivacyDialog>( studio, "assistant-privacy" );
        var hidden = Find<CheckBox>( dialog, "AssistantHideBook" );
        Assert.False( hidden.IsChecked );
        // #725. Both field limits must survive Apply, and cancelling an edit must keep the saved decisions.
        Find<ComboBox>( dialog, "AssistantTitleLimit" ).SelectedIndex = 2;
        Find<ComboBox>( dialog, "AssistantCountLimit" ).SelectedIndex = 1;
        hidden.IsChecked = true;
        ClickNamed( dialog, "AssistantPrivacyApply" );
        Pump( command );

        ( dialog, command ) = OpenViewDialog<AssistantPrivacyDialog>( studio, "assistant-privacy" );
        hidden = Find<CheckBox>( dialog, "AssistantHideBook" );
        Assert.True( hidden.IsChecked );
        Find<ComboBox>( dialog, "AssistantTitleLimit" ).SelectedIndex = 0;
        hidden.IsChecked = false;
        dialog.Close();
        Pump( command );

        ( dialog, command ) = OpenViewDialog<AssistantPrivacyDialog>( studio, "assistant-privacy" );
        Assert.Equal( 2, Find<ComboBox>( dialog, "AssistantTitleLimit" ).SelectedIndex );
        Assert.Equal( 1, Find<ComboBox>( dialog, "AssistantCountLimit" ).SelectedIndex );
        Assert.True( Find<CheckBox>( dialog, "AssistantHideBook" ).IsChecked );
        dialog.Close();
        Pump( command );
        studio.CloseTestSession();
    }
}
