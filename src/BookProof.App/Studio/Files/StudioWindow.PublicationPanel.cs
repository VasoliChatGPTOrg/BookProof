#if BOOKPROOF_PUBLISHING
namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const string PublicationPane = "publication";
    private PublicationPanel? _publicationPanel;

    internal PublicationTargets OutputTargets => field ??= new( HandlesCommand );

    internal PublicationReadiness? ShownPublicationReadiness => _publicationPanel?.ShownPublicationReadiness;

    private StackPanel PublicationPanelContent()
    {
        _publicationPanel = new( _names, () => Session, ReadPublicationReadiness, OutputTargets, id => CommandUnavailable( id ) is null, ExecuteAsync, Events );
        return _publicationPanel.Build();
    }

    private void ShowPublicationPanel()
    {
        if ( _publicationPanel is not null && PanelVisible( PublicationPane ) )
        {
            _publicationPanel.Refresh();
        }
    }
}
#endif
