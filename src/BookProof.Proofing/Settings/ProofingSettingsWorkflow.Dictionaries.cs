namespace Vipl.BookProof.Proofing;

public sealed partial class ProofingSettingsWorkflow
{
    private Task ManageProofingDictionariesAsync() => RunDictionaryDialogAsync( "manage-dictionaries",
        async ( project, personal, isCurrent, token ) =>
    {
        var choice = await host.ShowAsync<ProofingDictionariesEdit?>( new ProofingDictionariesDialog( project, personal ) );
        if ( choice is null || !isCurrent() )
            return;
        if ( !personal.SequenceEqual( choice.Personal ) )
        {
            await host.Personal.ReplaceAsync( personal, choice.Personal, token );
            if ( !isCurrent() )
                return;
        }
        if ( !project.SequenceEqual( choice.Project ) )
        {
            ReplaceProjectDictionary( choice.Project );
        }
        host.UpdateContentCommands();
    } );

    private void ReplaceProjectDictionary( IEnumerable<ProofingTerm> terms ) =>
        ChangeProofingSettings( () => State.ProjectDictionary = [ .. terms ] );

    private Task AddProofingTermAsync( string command ) => host.WithSelectionAsync( command,
        async ( target, current, token ) =>
    {
        var selected = await Task.Run( () => ProofingSelection.CaptureSelection( target.Text, target.Anchor, target.Active, target.BookLanguage, token ), token );
        if ( !current() )
            return;
        var personal = command == ProofingSettingsCommands.PersonalWord;
        var dictionary = personal ? await host.Personal.RefreshAsync( token ) : State.ProjectDictionary.ToArray();
        if ( !current() )
            return;
        var title = personal ? ProofingText.RibbonPersonalDictionary : ProofingText.RibbonProjectDictionary;
        var dialog = new ProofingTermDialog( title, selected.Text, selected.Language );
        if ( await host.ShowAsync<ProofingTerm?>( dialog ) is not { } term || !current() )
            return;
        if ( dictionary.Any( term.SameAs ) )
        {
            host.Report( ProofingText.ProofingDictionaryDuplicate );
            return;
        }
        ProofingTerm[] updated = [ .. dictionary, term ];
        if ( personal )
        {
            await host.Personal.ReplaceAsync( dictionary, updated, token );
            if ( !current() )
                return;
        }
        else
        {
            ReplaceProjectDictionary( updated );
        }
        host.UpdateContentCommands();
        host.Report( ProofingText.ProofingDictionaryTermAdded );
    } );

    private Task ImportProofingDictionaryAsync() => RunProofingProjectDialogAsync( "import-dictionary",
        async ( _, _, isCurrent, token ) =>
    {
        if ( await host.PickImportAsync( false ) is not { } path || !isCurrent() )
            return;
        var bytes = await host.ReadAsync( path, token );
        var import = await Task.Run( () => ProofingDictionaryFile.Parse( bytes.AsSpan() ), token );
        if ( !isCurrent() )
            return;
        var project = State.ProjectDictionary.ToArray();
        var personal = await host.Personal.RefreshAsync( token );
        if ( !isCurrent() )
            return;
        var selected = await host.ShowAsync<ProofingDictionaryScope?>( new ProofingDictionaryImportDialog( import, project, personal ) );
        if ( selected is not { } scope || !isCurrent() )
            return;
        var before = scope == ProofingDictionaryScope.Project ? project : personal;
        var known = before.Where( term => term.Language.Equals( import.Language, StringComparison.OrdinalIgnoreCase ) )
            .Select( term => term.Text ).ToHashSet( StringComparer.OrdinalIgnoreCase );
        ProofingTerm[] changes = [ .. before, .. import.Terms.Where( term => known.Add( term.Text ) ) ];
        if ( scope == ProofingDictionaryScope.Project )
        {
            ReplaceProjectDictionary( changes );
        }
        else
        {
            await host.Personal.ReplaceAsync( before, changes, token );
            if ( !isCurrent() )
                return;
        }
        host.UpdateContentCommands();
        host.Report( ControlsText.Format( ProofingText.ProofingDictionaryImported, changes.Length - before.Count ) );
    } );

    private Task ExportProofingDictionaryAsync() => RunDictionaryDialogAsync( "export-dictionary",
        async ( project, personal, isCurrent, token ) =>
    {
        var dialog = new ProofingDictionaryExportDialog( project, personal );
        if ( await host.ShowAsync<ProofingDictionaryExportChoice?>( dialog ) is not { } choice || !isCurrent() )
            return;
        var name = "BookProof-" + choice.Language + ProofingDictionaryFile.FileExtension;
        if ( await host.SavePathAsync( name ) is not { } path || !isCurrent() || host.Writing )
            return;
        var entries = choice.Scope == ProofingDictionaryScope.Project ? project : personal;
        token.ThrowIfCancellationRequested();
        await host.ExportAsync( path, choice.Language, entries );
    } );

    private Task RunDictionaryDialogAsync( string command,
        Func<ProofingTerm[], IReadOnlyList<ProofingTerm>, Func<bool>, CancellationToken, Task> show )
        => RunProofingProjectDialogAsync( command,
            async ( _, _, current, token ) =>
        {
            var project = State.ProjectDictionary.ToArray();
            var personal = await host.Personal.RefreshAsync( token );
            if ( current() )
            {
                await show( project, personal, current, token );
            }
        } );
}
