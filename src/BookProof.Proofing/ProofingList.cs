namespace Vipl.BookProof.Proofing;

/// <summary>Resolved rows remain selectable for reveal. Corrections and the position counter use only open rows.</summary>
public sealed class ProofingList( ImmutableArray<ProofingFindingRow> rows, ProofingDiagnostic? active )
{
    public ImmutableArray<ProofingFindingRow> Rows { get; } = rows;

    public ImmutableArray<ProofingDiagnostic> Unresolved => field.IsDefault
        ? field = [ .. Rows.Where( row => row.Status == FindingResolution.Open ).Select( row => row.Finding ) ] : field;

    public int Position => active is null ? 0 : Unresolved.IndexOf( active ) + 1;

    public bool ContainsActive => ActiveIndex >= 0;

    private int ActiveIndex
    {
        get
        {
            if ( active is null )
                return - 1;
            for ( var index = 0; index < Rows.Length; index ++ )
            {
                if ( Rows[ index ].Finding == active )
                    return index;
            }
            return - 1;
        }
    }

    public ProofingDiagnostic? Next( int direction ) =>
        FindingNavigation.Step( Rows.Length, ActiveIndex, direction, index => Rows[ index ].Status == FindingResolution.Open ) is { } next
            ? Rows[ next ].Finding : null;
}
