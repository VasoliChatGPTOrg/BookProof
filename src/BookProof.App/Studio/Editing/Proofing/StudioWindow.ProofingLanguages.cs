using Vipl.BookProof.App.Dialogs.Proofing;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private Task EditProofingLanguagesAsync() => RunProofingProjectDialogAsync( "manage-languages",
        async ( _, book, isCurrent, token ) =>
    {
        var sources = CaptureRevisionTextSources( book );
        var project = State.ProjectDictionary.ToArray();
        var personal = await _runtime.PersonalDictionary.RefreshAsync( token ).ConfigureAwait(false);
        if ( !isCurrent() )
            return;
        var disabled = State.DisabledProofingLanguages.ToArray();
        var packageLanguages = book.Metadata.Where( item => item.Name == "language" ).Select( item => item.Value ).ToArray();
        var languageTags = packageLanguages.Concat( project.Concat( personal ).Select( term => term.Language ) ).Concat( disabled ).ToArray();
        var languages = await Task.Run( () => ProofingLanguages.Catalog( sources.SelectMany( source => ContentLanguages.Read( source.Path, source.Text, token ) )
                .Select( use => use.Language ).Concat( languageTags ) ),
            token ).ConfigureAwait(false);
        if ( !isCurrent() )
            return;
        var dialog = new ProofingLanguagesDialog( languages, disabled, project, personal );
        if ( await dialog.ShowDialog<string[]?>( this ).ConfigureAwait(false) is not { } excluded || !isCurrent() ||
            disabled.ToHashSet( StringComparer.OrdinalIgnoreCase ).SetEquals( excluded ) )
            return;
        ChangeProofingSettings( () => State.DisabledProofingLanguages = [ .. excluded ] );
        UpdateContentCommands();
    } );
}
