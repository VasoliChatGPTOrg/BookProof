namespace Vipl.BookProof.PrintSetup;

public sealed partial class PrintWorkspace
{
    /// <summary>Writes the project's profile as a portable versioned file. Neither the project nor a book changes.</summary>
    public async Task ExportPrintProfileAsync()
    {
        var profile = PrintSettings.Profile;
        if ( await host.SaveProfilePathAsync( profile.Name ) is not { } path || host.Closed )
            return;
        await host.WriteProfileAsync( profile, path );
        host.Report( ControlsText.Format( PrintSetupText.PrintProfileExported, profile.Name, Path.GetFileName( path ) ) );
    }

    public Task ImportPrintProfileAsync() => EditProfileAsync( PrintProfileInput.Profile );

    public Task EmbedPrintCoverAsync() => EditProfileAsync( PrintProfileInput.Cover );

    /// <summary>Opens the paper catalog for a paper setting (#415). The chosen paper is stated only in the profile the catalog was opened for.</summary>
    public async Task ChoosePaperAsync( PrintProfileEditor editor, string key, PaperCatalogStart start )
    {
        var session = Session;
        var profile = PrintSettings.Profile;
        var chosen = await host.ChoosePaperAsync( PrintSettings.PaperRequest( key, start ) );
        if ( !PrintProfileEditIsCurrent( session, profile ) )
            return;

        if ( chosen is null )
        {
            // A cancelled catalog may still have changed the favorites, which the pickers of the inspector list first.
            PrintSettings.Show( profile );
        }
        else
        {
            editor.ChoosePaper( key, chosen );
        }
    }

    /// <summary>Commit only to the session and exact inspector revision that requested the file.</summary>
    private async Task EditProfileAsync( PrintProfileInput input )
    {
        var session = Session;
        var profile = PrintSettings.Profile;
        if ( await host.PickProfileInputAsync( input ) is not { } path || !PrintProfileEditIsCurrent( session, profile ) )
            return;

        var name = Path.GetFileName( path );
        try
        {
            var bytes = await host.ReadProfileInputAsync( input, path );
            if ( !PrintProfileEditIsCurrent( session, profile ) )
                return;

            if ( input == PrintProfileInput.Cover )
            {
                PrintSettings.Change( PrintProfiles.WithEmbeddedCover( profile, name, bytes ), PrintSetupText.PrintProfileEmbedCover );
                host.Report( ControlsText.Format( PrintSetupText.PrintProfileCoverAdded, name ) );
                return;
            }

            var imported = PrintProfileFile.ParseUtf8( bytes.AsSpan() );
            PrintSettings.Change( imported, ControlsText.Format( PrintSetupText.PrintSettingsUseProfile, imported.Name ) );
            host.Report( ControlsText.Format( PrintSetupText.PrintProfileImported, imported.Name, name ) );
        }
        catch ( Exception refused ) when ( refused is InvalidDataException or IOException or UnauthorizedAccessException )
        {
            if ( PrintProfileEditIsCurrent( session, profile ) )
            {
                host.Report( input == PrintProfileInput.Cover
                    ? ControlsText.Format( PrintSetupText.PrintProfileCoverNotAdded, refused.Message )
                    : ControlsText.Format( PrintSetupText.PrintProfileNotImported, name, refused.Message ) );
            }
        }
    }

    private bool PrintProfileEditIsCurrent( EditingSession session, PrintProfile profile )
    {
        if ( host.Closed || !ReferenceEquals( session, Session ) )
            return false;
        if ( ReferenceEquals( profile, PrintSettings.Profile ) )
            return true;
        host.Report( PrintSetupText.PrintOutputSourceChanged );
        return false;
    }
}
