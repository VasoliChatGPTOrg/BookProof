using Vipl.BookProof.App.Shell.Ribbon;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private readonly Dictionary<string, PrintRibbonCommand> _printCommands = PrintRibbonCommands.Create().ToDictionary( command => command.Id, StringComparer.Ordinal );

    private Button PrintLarge( string id ) => Titled( RibbonLarge( id, _printCommands[ id ].Label, _printCommands[ id ].Icon ) );

    private Button PrintSmall( string id ) => Titled( RibbonSmall( id, _printCommands[ id ].Label, _printCommands[ id ].Icon, _printCommands[ id ].Checkable ) );

    /// <summary>
    /// Names a control that shows a command's short label by the command's full title, for assistive technology and the
    /// tooltip. A command that waits for a missing part says why in its tooltip, which a disabled control still shows, and
    /// one whose setting the print does not apply yet says that too.
    /// </summary>
    private T Titled<T>( T control ) where T : Control
    {
        var command = _printCommands[ ( string ) control.Tag! ];
        Describe( control, command.Title );
        ToolTip.SetTip( control, command.Waiting ?? PrintSettingTip( command ) ?? CommandTip( command.Id, command.Title ) );
        ToolTip.SetShowOnDisabled( control, true );
        return control;
    }

    private Button PrintIcon( string id ) => Titled( IconCommand( id, _printCommands[ id ].Title, _printCommands[ id ].Icon, checkable: _printCommands[ id ].Checkable ) );

    /// <summary>The ribbon each setting group's commands are on; the Typography ribbon keeps its earlier identity.</summary>
    private static StudioRibbonTab PrintRibbonTab( PrintSettingGroup group ) => group switch
    {
        PrintSettingGroup.PageLayout => StudioRibbonTab.PageLayout,
        PrintSettingGroup.Typography => StudioRibbonTab.Typesetting,
        PrintSettingGroup.Preparation => StudioRibbonTab.Preparation,
        PrintSettingGroup.BookMatter => StudioRibbonTab.BookMatter,
        _ => StudioRibbonTab.PrintOutput
    };

    /// <summary>The setting group a print ribbon works on, or null for any other ribbon.</summary>
    private static PrintSettingGroup? PrintGroupOf( StudioRibbonTab tab ) =>
        Enum.GetValues<PrintSettingGroup>().Where( group => PrintRibbonTab( group ) == tab ).Select( group => ( PrintSettingGroup? ) group ).FirstOrDefault();

    /// <summary>The V17 print ribbons in header order, drawn from the Core layout of each setting group; only the Print workspace offers them.</summary>
    private TabItem[] PrintRibbonTabs() =>
        [ .. PrintRibbons.Layouts.Select( ribbon => RibbonTab( PrintRibbonTab( ribbon.Group ), PrintSettingText.Group( ribbon.Group ), [ .. ribbon.Sections.Select( PrintRibbonGroup ) ] ) ) ];

    /// <summary>A visual group: its large commands, then its fixed grid of rows.</summary>
    private RibbonGroup PrintRibbonGroup( PrintRibbonGroupLayout section )
    {
        Control[] large = [ .. section.Large.Select( PrintPlaced ) ];
        Control[] rows = [ .. section.Rows.Select( row => Row( [ .. row.Select( PrintPlaced ) ] ) ) ];
        return Group( PrintSettingText.Section( section.Section ), section.Priority, [ .. large, Column( rows ) ] );
    }

    private Control PrintPlaced( PrintRibbonPlacement placement ) => placement.Size switch
    {
        PrintRibbonSize.Large => PrintLarge( placement.Command ),
        PrintRibbonSize.Small => PrintSmall( placement.Command ),
        PrintRibbonSize.Field => PrintField( placement.Command ),
        _ => PrintIcon( placement.Command )
    };
}
