using Avalonia.Automation;

namespace Vipl.BookProof.DocumentSurfaces;

/// <summary>Owns the preview bitmap and cancels decoding on a selection change or when the inspector closes.</summary>
public sealed class ResourcePreviewPresenter( Image image, TextBlock status ) : IDisposable
{
    // Session: reset by Clear.
    private readonly LatestOperation _resourcePreviewWork = new();
    private ( BookSide Side, string Path, ImmutableArray<byte> Bytes )? _previewedResource;
    private ResourcePreview? _resourcePreview;

    public Task Loading { get; private set; } = Task.CompletedTask;

    public void Dispose()
    {
        _resourcePreviewWork.Dispose();
        Clear();
    }

    public void Clear()
    {
        _previewedResource = null;
        _resourcePreviewWork.Cancel();
        ShowResourcePreview( null );
    }

    /// <summary>Decodes a preview off the UI thread unless the same committed bytes are already shown.</summary>
    public void Show( BookSide side, Book book, BookResource resource )
    {
        var bytes = book.Resources[ resource.Path ];
        if ( _previewedResource is { } previewed && previewed.Side == side && previewed.Path == resource.Path && previewed.Bytes == bytes )
            return;
        _previewedResource = ( side, resource.Path, bytes );
        ShowResourcePreview( null );
        status.Text = DocumentSurfacesText.LoadingResourcePreview;
        Loading = LoadResourcePreviewAsync( _resourcePreviewWork.Begin(), resource, bytes, ObfuscatedFonts.Of( book.Resources, book.Metadata ) );
    }

    private async Task LoadResourcePreviewAsync( LatestOperation.Ticket operation, BookResource resource, ImmutableArray<byte> bytes, ObfuscatedFonts fonts )
    {
        using var lifetime = operation;
        ResourcePreview preview;
        try
        {
            preview = await Task.Run( () => ResourcePreview.Create( resource, bytes, fonts ), operation.Token );
        }
        catch ( OperationCanceledException )
        {
            return;
        }

        if ( !operation.IsCurrent )
        {
            preview.Dispose();
            return;
        }

        ShowResourcePreview( preview );
        AutomationProperties.SetName( image, ControlsText.Format( DocumentSurfacesText.PreviewOfResource, resource.Path ) );
    }

    /// <summary>Shows a decoded preview, or none, and releases the bitmap it replaces.</summary>
    private void ShowResourcePreview( ResourcePreview? preview )
    {
        var previous = _resourcePreview;
        _resourcePreview = preview;
        image.Source = preview?.Image;
        image.IsVisible = preview?.Image is not null;
        status.Text = preview?.Description ?? "";
        previous?.Dispose();
    }
}
