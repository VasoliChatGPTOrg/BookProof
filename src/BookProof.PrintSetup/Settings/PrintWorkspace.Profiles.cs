namespace Vipl.BookProof.PrintSetup;

public sealed partial class PrintWorkspace
{
    /// <summary>Writes the project's profile as a portable versioned file. Neither the project nor a book changes.</summary>
    private async Task ExportPrintProfileAsync()
    {
        var profile = PrintSettings.Profile;
        if ( await host.SaveProfilePathAsync( profile.Name ) is not { } path || host.Closed )
            return;
        await host.WriteProfileAsync( profile, path );
        host.Report( ControlsText.Format( PrintSetupText.PrintProfileExported, profile.Name, Path.GetFileName( path ) ) );
    }

    public Task ImportPrintProfileAsync() => EditProfileAsync( PrintProfileInput.Profile );

    public Task EmbedPrintCoverAsync() => EditProfileAsync( PrintProfileInput.Cover );

    /// <summary>Reads the metadata of an OPF file into the output-only fields of the profile, once and as one step to undo (#701). The book keeps its own.</summary>
    public Task ImportPrintMetadataAsync() => EditProfileAsync( PrintProfileInput.Metadata );

    /// <summary>Opens the paper catalog for a paper setting (#415). The chosen paper is stated only in the profile the catalog was opened for.</summary>
    public async Task ChoosePaperAsync( PrintProfileEditor editor, string key, PaperCatalogStart start )
    {
        var session = Session;
        var profile = PrintSettings.Profile;
        var chosen = await host.ChoosePaperAsync( PrintSettings.PaperRequest( key, host.Printers, start ) );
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

            var ( edited, description, report ) = input switch
            {
                PrintProfileInput.Cover => ( PrintProfiles.WithEmbeddedCover( profile, name, bytes ), PrintSetupText.PrintProfileEmbedCover, ControlsText.Format( PrintSetupText.PrintProfileCoverAdded, name ) ),
                PrintProfileInput.Metadata => WithMetadata( PrintMetadataImport.Read( profile, bytes ), name ),
                _ => Imported( PrintProfileFile.ParseUtf8( bytes.AsSpan() ), name )
            };
            PrintSettings.Change( edited, description );
            host.Report( report );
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

    private static ( PrintProfile Edited, string Description, string Report ) Imported( PrintProfile imported, string name ) =>
        ( imported, ControlsText.Format( PrintSetupText.PrintSettingsUseProfile, imported.Name ), ControlsText.Format( PrintSetupText.PrintProfileImported, imported.Name, name ) );

    private static ( PrintProfile Edited, string Description, string Report ) WithMetadata( PrintMetadataImport imported, string name )
    {
        var report = ControlsText.Format( PrintSetupText.PrintProfileMetadataImported, name, Labels( imported.Stated ) );
        if ( !imported.Refused.IsEmpty )
        {
            report = ControlsText.Format( ControlsText.TwoPartDetail, report, ControlsText.Format( PrintSetupText.PrintProfileMetadataNotUsable, Labels( imported.Refused ) ) );
        }

        return ( imported.Profile, PrintSetupText.PrintProfileImportMetadata, report );

        static string Labels( ImmutableArray<string> keys ) => string.Join( ", ", keys.Select( key => PrintSettingText.Label( PrintSettingRegistry.Find( key )! ) ) );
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
