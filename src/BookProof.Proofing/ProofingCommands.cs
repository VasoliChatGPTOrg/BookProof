using System.Collections.Immutable;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Proofing;

/// <summary>Opening the list, revealing a selection and changing a filter have different prerequisites.</summary>
public sealed class ProofingCommands( Func<ProofingSession?> current, Func<string?> customId, Func<bool> hasResults, Func<bool> hasSelection,
    Func<string, string> text )
{
    public const string Show = "issue-navigation";
    public const string Previous = "proof-issue-previous";
    public const string Next = "proof-issue-next";
    public const string Reveal = "proof-issue-reveal";

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Panel { get; } = [
        ( Show, "RibbonNavigateProofingIssues", "list" )
    ];

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Steps { get; } = [
        ( Previous, "RibbonPreviousIssue", "previous" ),
        ( Next, "RibbonNextIssue", "next" )
    ];

    private static readonly ( string Id, ProofingFilter Filter )[] Categories = [
        ( "proof-filter-all", ProofingFilter.All ),
        ( "proof-filter-spelling", ProofingFilter.Spelling ),
        ( "proof-filter-grammar", ProofingFilter.Grammar ),
        ( "proof-filter-ocr", ProofingFilter.Ocr ),
        ( "proof-filter-typography", ProofingFilter.Typography ),
        ( "proof-filter-unresolved", ProofingFilter.Unresolved )
    ];

    public ImmutableArray<string> Register<T>( CommandRegistry<T> router, Func<Task> show, Func<int, Task> move, Func<Task> reveal,
        Action refresh ) where T : ICommandDeclaration => router.RegisterGroup( () =>
    {
        router.Register( Show, show, NavigationUnavailable );
        router.Register( Previous, () => move( - 1 ), NavigationUnavailable );
        router.Register( Reveal, reveal, SelectionUnavailable );
        router.Register( Next, () => move( 1 ), NavigationUnavailable );
        foreach ( var ( id, filter ) in Categories )
        {
            router.Register( id, () =>
            {
                current()?.SetCategory( customId(), filter );
                refresh();
            }, FilterUnavailable );
        }
    } );

    private string? FilterUnavailable() => current() switch
    {
        null => text( "WorkspaceNotIncluded" ),
        { HasRevision: false } => text( "OpenARevisionEPUBFirst" ),
        _ => null
    };

    public string? NavigationUnavailable() => FilterUnavailable() ?? ( hasResults() ? null : text( "ProofingQueueRequiresCheck" ) );

    public string? SelectionUnavailable() => NavigationUnavailable() ?? ( hasSelection() ? null : text( "SelectProofingIssueFirst" ) );
}
