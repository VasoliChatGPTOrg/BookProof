namespace Vipl.BookProof.Proofing;

/// <summary>One window's temporary scope belongs to the workspace that selected it.</summary>
public sealed class ProofingScopeCommands
{
    private ( WorkspaceState Workspace, ProofingScopeKind Scope )? _choice;

    public ProofingScopeKind Current( WorkspaceState state ) => _choice is { } chosen && ReferenceEquals( chosen.Workspace, state )
        ? chosen.Scope : state.Proofing.DefaultScope;

    public void Reset() => _choice = null;

    public static ProofingScopeKind? ScopeFor( string command ) => command switch
    {
        "proof-scope-book" => ProofingScopeKind.Book,
        "proof-scope-section" => ProofingScopeKind.Section,
        "proof-scope-selection" => ProofingScopeKind.Selection,
        _ => null
    };

    public void Register<T>( CommandRegistry<T> router, Func<WorkspaceState> state, Action refresh,
        Func<string?> selectionUnavailable, Func<string?> revisionUnavailable ) where T : ICommandDeclaration =>
        router.Register( [ "proof-scope-book", "proof-scope-section", "proof-scope-selection" ],
            id =>
            {
                _choice = ( state(), ScopeFor( id )!.Value );
                refresh();
            },
            id => ScopeFor( id ) == ProofingScopeKind.Selection ? selectionUnavailable() : revisionUnavailable() );

    public ProofingScope Capture( EditingSession session, Func<ProofingRange> captureSelection,
        Func<Book, string?, ( string Path, string Text )[]> readRevision )
    {
        var state = session.Workspace;
        var book = session.Project.After!;
        var scope = Current( state );
        var path = state.ActivePath;
        var selection = scope == ProofingScopeKind.Selection ? captureSelection() : null;
        var sources = readRevision( book, scope == ProofingScopeKind.Book ? null : path )
            .Select( source => new ScopedProofingSource( source.Path,
                source.Text,
                selection?.Anchor ?? 0,
                selection?.Active ?? source.Text.Length,
                [ .. state.ProofingExclusions.Where( exclusion => exclusion.Path == source.Path ) ] ) )
            .ToArray();
        var label = scope switch
        {
            ProofingScopeKind.Section => ControlsText.RibbonCurrentSection,
            ProofingScopeKind.Selection => ControlsText.OptimizationSelection,
            _ => ControlsText.RibbonEntireBook
        };
        return new( session, book, session.ChangeVersion, scope, path, selection, sources, label );
    }

    public bool IsCurrent( ProofingScope request, EditingSession session, Func<string?> unavailable ) =>
        request.IsCurrent( session ) && request.Kind == Current( session.Workspace ) &&
        ( request.Kind == ProofingScopeKind.Book || request.Path == session.Workspace.ActivePath && unavailable() is null ) &&
        request.Selection?.IsCurrent() != false;
}
