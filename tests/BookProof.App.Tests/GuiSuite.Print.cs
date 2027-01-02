namespace Vipl.BookProof.App.Tests;

public abstract partial class GuiSuite
{
    private protected const string XhtmlOpen = "<html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops'><head><title>Generated</title></head><body>";

    /// <summary>The navigation book with both of its chapters replaced by the given body markup.</summary>
    private protected Book TwoChapterBook( string firstBody, string secondBody )
    {
        var book = NavigationBook();
        Pump( book.ReplaceDocumentSourceAsync( "book.xhtml", XhtmlOpen + firstBody + "</body></html>" ) );
        Pump( book.ReplaceDocumentSourceAsync( "second.xhtml", XhtmlOpen + secondBody + "</body></html>" ) );
        return book;
    }

    /// <summary>Exports the validated revision with the button of the open Publication panel (#600, #420) and reads the written file.</summary>
    private protected static Book ExportFromPublicationPanel( StudioWindow studio, string path )
    {
        studio.Files.SavePath = ( _, _ ) => Task.FromResult<string?>( path );
        var export = Find<Button>( studio, "StudioPublicationExport" );
        Assert.True( export.IsEnabled, "The panel does not offer Export for a validated revision: " + studio.CommandUnavailable( "export" ) );
        export.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        // The export writes through a temporary file and moves it into place, so the file appears only once it is whole.
        WaitForUi( () => File.Exists( path ), () => studio.GlobalStatus.Text ?? "" );
        Settle( studio );
        return Task.Run( () => Book.LoadAsync( path ) ).GetAwaiter().GetResult();
    }

    /// <summary>The resource a pane header names; in Compare the label starts with the book's file name.</summary>
    private protected static string ShownResource( TextBlock file ) => file.Text!.Split( " · " )[ ^ 1 ];

    private protected static Border SourceHeader( StudioWindow studio, BookSide side ) =>
        studio.EditorHost.GetVisualDescendants().OfType<Border>().Single( item => item.Name == $"Studio{side}SourceHeader" );

    private protected static readonly StudioRibbonTab[] PrintRibbonTabs =
        [ StudioRibbonTab.PageLayout, StudioRibbonTab.Typesetting, StudioRibbonTab.Preparation, StudioRibbonTab.BookMatter, StudioRibbonTab.PrintOutput ];

    /// <summary>
    /// Issues #600 (Publishing) and #598 (Automation), V17 workspace ribbons placed without breaking their geometry: the workspace
    /// command opens the workspace on its own ribbon beside exactly the other given tabs, and that ribbon places every given
    /// command without a clipped, overlapping or unnamed control from 1440 to 480 DIP. The window is left at 1440 DIP.
    /// </summary>
    private protected static void CheckWorkspaceRibbon( StudioWindow studio, string workspace, StudioRibbonTab own, StudioRibbonTab[] beside, string[] placed )
    {
        Execute( studio, workspace );
        ResizeStudio( studio, 1440 );
        // #709. Sorting both sides hid the misplaced Automation and Publishing tabs in capture 2783.
        Assert.True( ShownRibbonTabs( studio ).SequenceEqual( beside.Prepend( own ).Prepend( StudioRibbonTab.Home ) ) && Equals( ( studio.Ribbon.SelectedItem as TabItem )?.Tag, own ),
            $"{workspace} does not open on the {own} ribbon with {string.Join( ", ", beside )}: " + string.Join( ", ", ShownRibbonTabs( studio ) ) );
        var faults = new List<string>();
        var controls = new List<Control>();
        foreach ( var width in new[] { 1440d, 1024d, 800d, 480d } )
        {
            controls.AddRange( RibbonGroupFaultsAt( studio, width, tab => tab == own, control => control is Button && control.Tag is string, false, faults ) );
        }

        Assert.True( faults.Count == 0, string.Join( "; ", faults.Distinct().Take( 8 ) ) );
        Assert.True( placed.All( id => controls.Any( control => Equals( control.Tag, id ) ) ),
            $"The {own} ribbon lacks " + string.Join( ", ", placed.Where( id => !controls.Any( control => Equals( control.Tag, id ) ) ) ) );
        ResizeStudio( studio, 1440 );
    }
}
