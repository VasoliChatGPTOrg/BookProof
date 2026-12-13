using System.Runtime.CompilerServices;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;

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

    internal bool HasRevision => _session?.Project.After is { IsEpub: true };

    void ISessionParticipant<EditingSession>.Activate( EditingSession session ) => _session = session;

    void ISessionParticipant<EditingSession>.OnChanged()
    {
        if ( !ReferenceEquals( _context?.State, _session?.Workspace ) )
        {
            _context = null;
        }
    }

    public void Dispose()
    {
        _session = null;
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
