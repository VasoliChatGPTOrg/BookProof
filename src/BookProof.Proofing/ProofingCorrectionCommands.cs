using System.Collections.Immutable;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;
using ProofingEntry = ( string Id, string TitleKey, string Icon );

namespace Vipl.BookProof.Proofing;

/// <summary>The findings registry determines whether a selected result may be edited or ignored.</summary>
public sealed record ProofingCorrections(
    Func<Task> Replace,
    Func<Task> ReplaceMatching,
    Func<Task> ReplaceListed,
    Action Ignore,
    Func<Task> IgnoreMatching,
    Func<Task> EditExclusions,
    Func<string?> CorrectionRefusal,
    Func<string?> IgnoreRefusal,
    Func<string?> PaneRefusal,
    Func<string?> SelectionRefusal,
    Func<bool> HasListedSuggestions );

public sealed class ProofingCorrectionCommands( ProofingCommands navigation, Func<string, string> text )
{
    public const string Exclude = "proof-no-language";
    public const string IgnoreOnce = "ignore-once";
    public const string IgnoreAll = "ignore-all";
    public const string Replace = "replace-proof-issue";
    public const string ReplaceAll = "replace-all-proof";
    public const string ReplaceListed = "replace-listed-proof";

    public static ImmutableArray<ProofingEntry> Exclusions { get; } = [
        ( Exclude, "RibbonExcludeSelectionFromProofing", "languages" )
    ];

    public static ImmutableArray<ProofingEntry> Actions { get; } = [
        ( IgnoreOnce, "RibbonIgnoreOnce", "skip" ),
        ( IgnoreAll, "RibbonIgnoreAll", "skip" ),
        ( Replace, "RibbonReplaceProofingSuggestion", "replace" ),
        ( ReplaceAll, "RibbonReplaceAllMatchingFindings", "replace" ),
        ( ReplaceListed, "RibbonAcceptListedSuggestions", "replace" )
    ];

    public void Register<T>( CommandRegistry<T> router, ProofingCorrections actions ) where T : ICommandDeclaration
    {
        router.Register( Replace, actions.Replace, CorrectionUnavailable );
        router.Register( ReplaceAll, actions.ReplaceMatching, CorrectionUnavailable );
        router.Register( ReplaceListed, actions.ReplaceListed, ListedUnavailable );
        router.Register( Exclude, actions.EditExclusions, () => navigation.RevisionUnavailable() ?? actions.SelectionRefusal() );
        router.Register( IgnoreOnce, actions.Ignore, IgnoreUnavailable );
        router.Register( IgnoreAll, actions.IgnoreMatching, IgnoreUnavailable );
        return;

        string? CorrectionUnavailable() => navigation.SelectionUnavailable() ?? actions.CorrectionRefusal();
        string? IgnoreUnavailable() => navigation.SelectionUnavailable() ?? actions.IgnoreRefusal();
        string? ListedUnavailable() => navigation.NavigationUnavailable() ?? actions.PaneRefusal() ??
            ( actions.HasListedSuggestions() ? null : text( "NoProofingReplacement" ) );
    }
}

/// <summary>Preserve the exact visible suggestions while an editor reviews a batch. Each match keeps its own casing.</summary>
public sealed class ProofingBatch
{
    private readonly ImmutableArray<ProofingDiagnostic> _listed;

    public ProofingBatch( IEnumerable<ProofingDiagnostic> visible )
    {
        _listed = [ .. Listed( visible ) ];
        Choices = _listed;
    }

    public ProofingBatch( IEnumerable<ProofingDiagnostic> visible, ProofingDiagnostic active, string replacement ) : this( visible ) =>
        Choices = [ .. Matching( active, replacement ) ];

    public ImmutableArray<ProofingDiagnostic> Choices { get; }

    public bool StillListed( IEnumerable<ProofingDiagnostic> visible ) => _listed.SequenceEqual( Listed( visible ) );

    private static IEnumerable<ProofingDiagnostic> Listed( IEnumerable<ProofingDiagnostic> visible ) =>
        visible.Where( finding => finding.Suggestion is not null );

    private IEnumerable<ProofingDiagnostic> Matching( ProofingDiagnostic active, string replacement ) =>
        from finding in _listed
        where finding.Category == active.Category && finding.OcrArtifact == active.OcrArtifact &&
            string.Equals( finding.Language, active.Language, StringComparison.OrdinalIgnoreCase ) &&
            string.Equals( finding.MatchText, active.MatchText, StringComparison.OrdinalIgnoreCase )
        let offered = finding == active ? replacement :
            finding.Replacements.FirstOrDefault( item => string.Equals( item, replacement, StringComparison.OrdinalIgnoreCase ) )
        where offered is not null
        select finding.WithReplacement( offered );
}
