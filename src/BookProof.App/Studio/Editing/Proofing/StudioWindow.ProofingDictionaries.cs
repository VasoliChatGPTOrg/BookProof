using Vipl.BookProof.App.Dialogs.Proofing;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private Task ManageProofingDictionariesAsync() => RunDictionaryDialogAsync( "manage-dictionaries",
        async ( project, personal, isCurrent, token ) =>
    {
        var choice = await new ProofingDictionariesDialog( project, personal ).ShowDialog<ProofingDictionariesEdit?>( this ).ConfigureAwait(false);
        if ( choice is null || !isCurrent() )
            return;
        if ( !personal.SequenceEqual( choice.Personal ) )
        {
            await _runtime.PersonalDictionary.ReplaceAsync( personal, choice.Personal, token ).ConfigureAwait(false);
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

    private string? AddProofingTermUnavailable() => ProofingOptionsUnavailable() ?? InlineFormattingUnavailable();

    private Task AddProofingTermAsync( string command ) => RunContentDialogAsync( command,
        async ( context, work ) =>
    {
        var input = context.Selection;
        var fallback = input.Source.Book.Metadata.FirstOrDefault( item => item.Name == "language" )?.Value;
        var selected = await Task.Run( () => ProofingTerm.CaptureSelection( input.Source.Text, input.Range.Anchor, input.Range.Active, fallback, work.Token ), work.Token ).ConfigureAwait(false);
        if ( !Current() )
            return;
        var personal = command == "add-personal-word";
        IReadOnlyList<ProofingTerm> dictionary = personal ? await _runtime.PersonalDictionary.RefreshAsync( work.Token ).ConfigureAwait(false) : State.ProjectDictionary.ToArray();
        if ( !Current() )
            return;
        var title = personal ? UiText.RibbonPersonalDictionary : UiText.RibbonProjectDictionary;
        var dialog = new ProofingTermDialog( title, selected.Text, selected.Language );
        if ( await dialog.ShowDialog<ProofingTerm?>( this ).ConfigureAwait(false) is not { } term || !Current() )
            return;
        if ( dictionary.Any( term.SameAs ) )
        {
            GlobalStatus.Text = UiText.ProofingDictionaryDuplicate;
            return;
        }
        ProofingTerm[] updated = [ .. dictionary, term ];
        if ( personal )
        {
            await _runtime.PersonalDictionary.ReplaceAsync( dictionary, updated, work.Token ).ConfigureAwait(false);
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

        bool Current() => work.IsCurrent && CurrentContentDialog( context );
    } );

    private Task ImportProofingDictionaryAsync() => RunProofingProjectDialogAsync( "import-dictionary",
        async ( _, _, isCurrent, token ) =>
    {
        if ( await PickLiveAsync( UiText.RibbonImport, [ FilePatterns.ProofingDictionaryPattern ] ).ConfigureAwait(false) is not { } path || !isCurrent() )
            return;
        var bytes = await Storage.ReadResourceAsync( path, token ).ConfigureAwait(false);
        var import = await Task.Run( () => ProofingDictionaryFile.Parse( bytes.AsSpan() ), token ).ConfigureAwait(false);
        if ( !isCurrent() )
            return;
        var project = State.ProjectDictionary.ToArray();
        var personal = await _runtime.PersonalDictionary.RefreshAsync( token ).ConfigureAwait(false);
        if ( !isCurrent() )
            return;
        var selected = await new ProofingDictionaryImportDialog( import, project, personal ).ShowDialog<ProofingDictionaryScope?>( this ).ConfigureAwait(false);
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
            await _runtime.PersonalDictionary.ReplaceAsync( before, changes, token ).ConfigureAwait(false);
            if ( !isCurrent() )
                return;
        }
        UpdateContentCommands();
        GlobalStatus.Text = UiText.Format( UiText.ProofingDictionaryImported, changes.Length - before.Count );
    } );

    private string? ProofingDictionaryExportUnavailable() => FileWriteInProgress ? UiText.WaitForTheCurrentFileWriteToFinish : ProofingOptionsUnavailable();

    private Task ExportProofingDictionaryAsync() => RunDictionaryDialogAsync( "export-dictionary",
        async ( project, personal, isCurrent, token ) =>
    {
        var dialog = new ProofingDictionaryExportDialog( project, personal );
        if ( await dialog.ShowDialog<ProofingDictionaryExportChoice?>( this ).ConfigureAwait(false) is not { } choice || !isCurrent() )
            return;
        var name = "BookProof-" + choice.Language + ProofingDictionaryFile.FileExtension;
        if ( await SaveLivePathAsync( name, FilePatterns.ProofingDictionaryPattern ).ConfigureAwait(false) is not { } path || !isCurrent() || FileWriteInProgress )
            return;
        var entries = choice.Scope == ProofingDictionaryScope.Project ? project : personal;
        var protectedPaths = ProtectedFileInputs().Append( _runtime.PersonalDictionary.SettingsPath );
        token.ThrowIfCancellationRequested();
        await WriteFileAsync( FileWrite.ProofingDictionary,
            async () =>
            {
                await Storage.WriteProofingDictionaryAsync( path, choice.Language, entries, protectedPaths ).ConfigureAwait(false);
                GlobalStatus.Text = UiText.Format( UiText.ProofingDictionaryExported, Path.GetFileName( path ) );
            } ).ConfigureAwait(false);
    } );

    private Task RunDictionaryDialogAsync( string command,
        Func<ProofingTerm[], IReadOnlyList<ProofingTerm>, Func<bool>, CancellationToken, Task> show )
        => RunProofingProjectDialogAsync( command,
            async ( _, _, current, token ) =>
        {
            var project = State.ProjectDictionary.ToArray();
            var personal = await _runtime.PersonalDictionary.RefreshAsync( token ).ConfigureAwait(false);
            if ( current() )
            {
                await show( project, personal, current, token ).ConfigureAwait(false);
            }
        } );

    private bool IsKnownProofingTerm( ProofingDiagnostic finding ) => State.ProjectDictionary.Any( term => term.Accepts( finding ) ) ||
        _runtime.PersonalDictionary.Current.Any( term => term.Accepts( finding ) );
}
