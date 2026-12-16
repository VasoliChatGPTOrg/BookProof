using System.Collections.Immutable;
using Vipl.BookProof.Core;

namespace Vipl.BookProof.Ribbon.Workspaces;

/// <summary>The picker preview, saved arrangement and command for one built-in layout. Resolve the title in the current UI language.</summary>
public sealed record WorkspaceLayoutChoice( string Id, string TitleKey, bool Navigator, int Editors, bool Inspector, bool Bottom,
    EditingArrangement Arrangement = EditingArrangement.Editing, WorkspaceLayoutKind Kind = WorkspaceLayoutKind.Edit )
{
    public const string Edit = "layout-edit";

    public static ImmutableArray<WorkspaceLayoutChoice> All { get; } =
    [
        new( Edit, "RibbonEditing", true, 1, true, false ),
        new( "layout-reading", "RibbonReading", false, 1, false, false, EditingArrangement.Reading ),
        new( "layout-source", "RibbonSourceEditing", true, 2, false, false, EditingArrangement.SourceEditing ),
        new( "layout-proofreading", "RibbonProofreading", false, 1, true, false, EditingArrangement.Proofreading ),
        new( "layout-compare", "RibbonFullComparison", false, 2, false, true, Kind: WorkspaceLayoutKind.Compare ),
        new( "layout-pdf", "RibbonThreeWayComparison", false, 3, false, true, Kind: WorkspaceLayoutKind.PdfCompare ),
        new( "layout-validation", "Validation", false, 1, false, true, EditingArrangement.Validation )
    ];

    private static readonly ImmutableDictionary<( WorkspaceLayoutKind, EditingArrangement ), WorkspaceLayoutChoice> ByLayout =
        All.ToImmutableDictionary( choice => ( choice.Kind, choice.Arrangement ) );

    private static readonly ImmutableDictionary<string, WorkspaceLayoutChoice> ByCommand = All.ToImmutableDictionary( choice => choice.Id, StringComparer.Ordinal );

    /// <summary>Only Edit uses the saved arrangement. Comparison layouts follow the available sources.</summary>
    public static WorkspaceLayoutChoice Active( WorkspaceLayoutKind kind, EditingArrangement arrangement = EditingArrangement.Editing )
    {
        var key = ( kind, kind == WorkspaceLayoutKind.Edit ? arrangement : EditingArrangement.Editing );
        return ByLayout.GetValueOrDefault( key, All[ 0 ] );
    }

    public static string CommandFor( WorkspaceLayoutKind kind ) =>
        Active( Enum.IsDefined( kind ) ? kind : WorkspaceLayoutKind.Compare ).Id;

    public static EditingArrangement ArrangementFor( string command ) => ByCommand.GetValueOrDefault( command )?.Arrangement ?? EditingArrangement.Editing;

    public static WorkspaceLayoutKind Target( string command, WorkspaceLayoutKind current ) => ByCommand.GetValueOrDefault( command )?.Kind ?? current;

    /// <summary>Reset preserves the current layout unless its revision or three-way sources are missing.</summary>
    public static WorkspaceLayoutKind ResetTarget( WorkspaceLayoutKind current, bool hasRevision, bool canComparePdf ) =>
        current == WorkspaceLayoutKind.Edit && !hasRevision || current == WorkspaceLayoutKind.PdfCompare && !canComparePdf
            ? WorkspaceLayoutKind.Compare : current;
}
