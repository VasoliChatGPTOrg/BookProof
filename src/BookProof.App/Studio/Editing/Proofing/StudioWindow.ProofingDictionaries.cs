using Vipl.BookProof.Proofing.Localization;
using Vipl.BookProof.Shell;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private void ShowProofingDictionaries() => _proofingDictionariesPanel?.Show( State.ProjectDictionary, _runtime.PersonalDictionary.Current );

    private Task ManageProofingDictionariesAsync() => RunDictionaryDialogAsync( "manage-dictionaries",
        async ( project, personal, isCurrent, token ) =>
    {
        var choice = await DialogViewWindow.ShowAsync<ProofingDictionariesEdit?>( this, new ProofingDictionariesDialog( project, personal ) );
        if ( choice is null || !isCurrent() )
            return;
        if ( !personal.SequenceEqual( choice.Personal ) )
        {
            await _runtime.PersonalDictionary.ReplaceAsync( personal, choice.Personal, token );
            if ( !isCurrent() )
                return;
        }
        if ( !project.SequenceEqual( choice.Project ) )
        {
            ReplaceProjectDictionary( choice.Project );
        }
        UpdateContentCommands();
    } );

    private void ReplaceProjectDictionary( IEnumerable<ProofingTerm> terms ) =>
        ChangeProofingSettings( () => State.ProjectDictionary = [ .. terms ] );

    private Task AddProofingTermAsync( string command ) => ContentEdits.RunDialogAsync( command,
        async ( context, work ) =>
    {
        var input = context.Selection;
        var fallback = input.Source.Book.Metadata.FirstOrDefault( item => item.Name == "language" )?.Value;
        var selected = await Task.Run( () => ProofingSelection.CaptureSelection( input.Source.Text, input.Range.Anchor, input.Range.Active, fallback, work.Token ), work.Token );
        if ( !Current() )
            return;
        var personal = command == ProofingSettingsCommands.PersonalWord;
        var dictionary = personal ? await _runtime.PersonalDictionary.RefreshAsync( work.Token ) : State.ProjectDictionary.ToArray();
        if ( !Current() )
            return;
        var title = personal ? ProofingText.RibbonPersonalDictionary : ProofingText.RibbonProjectDictionary;
        var dialog = new ProofingTermDialog( title, selected.Text, selected.Language );
        if ( await DialogViewWindow.ShowAsync<ProofingTerm?>( this, dialog ) is not { } term || !Current() )
            return;
        if ( dictionary.Any( term.SameAs ) )
        {
            GlobalStatus.Text = ProofingText.ProofingDictionaryDuplicate;
            return;
        }
        ProofingTerm[] updated = [ .. dictionary, term ];
        if ( personal )
        {
            await _runtime.PersonalDictionary.ReplaceAsync( dictionary, updated, work.Token );
            if ( !Current() )
                return;
        }
        else
        {
            ReplaceProjectDictionary( updated );
        }
        UpdateContentCommands();
        GlobalStatus.Text = UiText.ProofingDictionaryTermAdded;
        return;

        bool Current() => work.IsCurrent && ContentEdits.IsCurrent( context );
    } );

    private Task ImportProofingDictionaryAsync() => RunProofingProjectDialogAsync( "import-dictionary",
        async ( _, _, isCurrent, token ) =>
    {
        if ( await PickLiveAsync( ControlsText.RibbonImport, [ FilePatterns.ProofingDictionaryPattern ] ) is not { } path || !isCurrent() )
            return;
        var bytes = await Storage.ReadResourceAsync( path, token );
        var import = await Task.Run( () => ProofingDictionaryFile.Parse( bytes.AsSpan() ), token );
        if ( !isCurrent() )
            return;
        var project = State.ProjectDictionary.ToArray();
        var personal = await _runtime.PersonalDictionary.RefreshAsync( token );
        if ( !isCurrent() )
            return;
        var selected = await DialogViewWindow.ShowAsync<ProofingDictionaryScope?>( this, new ProofingDictionaryImportDialog( import, project, personal ) );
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
            await _runtime.PersonalDictionary.ReplaceAsync( before, changes, token );
            if ( !isCurrent() )
                return;
        }
        UpdateContentCommands();
        GlobalStatus.Text = UiText.Format( UiText.ProofingDictionaryImported, changes.Length - before.Count );
    } );

    private Task ExportProofingDictionaryAsync() => RunDictionaryDialogAsync( "export-dictionary",
        async ( project, personal, isCurrent, token ) =>
    {
        var dialog = new ProofingDictionaryExportDialog( project, personal );
        if ( await DialogViewWindow.ShowAsync<ProofingDictionaryExportChoice?>( this, dialog ) is not { } choice || !isCurrent() )
            return;
        var name = "BookProof-" + choice.Language + ProofingDictionaryFile.FileExtension;
        if ( await SaveLivePathAsync( name, FilePatterns.ProofingDictionaryPattern ) is not { } path || !isCurrent() || FileWriteInProgress )
            return;
        var entries = choice.Scope == ProofingDictionaryScope.Project ? project : personal;
        var protectedPaths = ProtectedFileInputs().Append( _runtime.PersonalDictionary.SettingsPath );
        token.ThrowIfCancellationRequested();
        await Writes.WriteFileAsync( FileWrite.ProofingDictionary,
            async () =>
            {
                await Storage.WriteProofingDictionaryAsync( path, choice.Language, entries, protectedPaths );
                GlobalStatus.Text = UiText.Format( UiText.ProofingDictionaryExported, Path.GetFileName( path ) );
            } );
    } );

    private Task RunDictionaryDialogAsync( string command,
        Func<ProofingTerm[], IReadOnlyList<ProofingTerm>, Func<bool>, CancellationToken, Task> show )
        => RunProofingProjectDialogAsync( command,
            async ( _, _, current, token ) =>
        {
            var project = State.ProjectDictionary.ToArray();
            var personal = await _runtime.PersonalDictionary.RefreshAsync( token );
            if ( current() )
            {
                await show( project, personal, current, token );
            }
        } );

    private bool IsKnownProofingTerm( ProofingDiagnostic finding ) => State.ProjectDictionary.Any( term => term.Accepts( finding ) ) ||
        _runtime.PersonalDictionary.Current.Any( term => term.Accepts( finding ) );
}
