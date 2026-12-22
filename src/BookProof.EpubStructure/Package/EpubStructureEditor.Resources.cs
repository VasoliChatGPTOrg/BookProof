namespace Vipl.BookProof.EpubStructure;

public sealed partial class EpubStructureEditor<TOwner>
{
    public string? ReplacementUnavailable( DocumentLocation? selection )
    {
        if ( selection is null || Session.BookFor( selection.Side )?.FindResource( selection.Path ) is not { } resource )
            return EpubStructureText.SelectARevisionImageOrFontInBookToReplaceIt;
        if ( selection.Side == BookSide.Original )
            return EpubStructureText.OriginalResourcesAreReadOnly;
        return ResourceReplacement.CanReplace( resource ) ? null : EpubStructureText.OnlyBinaryImagesAndFontsCanBeReplaced;
    }

    /// <summary>Rechecks the target after both the picker and the file read before replacing its bytes.</summary>
    public async Task<bool> ReplaceResourceAsync( Func<DocumentLocation?> selection )
    {
        var selected = selection();
        if ( ReplacementUnavailable( selected ) is { } reason )
        {
            host.Status = reason;
            return false;
        }

        var session = Session;
        var version = session.ChangeVersion;
        var resource = session.Project.After!.GetResource( selected!.Path );
        var file = await host.PickResourceAsync( ControlsText.Format( EpubStructureText.ReplaceResourceTitle, resource.Path ), ResourceReplacement.FilePatterns( resource ) );
        if ( file is null || !Current() )
            return false;

        ImmutableArray<byte> bytes;
        try
        {
            bytes = await host.ReadResourceAsync( file );
            if ( !Current() )
                return false;
            await session.ReplaceResourceAsync( resource.Path, bytes );
        }
        catch ( Exception error ) when ( host.IsExpected( error ) )
        {
            host.Report( error, host.BookTitle, EpubStructureText.ResourceCouldNotBeReplaced );
            return false;
        }

        await host.RefreshAfterStructureChangeAsync();
        host.Status = ControlsText.Format( EpubStructureText.ResourceReplaced, resource.Path, bytes.Length );
        return true;

        bool Current() => !host.Closed && ReferenceEquals( session, Session ) && session.ChangeVersion == version && selected == selection();
    }
}
