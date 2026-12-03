using Vipl.BookProof.App.Dialogs.Proofing;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private Task EditProofingLanguagesAsync() => RunProofingProjectDialogAsync( "manage-languages",
        async ( _, book, Current, token ) =>
    {
        var sources = CaptureRevisionTextSources( book );
        var project = State.ProjectDictionary.ToArray();
        var personal = await _runtime.PersonalDictionary.RefreshAsync( token );
        if ( !Current() )
            return;
        var disabled = State.DisabledProofingLanguages.ToArray();
        var packageLanguages = book.Metadata.Where( item => item.Name == "language" ).Select( item => item.Value ).ToArray();
        var languageTags = packageLanguages.Concat( project.Concat( personal ).Select( term => term.Language ) ).Concat( disabled ).ToArray();
        var languages = await Task.Run( () => ProofingLanguages.Catalog( sources.SelectMany( source => ContentLanguages.Read( source.Path, source.Text, token ) )
            .Select( use => use.Language ).Concat( languageTags ) ),
            token );
        if ( !Current() )
            return;
        var dialog = new ProofingLanguagesDialog( languages, disabled, project, personal );
        if ( await dialog.ShowDialog<string[]?>( this ) is not { } excluded || !Current() ||
            disabled.ToHashSet( StringComparer.OrdinalIgnoreCase ).SetEquals( excluded ) )
            return;
        ChangeProofingSettings( () => State.DisabledProofingLanguages = [ .. excluded ] );
        UpdateContentCommands();
    } );
}
