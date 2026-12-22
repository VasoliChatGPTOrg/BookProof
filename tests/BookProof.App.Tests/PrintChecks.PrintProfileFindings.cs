using Avalonia.Automation;

namespace Vipl.BookProof.App.Tests;

public sealed partial class PrintChecks
{
    /// <summary>A stylesheet whose paragraph rule states the indent and the space after a paragraph, beside the body's size and indent.</summary>
    private const string PrintParagraphCss = "body { font-size: 12pt; text-indent: 16px } p { text-indent: 0; margin: 0 0 0.5em }";

    /// <summary>A profile file with two refused values, one valid value, a setting, a rule field and a file field of a newer application.</summary>
    private const string RefusedPrintProfile = """
        { "format": "bookproof-print-profile", "version": 1, "id": "damaged", "name": "Damaged",
          "settings": { "gutter": 9.0E1, "size": "big", "leading": 1.3, "laterSetting": [ 1 ] },
          "rules": [ { "kind": "text", "enabled": true, "match": "--", "replacement": "-", "scope": "chapter" } ], "assets": {} }
        """;

    // Issue #444 (findings in the inspector; invalid values; the book's CSS for the inspector's resolver): a profile file
    // with refused values loads with the rest of its fields; the inspector lists each refused value, unsupported setting
    // and unknown field with its place; selecting a refused value shows its field and Enter moves there; the field says
    // which value it refused and what it inherits instead; the paragraph rule of the book's CSS is named as a source; a
    // reset is one undoable step; the refused values stay with the project as written; the book and draft are untouched.
    [ AvaloniaFact( DisplayName = "The print settings inspector lists a profile's refused values and unknown fields with their places, shows a refused value's field, and names the book's paragraph rule as a source" ) ]
    public void PrintProfileFindingsAndParagraphCss()
    {
        var ( studio, untouched ) = OpenPrintStyledBook( PrintParagraphCss );
        var panel = studio.PrintSettings;
        var findings = panel.Findings;

        Execute( studio, "workspace-print" );
        Execute( studio, "print-gutter" );
        Dispatcher.UIThread.RunJobs();

        // The paragraph rule of the book's CSS supplies the space after a paragraph and wins over the body's indent.
        panel.Reveal( PrintSettingCategory.Paragraphs );
        Assert.True( panel.StateOf( "spaceAfter" ) == FromBook( "spaceAfter", 0.5m, PrintSetupText.PrintSettingSourceParagraphRule ) && ( ( NumericUpDown ) panel.Editor( "spaceAfter" )! ).Value == 0.5m
            && panel.StateOf( "indent" ) == FromBook( "indent", 0m, PrintSetupText.PrintSettingSourceParagraphRule ) && !PrintProfiles.States( panel.Profile, "spaceAfter" ),
            "The paragraph rule of the book's CSS is not shown as the source: " + panel.StateOf( "spaceAfter" ) + " / " + panel.StateOf( "indent" ) );

        // A file with refused values loads with everything else it states, and every finding is listed with its place.
        ImportPrintProfileFile( studio, "refused.bpprint", RefusedPrintProfile );
        var imported = panel.Profile;
        Assert.True( imported.Id == "damaged" && PrintProfiles.Value( imported, "leading" ).Number == 1.3m && imported.Rules.Length == 1
            && panel.FindingsShown.SequenceEqual( [ "settings.gutter", "settings.size", "settings.laterSetting", "rules[0].scope", "assets" ] )
            && findings.Captions.SequenceEqual( [
                Refused( "gutter", "9.0E1" ),
                Refused( "size", "\"big\"" ),
                UiText.Format( PrintSetupText.PrintSettingsFindingUnsupportedSetting, "settings.laterSetting" ),
                UiText.Format( PrintSetupText.PrintSettingsUnsupportedField, "rules[0].scope" ),
                UiText.Format( PrintSetupText.PrintSettingsUnsupportedField, "assets" ) ] )
            && AutomationProperties.GetName( findings.List ) == UiText.Format( PrintSetupText.PrintSettingsFindingsHeading, 5 ),
            "The refused values, the unsupported setting or the unknown fields are not listed truthfully: " + string.Join( " | ", findings.Captions ) + " / " + studio.GlobalStatus.Text );

        // Selecting a refused value shows its field, which says what it refused and what it inherits instead; Enter moves there.
        Select( "settings.size" );
        var refusedSize = UiText.Format( PrintSetupText.PrintSettingStateRefused, "\"big\"", FromBook( "size", 12m, PrintSetupText.PrintSettingSourceStyleRule ) );
        Assert.True( panel.ShownCategory == PrintSettingCategory.Fonts && panel.StateOf( "size" ) == refusedSize && ( ( NumericUpDown ) panel.Editor( "size" )! ).Value == 12m
            && AutomationProperties.GetItemStatus( panel.Editor( "size" )! ) == refusedSize && panel.ResetOf( "size" )!.IsEnabled && findings.List.SelectedIndex == 1,
            "Selecting the refused size did not show its field with the refused value and the book's size: " + panel.StateOf( "size" ) );
        findings.List.ContainerFromIndex( findings.List.SelectedIndex )!.Focus();
        Dispatcher.UIThread.RunJobs();
        KeyStroke( studio, Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null );
        Dispatcher.UIThread.RunJobs();
        Assert.True( panel.Editor( "size" )!.IsKeyboardFocusWithin, "Enter on a refused value did not move to its field: " + TopLevel.GetTopLevel( findings.List )?.FocusManager.GetFocusedElement() );
        Select( "rules[0].scope" );
        Assert.True( panel.ShownCategory == PrintSettingCategory.Fonts, "Selecting a field this version does not know revealed a setting" );
        Select( "settings.gutter" );
        Assert.True( panel.ShownCategory == PrintSettingCategory.PageSetup
            && panel.StateOf( "gutter" ) == UiText.Format( PrintSetupText.PrintSettingStateRefused, "9.0E1", UiText.Format( PrintSetupText.PrintSettingStateInherited, Shown( "gutter", 4m ) ) ),
            "The refused gutter does not inherit its default: " + panel.StateOf( "gutter" ) );

        // The refused values stay with the project as written; resetting one field is one step that undo returns.
        Assert.True( studio.State.PrintProfile!.Contains( "\"gutter\": 9.0E1", StringComparison.Ordinal ) && studio.State.PrintProfile.Contains( "\"size\": \"big\"", StringComparison.Ordinal )
            && PrintProfileFile.Parse( studio.State.PrintProfile ) == imported,
            "The project did not keep the refused values as written" );
        panel.ResetOf( "gutter" )!.RaiseEvent( new( Button.ClickEvent ) );
        Assert.True( !panel.Profile.RefusedSettings.ContainsKey( "gutter" ) && panel.FindingsShown.Count == 4 && !panel.ResetOf( "gutter" )!.IsEnabled
            && panel.StateOf( "gutter" ) == UiText.Format( PrintSetupText.PrintSettingStateInherited, Shown( "gutter", 4m ) ),
            "Resetting the refused gutter did not remove it alone" );
        Assert.True( panel.UndoChange() && panel.Profile == imported && PrintProfileFile.Parse( studio.State.PrintProfile! ) == imported && panel.FindingsShown.Count == 5,
            "Undo did not return the refused gutter" );

        CloseUntouchedPrintBook( studio, untouched, "Reading the book's CSS, importing a profile or a reset changed a book or a draft" );
        return;

        PrintSettingDefinition Definition( string key ) => PrintSettingRegistry.Find( key )!;

        string Shown( string key, decimal value ) => PrintSettingText.Value( Definition( key ), PrintSettingValue.Of( value ) );

        string FromBook( string key, decimal value, string rule ) => UiText.Format( PrintSetupText.PrintSettingStateFromBookCss, Shown( key, value ), rule );

        string Refused( string key, string written ) =>
            UiText.Format( PrintSetupText.PrintSettingsFindingRefusedValue, PrintSettingText.Label( Definition( key ) ), "settings." + key, written );

        void Select( string path )
        {
            findings.List.SelectedIndex = findings.Shown.Select( finding => finding.Path ).ToList().IndexOf( path );
            Dispatcher.UIThread.RunJobs();
        }
    }
}
