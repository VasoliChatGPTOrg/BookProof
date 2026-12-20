namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private bool IsKnownProofingTerm( ProofingDiagnostic finding ) => State.ProjectDictionary.Any( term => term.Accepts( finding ) ) ||
        _runtime.PersonalDictionary.Current.Any( term => term.Accepts( finding ) );
}
