using ScanEntry = ( string Id, string TitleKey, string Icon );

namespace Vipl.BookProof.Proofing;

/// <summary>Explicit provider checks override the run without changing the project preferences.</summary>
public sealed class ProofingScanCommands( Func<ProofingSession?> current, Func<ProofingScopeKind> scope, Func<string?> selectionUnavailable,
    Func<string?> sectionUnavailable, Func<string, string> text )
{
    public const string Ligatures = "cleanup-ligatures";
    public const string MixedScripts = "cleanup-mixed";
    public const string RepeatedPassages = "cleanup-repeated";
    public const string Ocr = "proof-ocr";
    private const string Check = "proof-check";

    private static ImmutableArray<( string Id, string TitleKey, string Icon, ProofingDiagnosticKind Kind )> DirectChecks { get; } = [
        ( "proof-spelling", "RibbonSpelling", "spelling", ProofingDiagnosticKind.Spelling ),
        ( "proof-grammar", "RibbonGrammar", "grammar", ProofingDiagnosticKind.Grammar ),
        ( "proof-typography", "RibbonTypographyChecks", "change-case", ProofingDiagnosticKind.Typography )
    ];

    public static ImmutableArray<ScanEntry> Cleanup { get; } = [
        ( Ligatures, "RibbonCleanUpLigaturesInScope", "typography" )
    ];

    public static ImmutableArray<ScanEntry> Providers { get; } = [
        ( Ocr, "RibbonOcrChecks", "eye" ),
        .. DirectChecks.Select( check => ( check.Id, check.TitleKey, check.Icon ) )
    ];

    public static ImmutableArray<ScanEntry> Combined { get; } = [
        ( Check, "RibbonCheck", "spelling" )
    ];

    public void Register<T>( CommandRegistry<T> router, Func<string, Task> run, Func<Task> inspectOcr, Func<Task> previewLigatures,
        Func<Task> findMixedScripts, Func<Task> findRepeatedPassages ) where T : ICommandDeclaration
    {
        router.Register( Check, () => run( Check ), ScopeUnavailable );
        foreach ( var check in DirectChecks )
        {
            router.Register( check.Id, () => run( check.Id ), ScopeUnavailable );
        }
        router.Register( Ocr, inspectOcr, OcrUnavailable );
        router.Register( Ligatures, previewLigatures, ScopeUnavailable );
        router.Register( MixedScripts, findMixedScripts, sectionUnavailable );
        router.Register( RepeatedPassages, findRepeatedPassages, sectionUnavailable );
    }

    private string? OcrUnavailable() => ScopeUnavailable() ??
        ( current()?.OcrDisabled == true ? text( "OcrProofingProviderUnavailable" ) : null );

    private string? ScopeUnavailable()
    {
        var view = current();
        if ( ProofingSession.Unavailable( view, text ) is { } reason )
            return reason;
        if ( view!.InvalidDraft )
            return text( "FixTheInvalidSourceDraftBeforeTransformingIt" );
        return scope() switch
        {
            ProofingScopeKind.Selection => selectionUnavailable(),
            ProofingScopeKind.Section => sectionUnavailable(),
            _ => null
        };
    }

    public static ProofingSettings Settings( string command, ProofingSettings preferences )
    {
        if ( command == Check )
            return preferences;
        var check = DirectChecks.FirstOrDefault( candidate => candidate.Id == command );
        if ( check.Id is null )
        {
            throw new ArgumentOutOfRangeException( nameof( command ) );
        }
        return preferences with
        {
            CheckOcr = false,
            CheckSpelling = check.Kind == ProofingDiagnosticKind.Spelling,
            CheckGrammar = check.Kind == ProofingDiagnosticKind.Grammar,
            CheckTypography = check.Kind == ProofingDiagnosticKind.Typography
        };
    }
}
