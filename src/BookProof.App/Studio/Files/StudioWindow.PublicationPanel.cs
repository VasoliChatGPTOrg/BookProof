#if BOOKPROOF_PUBLISHING
namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private PublicationPanel PublicationPanel =>
        field ??= _owned.Add( new PublicationPanel( _names, () => Session, ReadPublicationReadiness, OutputTargets, id => CommandUnavailable( id ) is null, ExecuteAsync, Events ) );

    internal PublicationTargets OutputTargets => field ??= new( HandlesCommand );

    internal PublicationReadiness? ShownPublicationReadiness => PublicationPanel.ShownPublicationReadiness;

    private void ShowPublicationPanel()
    {
        if ( PanelVisible( PanelToggles.PublicationPane ) )
        {
            PublicationPanel.Refresh();
        }
    }
}
#endif
