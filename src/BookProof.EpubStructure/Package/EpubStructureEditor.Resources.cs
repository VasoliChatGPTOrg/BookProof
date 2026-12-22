namespace Vipl.BookProof.EpubStructure;

public sealed partial class EpubStructureEditor<TOwner>
{
    /// <summary>The image, font or other binary file that the inspector shows.</summary>
    public DocumentLocation? InspectedResource { get; private set; }

    public void RegisterResources<T>( CommandRegistry<T> router ) where T : ICommandDeclaration =>
        router.Register( PackageCommands.Replace, ReplaceResourceAsync, ReplacementUnavailable );

    /// <summary>Shows a binary resource's committed metadata and preview in the inspector; its bytes are only read.</summary>
    public void InspectResource( DocumentLocation location, bool reveal = true )
    {
        if ( Session.BookFor( location.Side ) is not { } book || book.FindResource( location.Path ) is not { } resource )
        {
            host.HideResource();
            return;
        }

        InspectedResource = location;
        host.ShowResource( book, location, resource, ReplacementUnavailable(), reveal );
    }

    public void LeaveResource() => InspectedResource = null;

    private string? ReplacementUnavailable()
    {
        if ( InspectedResource is not { } selection || Session.BookFor( selection.Side )?.FindResource( selection.Path ) is not { } resource )
            return EpubStructureText.SelectARevisionImageOrFontInBookToReplaceIt;
        if ( selection.Side == BookSide.Original )
            return EpubStructureText.OriginalResourcesAreReadOnly;
        return ResourceReplacement.CanReplace( resource ) ? null : EpubStructureText.OnlyBinaryImagesAndFontsCanBeReplaced;
    }

    /// <summary>Rechecks the target after both the picker and the file read before replacing its bytes.</summary>
    private async Task ReplaceResourceAsync()
    {
        var session = Session;
        var version = session.ChangeVersion;
        var selected = InspectedResource!;
        var resource = session.Project.After!.GetResource( selected.Path );
        var file = await host.PickResourceAsync( ControlsText.Format( EpubStructureText.ReplaceResourceTitle, resource.Path ), ResourceReplacement.FilePatterns( resource ) );
        if ( file is null || !Current() )
            return;

        ImmutableArray<byte> bytes;
        try
        {
            bytes = await host.ReadResourceAsync( file );
            if ( !Current() )
                return;
            await session.ReplaceResourceAsync( resource.Path, bytes );
        }
        catch ( Exception error ) when ( host.IsExpected( error ) )
        {
            host.Report( error, host.BookTitle, EpubStructureText.ResourceCouldNotBeReplaced );
            return;
        }

        await host.RefreshAfterStructureChangeAsync();
        host.Status = ControlsText.Format( EpubStructureText.ResourceReplaced, resource.Path, bytes.Length );
        if ( InspectedResource is { } inspected )
        {
            InspectResource( inspected, false );
        }
        return;

        bool Current() => !host.Closed && ReferenceEquals( session, Session ) && session.ChangeVersion == version && selected == InspectedResource;
    }
}
