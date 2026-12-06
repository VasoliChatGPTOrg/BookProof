using Avalonia.Automation;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private readonly LatestOperation _resourcePreviewWork = new();
    private ExplorerResource? _inspectedResource;
    private ( ExplorerResource Resource, ImmutableArray<byte> Bytes )? _previewedResource;
    private ResourcePreview? _resourcePreview;

    /// <summary>The decoding of the inspected resource's preview; tests wait for it.</summary>
    internal Task ResourcePreviewTask { get; private set; } = Task.CompletedTask;

    private void RegisterResourceCommands()
    {
        _commandRouter.Register( "replace-resource", ReplaceInspectedResourceAsync, ResourceReplacementUnavailable );
        Closed += ( _, _ ) => ShowResourcePreview( null );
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
        _inspector.ResourceDetails.Text = UiText.Format( UiText.CommittedResourceDetails,
            selected.Side,
            book.Name,
            resource.Path,
            ResourceGroupLabel( resource.Group ),
            resource.MediaType,
            resource.ByteLength,
            unavailable ?? UiText.ReplacementKeepsThePathReferencesAndManifestEntry );
        _inspector.Resource.IsVisible = true;
        _inspector.StructurePanel.IsVisible = false;
        foreach ( var control in Commands.GetValueOrDefault( "replace-resource" ) ?? [] )
        {
            control.IsEnabled = unavailable is null;
        }

        PreviewResource( selected, resource, book.Resources[ resource.Path ] );
        if ( !reveal )
            return;
        State.InspectorHidden = false;
        State.InspectorPinned = true;
        ApplyResponsiveWorkspace();
        SelectTab( _inspector.Tabs, InspectorTab.Structure );
        GlobalStatus.Text = UiText.Format( UiText.ResourceMetadataInInspector, selected.Side, resource.Path );
    }

    private void ClearResourceInspection()
    {
        _inspectedResource = null;
        _previewedResource = null;
        _resourcePreviewWork.Cancel();
        ShowResourcePreview( null );
        _inspector.Resource.IsVisible = false;
        _inspector.StructurePanel.IsVisible = true;
    }

    /// <summary>Decodes a preview off the UI thread unless the same committed bytes are already shown.</summary>
    private void PreviewResource( ExplorerResource selected, BookResource resource, ImmutableArray<byte> bytes )
    {
        if ( _previewedResource is { } previewed && previewed.Resource == selected && previewed.Bytes == bytes )
            return;
        _previewedResource = ( selected, bytes );
        ShowResourcePreview( null );
        _inspector.ResourceStatus.Text = UiText.LoadingResourcePreview;
        ResourcePreviewTask = LoadResourcePreviewAsync( _resourcePreviewWork.Begin(), resource, bytes );
    }

    private async Task LoadResourcePreviewAsync( LatestOperation.Ticket operation, BookResource resource, ImmutableArray<byte> bytes )
    {
        using var lifetime = operation;
        ResourcePreview preview;
        try
        {
            preview = await Task.Run( () => ResourcePreview.Create( resource, bytes ), operation.Token ).ConfigureAwait(false);
        }
        catch ( OperationCanceledException )
        {
            return;
        }

        if ( !operation.IsCurrent || _closed )
        {
            preview.Dispose();
            return;
        }

        ShowResourcePreview( preview );
        AutomationProperties.SetName( _inspector.ResourcePreview, UiText.Format( UiText.PreviewOfResource, resource.Path ) );
    }

    /// <summary>Shows a decoded preview, or none, and releases the bitmap it replaces.</summary>
    private void ShowResourcePreview( ResourcePreview? preview )
    {
        var previous = _resourcePreview;
        _resourcePreview = preview;
        _inspector.ResourcePreview.Source = preview?.Image;
        _inspector.ResourcePreview.IsVisible = preview?.Image is not null;
        _inspector.ResourceStatus.Text = preview?.Description ?? "";
        previous?.Dispose();
    }

    private string? ResourceReplacementUnavailable()
    {
        if ( _inspectedResource is not { } selected || Session.BookFor( selected.Side )?.FindResource( selected.Path ) is not { } resource )
            return UiText.SelectARevisionImageOrFontInBookToReplaceIt;
        if ( selected.Side == BookSide.Original )
            return UiText.OriginalResourcesAreReadOnly;
        return ResourceReplacement.CanReplace( resource ) ? null : UiText.OnlyBinaryImagesAndFontsCanBeReplaced;
    }

    /// <summary>
    /// Replaces the inspected revision image or font with a chosen file of the same format. The path, references and
    /// manifest entry stay as they are, and Undo restores the previous bytes.
    /// </summary>
    private async Task ReplaceInspectedResourceAsync()
    {
        if ( ResourceReplacementUnavailable() is { } reason )
        {
            GlobalStatus.Text = reason;
            return;
        }

        var session = Session;
        var resource = session.Project.After!.GetResource( _inspectedResource!.Path );
        var file = await PickLiveAsync( UiText.Format( UiText.ReplaceResourceTitle, resource.Path ), ResourceReplacement.FilePatterns( resource ) ).ConfigureAwait(false);
        if ( file is null || !ReferenceEquals( session, Session ) )
            return;
        ImmutableArray<byte> bytes;
        try
        {
            bytes = await Storage.ReadResourceAsync( file, CancellationToken.None ).ConfigureAwait(false);
            await session.ReplaceResourceAsync( resource.Path, bytes ).ConfigureAwait(false);
        }
        catch ( Exception error ) when ( CommandFailurePolicy.IsExpected( error ) )
        {
            ShowOperationFailure( error, UiText.Book, UiText.ResourceCouldNotBeReplaced );
            return;
        }

        await RefreshLiveAsync().ConfigureAwait(false);
        if ( _inspectedResource is { } inspected )
        {
            ShowResourceInspection( inspected, false );
        }

        GlobalStatus.Text = UiText.Format( UiText.ResourceReplaced, resource.Path, bytes.Length );
    }
}
