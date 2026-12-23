namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private PrintRibbonView PrintRibbon => field ??= new( () => ProfileEditor,
        Track,
        command => RibbonRenderer.RibbonLarge( command.Id, command.Label, command.Icon, command.Checkable ),
        command => RibbonRenderer.RibbonSmall( command.Id, command.Label, command.Icon, command.Checkable ),
        command => IconCommand( command.Id, command.Title, command.Icon, checkable: command.Checkable ),
        ( key, start ) => Events.Start( () => Printing.ChoosePaperAsync( ProfileEditor, key, start ) ),
        RevealPrintSettings,
        DescribeCommandState );
}
