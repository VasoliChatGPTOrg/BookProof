namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private readonly Dictionary<string, PrintRibbonCommand> _printCommands = PrintRibbonCommands.Create().ToDictionary( command => command.Id, StringComparer.Ordinal );

    private Button PrintLarge( string id ) => Titled( RibbonRenderer.RibbonLarge( id, _printCommands[ id ].Label, _printCommands[ id ].Icon ) );

    private Button PrintSmall( string id ) => Titled( RibbonRenderer.RibbonSmall( id, _printCommands[ id ].Label, _printCommands[ id ].Icon, _printCommands[ id ].Checkable ) );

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

    private Control PrintPlaced( PrintRibbonPlacement placement ) => placement.Size switch
    {
        PrintRibbonSize.Large => PrintLarge( placement.Command ),
        PrintRibbonSize.Small => PrintSmall( placement.Command ),
        PrintRibbonSize.Field => ProfileFields.Create( _printCommands[ placement.Command ] ),
        _ => PrintIcon( placement.Command )
    };
}
