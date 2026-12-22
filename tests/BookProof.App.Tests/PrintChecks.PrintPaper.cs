using Avalonia.LogicalTree;

namespace Vipl.BookProof.App.Tests;

public sealed partial class PrintChecks
{
    // Issue #415 ("compact Page Layout Size dropdown with only favorites/recent/common (A4/A5/A3/B5/Letter etc), More paper
    // sizes opens searchable categorized picker with exact dimensions, standard/region, preview, orientation, custom
    // format"; "accessible keyboard/touch"; "independent of installed printer"): the V17 paper menu opens for the page and
    // for the sheet at every supported width and stays inside the window. A picked size is the size the preview prints on.
    // The catalog behind the menu states typed dimensions with their orientation in one undoable step, and the size it
    // stated is then offered by the menu. The book and its drafts never change.
    [ AvaloniaFact( DisplayName = "The Size buttons offer the paper sizes at every width, a picked size is the one the preview prints on, and the paper catalog states typed dimensions with their orientation in one step" ) ]
    public void PrintPaperChecks() => PrintBookCheck( [],
        ( studio, preview ) =>
    {
        var panel = studio.PrintSettings;
        CheckSizes( "print-paper", OpenPaperMenu, "A5" );
        CheckSizes( "print-sheet-size", OpenSheetSizeMenu, "A4" );

        var initial = panel.Profile;
        ClickPrintMenu( PrintMenuChoices( OpenPaperMenu( studio ) ).Single( size => size.Tag is "B5" ) );
        Pump( studio.WhenIdleAsync() );
        Assert.True( Page() == ( 176_000, 250_000 ), $"The preview does not print on the picked size: {Page()}" );
        Assert.True( panel.UndoChange() && panel.Profile == initial, "One undo did not return the size" );
        Pump( studio.WhenIdleAsync() );

        // A cancelled catalog states nothing; a used one states its dimensions as they were typed.
        InvokeTextDialogButton( OpenPaperCatalog( studio, PrintSetupText.PaperMenuMore ), ControlsText.Cancel, studio.WhenIdleAsync() );
        Assert.True( panel.Profile == initial && Page() == ( 148_000, 210_000 ), "The cancelled catalog changed the profile or the print" );
        var dialog = OpenPaperCatalog( studio, PrintSetupText.PaperMenuCustom );
        var catalog = ViewOf<PaperCatalogDialog>( dialog );
        Assert.True( catalog.CustomWidth.IsKeyboardFocusWithin, "Custom dimensions does not start at the width" );
        ( catalog.CustomWidth.Value, catalog.CustomHeight.Value ) = ( 240, 170 );
        InvokeTextDialogButton( dialog, PrintSetupText.PaperPickerApplyCustom, studio.WhenIdleAsync() );
        Assert.True( Page() == ( 240_000, 170_000 ), $"The preview does not print on the typed dimensions: {Page()}" );
        Assert.True( PrintMenuChoices( OpenPaperMenu( studio ) ).Single( size => size.Classes.Contains( StudioClasses.Selected ) ).Tag is "custom:170000x240000",
            "The menu does not offer the size used last" );
        ClosePrintMenu( studio, "print-paper" );
        Assert.True( panel.UndoChange() && panel.Profile == initial, "One undo did not return the size and its orientation" );
        Assert.True( studio.SearchCommandsFor( PrintSetupText.PrintCommandPaper ).Any( match => match is { Id: "print-paper", DisabledReason: null } ), "The command search does not find Paper size" );
        return;

        ( long, long ) Page() => ( preview.Artifacts!.PageWidthMicrometers, preview.Artifacts.PageHeightMicrometers );

        void CheckSizes( string command, Func<StudioWindow, Control> open, string current ) => CheckPrintMenuAtWidths( studio,
            command,
            open,
            ( sizes, width ) =>
            {
                Assert.True( sizes.Length <= PaperCatalog.ShortListLimit && PaperCatalog.Common.All( common => sizes.Any( size => Equals( size.Tag, common.Id ) ) ),
                    $"{command} does not offer the few common sizes at {width}: {string.Join( ' ', sizes.Select( size => size.Tag ) )}" );
                Assert.True( Equals( sizes.Single( size => size.Classes.Contains( StudioClasses.Selected ) ).Tag, current ), $"{command} does not mark the current size at {width}" );
            } );
    } );

    private static Control OpenPaperMenu( StudioWindow studio ) => OpenPrintMenu( studio, StudioRibbonTab.PageLayout, UiText.PrintGroupPageSetup, "print-paper" );

    private static Control OpenSheetSizeMenu( StudioWindow studio ) => OpenPrintMenu( studio, StudioRibbonTab.PrintOutput, UiText.PrintGroupSheet, "print-sheet-size" );

    /// <summary>Opens the paper catalog for the page through a line of the Size menu.</summary>
    private static Window OpenPaperCatalog( StudioWindow studio, string line )
    {
        ClickPrintMenu( OpenPaperMenu( studio ).GetLogicalDescendants().OfType<Button>().Single( button => button.GetLogicalDescendants().OfType<TextBlock>().Any( text => text.Text == line ) ) );
        WaitForUi( () => ViewWindows<PaperCatalogDialog>( studio ).Any() );
        return ViewWindows<PaperCatalogDialog>( studio ).Single();
    }

    /// <summary>Opens the menu of a print ribbon button as a click does, also from a group a narrow ribbon folds, and returns its panel laid out.</summary>
    private static Control OpenPrintMenu( StudioWindow studio, StudioRibbonTab tab, string group, string command )
    {
        OpenRibbonGroup( SelectRibbonPage( studio, tab ), group );
        var button = PrintMenu( studio, command );
        button.RaiseEvent( new( SplitButton.ClickEvent ) );
        Dispatcher.UIThread.RunJobs();
        var menu = ( Control ) ( ( Flyout ) button.Flyout! ).Content!;
        Assert.True( button.Flyout!.IsOpen && TopLevel.GetTopLevel( menu ) is { IsVisible: true }, $"The ribbon button {command} did not open its menu" );
        TopLevel.GetTopLevel( menu )!.UpdateLayout();
        return menu;
    }

    private static SplitButton PrintMenu( StudioWindow studio, string command ) => studio.Commands[ command ].OfType<SplitButton>().Last();

    private static void ClosePrintMenu( StudioWindow studio, string command )
    {
        PrintMenu( studio, command ).Flyout!.Hide();
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>
    /// Opens a menu of the print ribbon in the narrowest window and in one of the usual width. Its choices have to fit the window both
    /// times; what they have to be is for <paramref name="offers"/> to check.
    /// </summary>
    private static void CheckPrintMenuAtWidths( StudioWindow studio, string command, Func<StudioWindow, Control> open, Action<Button[], double> offers )
    {
        foreach ( var width in new[] { 480d, 1440d } )
        {
            ResizeStudio( studio, width );
            var menu = open( studio );
            var choices = PrintMenuChoices( menu );
            offers( choices, width );
            Assert.True( menu.Bounds.Width > 0 && menu.Bounds.Width <= studio.ClientSize.Width && choices.All( choice => choice.Bounds.Right <= menu.Bounds.Width + 0.5 ),
                $"The menu of {command} does not fit a window of {width}: {menu.Bounds.Width}" );
            ClosePrintMenu( studio, command );
        }
    }

    /// <summary>The values an open menu offers, each with its identifier as the tag.</summary>
    private static Button[] PrintMenuChoices( Control menu ) => [ .. menu.GetLogicalDescendants().OfType<Button>().Where( button => button.Classes.Contains( StudioClasses.LayoutChoice ) ) ];

    private static void ClickPrintMenu( Button button )
    {
        button.RaiseEvent( new( Button.ClickEvent ) );
        Dispatcher.UIThread.RunJobs();
    }
}
