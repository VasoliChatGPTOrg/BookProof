using System.Globalization;
using static Vipl.BookProof.WorkspaceModel.WorkspaceDockingState;

namespace Vipl.BookProof.WorkspaceModel;

/// <summary>Persisted ribbon identities. Review is the legacy tab consolidated into Compare.</summary>
public enum StudioRibbonTab
{
    File, Home, Insert, Compare, Review, Epub, View, Styles, Design, Proofing, Table, Image, Footnote, Link, Source, References,
    PageLayout, Typesetting, Preparation, BookMatter, PrintOutput, Validation, Reading, Annotations, Publishing, Automation,
    Format, Structure, Workspace
}

/// <summary>Left dock tools in display order; workspaces persist their numeric values.</summary>
public enum NavigatorTool
{
    Changes, Book
}

/// <summary>Inspector tabs in display order; workspaces persist their numeric values.</summary>
public enum InspectorTab
{
    Text, Structure, Css, Print
}

/// <summary>Bottom dock tools in display order; workspaces persist their numeric values.</summary>
public enum BottomTool
{
    Correction, Validation, Find, PdfAlignment
}

/// <summary>Owns the default tab for each work mode and the dock pane behind each tool tab.</summary>
public static class WorkspaceTabs
{
    public static StudioRibbonTab DefaultRibbon( WorkMode mode ) => mode == WorkMode.Edit ? StudioRibbonTab.Home : StudioRibbonTab.Compare;

    public static StudioRibbonTab NormalizeRibbon( StudioRibbonTab tab ) => tab switch
    {
        StudioRibbonTab.File => StudioRibbonTab.Home,
        StudioRibbonTab.Review => StudioRibbonTab.Compare,
        _ => Enum.IsDefined( tab ) ? tab : StudioRibbonTab.Home
    };

    public static NavigatorTool DefaultNavigator( WorkMode mode ) => mode == WorkMode.Edit ? NavigatorTool.Book : NavigatorTool.Changes;

    public static BottomTool DefaultBottom( WorkMode mode ) => mode == WorkMode.Edit ? BottomTool.Validation : BottomTool.Correction;

    /// <summary>Edit mode has no correction tool, so a saved correction tab opens validation instead.</summary>
    public static BottomTool Available( BottomTool tool, WorkMode mode ) => mode == WorkMode.Edit && tool == BottomTool.Correction ? BottomTool.Validation : tool;

    public static string PaneId( NavigatorTool tool ) => tool == NavigatorTool.Book ? BookPane : ChangesPane;

    public static string PaneId( BottomTool tool ) => tool switch
    {
        BottomTool.Validation => ValidationPane,
        BottomTool.Find => FindPane,
        BottomTool.PdfAlignment => PdfAlignmentPane,
        _ => CorrectionPane
    };

    public static NavigatorTool? NavigatorFor( string? paneId ) => ToolFor<NavigatorTool>( paneId, PaneId );

    public static BottomTool? BottomFor( string? paneId ) => ToolFor<BottomTool>( paneId, PaneId );

    private static T? ToolFor<T>( string? paneId, Func<T, string> pane ) where T : struct, Enum => Enum.GetValues<T>()
        .Where( tool => pane( tool ) == paneId )
        .Select( tool => ( T? ) tool )
        .FirstOrDefault();

    /// <summary>Clamps an out-of-range persisted value to the nearest defined tab.</summary>
    public static T Clamp<T>( T value ) where T : struct, Enum
    {
        var values = Enum.GetValues<T>();
        return values[ Math.Clamp( Convert.ToInt32( value, CultureInfo.InvariantCulture ), 0, values.Length - 1 ) ];
    }
}
