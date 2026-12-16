using System.Runtime.CompilerServices;

namespace Vipl.BookProof.Proofing;

public enum ProofingFilter
{
    All, Spelling, Grammar, Ocr, Typography, Unresolved
}

/// <summary>Category and search are independent. Search matches the host's localized presentation of the row.</summary>
public readonly record struct ProofingFilters( ProofingFilter Category, string? Search )
{
    public bool Includes( WorkspaceState state, ProofingDiagnostic finding, bool open )
    {
        var matches = Category switch
        {
            ProofingFilter.Ocr => finding.Category == ProofingDiagnosticKind.Ocr,
            ProofingFilter.Typography => finding.Category == ProofingDiagnosticKind.Typography,
            ProofingFilter.Grammar => finding.Category == ProofingDiagnosticKind.Grammar,
            ProofingFilter.Spelling => finding.Category == ProofingDiagnosticKind.Spelling,
            ProofingFilter.Unresolved => open,
            _ => true
        };
        return matches && !state.DisabledProofingRules.Any( rule => rule.Blocks( finding ) ) &&
            !ProofingLanguages.Excludes( state.DisabledProofingLanguages, finding );
    }
}

/// <summary>Filters belong to one document view. Custom workspaces can share a base layout and still have distinct searches.</summary>
public sealed class ProofingSession : ISessionParticipant<EditingSession>
{
    private readonly ConditionalWeakTable<WorkspaceState, Dictionary<( WorkspaceKind Kind, string? CustomId ), ProofingFilters>> _filters = new();
    private ( WorkspaceState State, WorkspaceKind Kind, string? CustomId )? _context;
    private EditingSession? _session;

    private ( ProofingDiagnostic Finding, string Replacement )? _chosen;

    public ProofingDiagnostic? ActiveFinding { get; private set; }

    public void SelectFinding( ProofingDiagnostic? finding )
    {
        if ( _session is not null )
        {
            ActiveFinding = finding;
        }
    }

    public string? Replacement( ProofingDiagnostic finding ) => _chosen is { } choice && ReferenceEquals( choice.Finding, finding )
        ? choice.Replacement : finding.Suggestion?.After;

    public bool Choose( ProofingDiagnostic finding, string replacement )
    {
        if ( !HasRevision || !finding.Replacements.Contains( replacement, StringComparer.Ordinal ) )
            return false;
        _chosen = ( finding, replacement );
        return true;
    }

    public static string? Unavailable( ProofingSession? view, Func<string, string> text ) => view switch
    {
        null => text( "WorkspaceNotIncluded" ),
        { HasRevision: false } => text( "OpenARevisionEPUBFirst" ),
        _ => null
    };

    internal void ToggleLive( Action clearLiveResults )
    {
        if ( _session is not { Project.After.IsEpub: true } session )
            return;
        var state = session.Workspace;
        state.Proofing = state.Proofing with
        {
            Live = !state.Proofing.Live
        };
        if ( !state.Proofing.Live )
        {
            clearLiveResults();
        }
        session.Touch();
    }

    public ProofingProject? CaptureProject()
    {
        if ( _session is not { } session || session.Project.After is not { IsEpub: true } book )
            return null;
        var version = session.ChangeVersion;
        var state = session.Workspace;
        return new( session, book, Current );

        bool Current() => ReferenceEquals( session, _session ) && ReferenceEquals( state, session.Workspace ) &&
            ReferenceEquals( book, session.Project.After ) && version == session.ChangeVersion;
    }

    internal bool InvalidDraft => _session?.Buffers.Any( buffer => buffer is { Side: BookSide.Revision, Error: not null } ) == true;

    internal bool OcrDisabled => _session?.Workspace.Proofing.OcrProvider == OcrProofingProvider.Disabled;

    internal bool HasRevision => _session?.Project.After is { IsEpub: true };

    void ISessionParticipant<EditingSession>.Activate( EditingSession session ) => _session = session;

    void ISessionParticipant<EditingSession>.OnChanged()
    {
        if ( !ReferenceEquals( _context?.State, _session?.Workspace ) )
        {
            _context = null;
            ActiveFinding = null;
        }
    }

    public void Dispose()
    {
        _session = null;
        _chosen = null;
        ActiveFinding = null;
        _context = null;
        _filters.Clear();
    }

    /// <summary>A different table cannot inherit the selection even when the same finding is visible in both.</summary>
    public bool EnterWorkspace( string? customId )
    {
        if ( _session?.Workspace is not { } state )
            return false;
        var context = ( state, state.ActiveWorkspace, customId );
        if ( _context == context )
            return false;
        _context = context;
        ActiveFinding = null;
        return true;
    }

    public ProofingFilters Filters( string? customId ) => _session?.Workspace is { } state && _filters.TryGetValue( state, out var filters )
        ? filters.GetValueOrDefault( ( state.ActiveWorkspace, customId ) ) : default;

    public void SetSearch( string? customId, string text ) => Set( customId, Filters( customId ) with
    {
        Search = text
    } );

    internal void SetCategory( string? customId, ProofingFilter category ) => Set( customId, Filters( customId ) with
    {
        Category = category
    } );

    private void Set( string? customId, ProofingFilters filters )
    {
        if ( _session?.Workspace is { } state )
        {
            _filters.GetValue( state, static _ => [] )[ ( state.ActiveWorkspace, customId ) ] = filters;
        }
    }
}

/// <summary>An editor result belongs only to the opening view, document and revision.</summary>
public sealed record ProofingProject( EditingSession Session, Book Book, Func<bool> IsCurrent );
