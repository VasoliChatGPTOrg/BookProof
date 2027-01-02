namespace Vipl.BookProof.App.Tests;

public sealed partial class ShellChecks
{
    // #761. Refusing the assistant access to this book must not refuse a person's command on the same passage.
    [ Trait( "Category", "WindowsAcceptance" ) ]
    [ AvaloniaFact( DisplayName = "A hidden book keeps manual formatting available and local privacy controls while connection stays disabled" ) ]
    public void AssistantPrivacyKeepsManualFormatting()
    {
        const string paragraph = "<p>Manual changes stay local.</p>";
        var studio = OpenBooks( Sample( "original.html" ), TwoChapterBook( paragraph, "<p>Another chapter.</p>" ), "edit" );
        var ( original, revision ) = SnapshotBooks( studio );
        studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
        var other = studio.Session.Open( BookSide.Revision, "second.xhtml" );
        var pending = other.Draft.Replace( "Another chapter", "Unrelated draft", StringComparison.Ordinal );
        studio.Session.UpdateDraft( other, pending );
        var ( consent, connecting ) = OpenViewDialog<AssistantConsentDialog>( studio, AssistantCommands.Connect );
        Assert.False( Find<Button>( consent, "AssistantAllow" ).IsDefault );
        ClickNamed( consent, "AssistantDeny" );
        Pump( connecting );
        var ( privacy, applying ) = OpenViewDialog<AssistantPrivacyDialog>( studio, "assistant-permissions" );
        Find<CheckBox>( privacy, "AssistantHideBook" ).IsChecked = true;
        ClickNamed( privacy, "AssistantPrivacyApply" );
        Pump( applying );

        SelectRibbonPage( studio, StudioRibbonTab.Home );
        foreach ( var command in AssistantCommands.Definitions )
        {
            var blocked = command.Id == AssistantCommands.Connect;
            Assert.Equal( blocked ? ShellText.AssistantHideBook : null, studio.CommandUnavailable( command.Id ) );
            Assert.NotEmpty( studio.Commands[ command.Id ] );
            Assert.All( studio.Commands[ command.Id ], control => Assert.Equal( !blocked, control.IsEnabled ) );
        }

        var editor = OpenInCode( studio, BookSide.Revision, "book.xhtml" );
        var before = editor.Text;
        Assert.Contains( paragraph, before, StringComparison.Ordinal );
        SelectRevisionCode( studio, "book.xhtml", before.IndexOf( "Manual", StringComparison.Ordinal ), "Manual".Length );
        Execute( studio, "bold" );
        var expected = before.Replace( paragraph, "<p><b>Manual</b> changes stay local.</p>", StringComparison.Ordinal );
        Assert.Equal( expected, studio.Session.Open( BookSide.Revision, "book.xhtml" ).Draft );
        SaveCapture( studio, "win19-761-manual-formatting.png" );

        var ( activity, closing ) = OpenViewDialog<AssistantPrivacyDialog>( studio, AssistantCommands.Activity );
        Assert.True( Find<CheckBox>( activity, "AssistantHideBook" ).IsChecked );
        var empty = ControlsText.Format( ShellText.AssistantActivitySummary, 0, 0 );
        Assert.Contains( activity.GetVisualDescendants().OfType<TextBlock>(), text => text.Text == empty );
        SaveCapture( activity, "win19-761-hidden-book-activity.png" );
        Find<CheckBox>( activity, "AssistantHideBook" ).IsChecked = false;
        ClickNamed( activity, "AssistantPrivacyApply" );
        Pump( closing );
        Assert.Null( studio.CommandUnavailable( AssistantCommands.Connect ) );
        Assert.All( studio.Commands[ AssistantCommands.Connect ], control => Assert.True( control.IsEnabled ) );
        Assert.Equal( pending, studio.Session.Open( BookSide.Revision, "second.xhtml" ).Draft );
        Assert.True( Preserved( studio.Session.Project.Before!, original ) );
        Assert.True( Preserved( studio.Session.Project.After!, revision ) );
        studio.CloseTestSession();
    }
}
