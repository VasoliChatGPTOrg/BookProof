namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private ExplorerResource? _inspectedResource;
    private ResourcePreviewPresenter? _resourcePreview;

    private ResourcePreviewPresenter PreviewPresenter => _resourcePreview ??= new( _inspector.ResourcePreview, _inspector.ResourceStatus );

    private void RegisterResourceCommands()
    {
        SessionViews.Add( ClearResourceInspection );
        _commandRouter.Register( "replace-resource", ReplaceInspectedResourceAsync, ResourceReplacementUnavailable );
    }

    private string? ResourceReplacementUnavailable() => StructureEditor.ReplacementUnavailable( SelectedResource() );

    private DocumentLocation? SelectedResource() => _inspectedResource is { } selected ? new( selected.Side, selected.Path ) : null;

    private async Task ReplaceInspectedResourceAsync()
    {
        if ( await StructureEditor.ReplaceResourceAsync( SelectedResource ) && _inspectedResource is { } inspected )
        {
            ShowResourceInspection( inspected, false );
        }
    }

    /// <summary>Shows a binary resource's committed metadata and preview in the inspector; its bytes are only read.</summary>
    private void ShowResourceInspection( ExplorerResource selected, bool reveal = true )
    {
        var book = Session.BookFor( selected.Side );
        var resource = book?.FindResource( selected.Path );
        if ( book is null || resource is null )
        {
            ClearResourceInspection();
            return;
        }

        _inspectedResource = selected;
        var unavailable = ResourceReplacementUnavailable();
        _inspector.ResourceDetails.Text = UiText.Format( EpubStructureText.CommittedResourceDetails,
            selected.Side,
            book.Name,
            resource.Path,
            ResourceExplorer.ResourceGroupLabel( resource.Group ),
            resource.MediaType,
            resource.ByteLength,
            unavailable ?? EpubStructureText.ReplacementKeepsThePathReferencesAndManifestEntry );
        _inspector.Resource.IsVisible = true;
        _inspector.StructurePanel.IsVisible = false;
        foreach ( var control in Commands.GetValueOrDefault( "replace-resource" ) ?? [] )
        {
            control.IsEnabled = unavailable is null;
        }

        PreviewPresenter.Show( selected.Side, resource, book.Resources[ resource.Path ] );
        _ = TrackStarted( PreviewPresenter.Loading );
        if ( !reveal )
            return;
        State.InspectorHidden = false;
        State.InspectorPinned = true;
        ApplyResponsiveWorkspace();
        SelectTab( _inspector.Tabs, InspectorTab.Structure );
        GlobalStatus.Text = UiText.Format( EpubStructureText.ResourceMetadataInInspector, selected.Side, resource.Path );
    }

    private void ClearResourceInspection()
    {
        _inspectedResource = null;
        _resourcePreview?.Clear();
        _inspector.Resource.IsVisible = false;
        _inspector.StructurePanel.IsVisible = true;
    }
}
