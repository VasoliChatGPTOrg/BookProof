using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using Avalonia.LogicalTree;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    // Issue #416 ("compact Margins dropdown with common named presets, visual diagrams, exact values, current selection and
    // More/Custom"; "Change updates preview; explicit apply/save, undo or revert profile, no author CSS edits"; "printer
    // capability warning"): the V17 margin menu opens from the Page Layout ribbon at every supported width and stays inside
    // the window. A preset moves the text area the preview draws, Custom margins reveals the editable edges in the inspector,
    // which the command also does from the command search, and margins inside the printer's edge are named under the pages.
    // The ribbon and the inspector edit the one profile of the project; the book and its drafts never change.
    private void PrintMarginChecks() => PrintBookCheck( "The Margins button opens the presets at every width, a preset moves the text area of the preview, and Custom margins reveals editable edges that warn about the printer's own edge",
        [],
        ( studio, preview ) =>
    {
        var panel = studio.PrintSettings;
        foreach ( var width in new[] { 480d, 1440d } )
        {
            ResizeStudio( studio, width );
            var gallery = OpenMargins();
            var presets = Presets( gallery );
            Check( presets.Select( preset => preset.Tag ).SequenceEqual( PrintMargins.All.Select( preset => preset.Id ) )
                   && presets.Single( preset => preset.Classes.Contains( StudioClasses.Selected ) ).Tag is "mirrored-book",
                $"The Margins button does not open every preset with the current one marked at {width}" );
            Check( gallery.Bounds.Width > 0 && gallery.Bounds.Width <= studio.ClientSize.Width && presets.All( preset => preset.Bounds.Right <= gallery.Bounds.Width + 0.5 ),
                $"The margin presets do not fit a window of {width}: {gallery.Bounds.Width}" );
            CloseMargins();
        }

        // A preset is one step of the inspector's history, and the preview's text area follows it.
        var initial = panel.Profile;
        Click( Presets( OpenMargins() ).Single( preset => preset.Tag is "wide" ) );
        Pump( studio.WhenIdleAsync() );
        Check( PrintProfiles.Value( panel.Profile, PrintMargins.SettingKey ).Text == "wide" && studio.GlobalStatus.Text!.Contains( PrintSettingText.Margins( PrintMargins.Find( "wide" )!, PaperUnit.Millimeter ), StringComparison.Ordinal ),
            "A picked preset was not stated with its exact values: " + studio.GlobalStatus.Text );
        Check( TextArea() == ExpectedTextArea( "wide" ), $"The preview does not draw the text area of the picked margins: {TextArea()}" );
        Check( panel.UndoChange() && panel.Profile == initial, "One undo did not return the margins" );
        Pump( studio.WhenIdleAsync() );
        Check( TextArea() == ExpectedTextArea( "mirrored-book" ), "The preview did not follow the undone margins" );

        // Custom margins closes the menu and reveals the edges with the focus on the presets; an edge edited there reaches the preview.
        Click( OpenMargins().GetLogicalDescendants().OfType<Button>().Single( button => AutomationProperties.GetName( button ) == PrintSetupText.PrintMarginCustomCommand ) );
        Dispatcher.UIThread.RunJobs();
        Check( !Menu().Flyout!.IsOpen && panel.ShownCategory == PrintSettingCategory.PageSetup && panel.MarginPickerOf( PrintMargins.SettingKey ) is { Presets.IsFocused: true },
            "Custom margins did not close the menu and reveal the margins in the inspector" );
        var picker = panel.MarginPickerOf( PrintMargins.SettingKey )!;
        picker.Right.Value = 2;
        Pump( studio.WhenIdleAsync() );
        Check( PrintProfiles.Value( panel.Profile, PrintMargins.SettingKey ).Text == "custom:18000,2000,22000,23000,mirrored" && TextArea() == ExpectedTextArea( "custom:18000,2000,22000,23000,mirrored" ),
            "The edited edge did not become custom margins of the preview" );
        Check( preview.ProblemText.Contains( PrintSetupText.PrintPreviewTextInPrinterMargin, StringComparison.Ordinal ), "Text in the edge the printer cannot print is not named under the page: " + preview.ProblemText );
        SaveCapture( studio, "print-margin-warning.png" );

        // The same edge is allowed for a printer without a margin of its own, and the command search still finds the command.
        StatePrint( studio, ( "hardMargin", PrintSettingValue.Of( 0m ) ) );
        Pump( studio.WhenIdleAsync() );
        Check( !preview.ProblemText.Contains( PrintSetupText.PrintPreviewTextInPrinterMargin, StringComparison.Ordinal ), "A printer that prints to the edge is still warned about" );
        Check( studio.SearchCommandsFor( PrintSetupText.PrintCommandMargins ).Any( match => match is { Id: "print-margins", DisabledReason: null } ), "The command search does not find Margins" );
        return;

        PrintBox TextArea() => preview.ShownUnits[ 0 ].Guides.Single( guide => guide.Kind == PrintGuideKind.Text ).Box;

        PrintBox ExpectedTextArea( string margins ) => PrintPreviewGuides.ForPage( PrintProfiles.Set( panel.Profile, PrintMargins.SettingKey, PrintSettingValue.Of( margins ) ),
            0,
            preview.Artifacts!.PageWidthMicrometers,
            preview.Artifacts.PageHeightMicrometers ).Text;

        SplitButton Menu() => studio.Commands[ "print-margins" ].OfType<SplitButton>().Last();

        Control OpenMargins() => OpenPrintMargins( studio );

        void CloseMargins()
        {
            Menu().Flyout!.Hide();
            Dispatcher.UIThread.RunJobs();
        }

        static Button[] Presets( Control gallery ) => [ .. gallery.GetLogicalDescendants().OfType<UniformGrid>().Single().Children.OfType<Button>() ];

        static void Click( Button button )
        {
            button.RaiseEvent( new( Button.ClickEvent ) );
            Dispatcher.UIThread.RunJobs();
        }
    } );

    /// <summary>Opens the presets from the Page Layout ribbon as a click does, also from a group a narrow ribbon folds, and returns their panel laid out.</summary>
    private static Control OpenPrintMargins( StudioWindow studio )
    {
        OpenRibbonGroup( SelectRibbonPage( studio, StudioRibbonTab.PageLayout ), UiText.PrintGroupPageSetup );
        var menu = studio.Commands[ "print-margins" ].OfType<SplitButton>().Last();
        menu.RaiseEvent( new( SplitButton.ClickEvent ) );
        Dispatcher.UIThread.RunJobs();
        var gallery = ( Control ) ( ( Flyout ) menu.Flyout! ).Content!;
        Check( menu.Flyout!.IsOpen && TopLevel.GetTopLevel( gallery ) is { IsVisible: true }, "The Margins button did not open its presets" );
        TopLevel.GetTopLevel( gallery )!.UpdateLayout();
        return gallery;
    }
}
