namespace Vipl.BookProof.Proofing;

public sealed partial class ProofingSettingsWorkflow
{
    private async Task EditProofingSettingsAsync()
    {
        if ( host.CaptureProject() is not { } project )
            return;
        var current = State.Proofing;
        var answer = await host.ShowAsync<ProofingSettings?>( new ProofingSettingsDialog( current ) );
        if ( answer is null || answer == current )
            return;
        if ( host.Closed || !project.IsCurrent() || State.Proofing != current )
        {
            host.Report( ControlsText.TypographyContextChanged );
            return;
        }
        State.Proofing = answer;
        host.ResetScope();
        project.Session.Touch();
        host.UpdateContentCommands();
    }

    private Task EditProofingRulesAsync() => RunProofingProjectDialogAsync( "proof-rules",
        async ( _, book, isCurrent, token ) =>
    {
        var sources = host.ReadRevision( book );
        var metadata = book.Metadata.Where( item => item.Name == "language" ).Select( item => item.Value ).ToArray();
        var languages = await Task.Run( () => sources
            .SelectMany( source => ContentLanguages.Read( source.Path, source.Text, token ) )
            .Select( use => use.Language )
            .Concat( metadata )
            .Where( tag => !string.IsNullOrWhiteSpace( tag ) )
                .OfType<string>()
                .Distinct( StringComparer.OrdinalIgnoreCase )
                .Order( StringComparer.OrdinalIgnoreCase )
                .ToArray(),
            token );
        if ( !isCurrent() )
            return;
        var rules = State.DisabledProofingRules;
        var choice = await host.ShowAsync<ProofingRuleSetting[]?>( new ProofingRulesDialog( languages, rules ) );
        if ( choice is null || !isCurrent() || rules.ToHashSet().SetEquals( choice ) )
            return;
        ChangeProofingSettings( () => State.DisabledProofingRules = [ .. choice ] );
        host.UpdateContentCommands();
    } );

    private Task EditProofingLanguagesAsync() => RunProofingProjectDialogAsync( "manage-languages",
        async ( _, book, isCurrent, token ) =>
    {
        var sources = host.ReadRevision( book );
        var project = State.ProjectDictionary.ToArray();
        var personal = await host.Personal.RefreshAsync( token );
        if ( !isCurrent() )
            return;
        var disabled = State.DisabledProofingLanguages.ToArray();
        var packageLanguages = book.Metadata.Where( item => item.Name == "language" ).Select( item => item.Value ).ToArray();
        var languageTags = packageLanguages.Concat( project.Concat( personal ).Select( term => term.Language ) ).Concat( disabled ).ToArray();
        var languages = await Task.Run( () => ProofingLanguages.Catalog( sources.SelectMany( source => ContentLanguages.Read( source.Path, source.Text, token ) )
                .Select( use => use.Language ).Concat( languageTags ) ),
            token );
        if ( !isCurrent() )
            return;
        var dialog = new ProofingLanguagesDialog( languages, disabled, project, personal );
        if ( await host.ShowAsync<string[]?>( dialog ) is not { } excluded || !isCurrent() ||
            disabled.ToHashSet( StringComparer.OrdinalIgnoreCase ).SetEquals( excluded ) )
            return;
        ChangeProofingSettings( () => State.DisabledProofingLanguages = [ .. excluded ] );
        host.UpdateContentCommands();
    } );
}
