using Vipl.BookProof.BlockEditing;

namespace Vipl.BookProof.SourceEditing;

/// <summary>What a dialog about the selected content or the revision's sources needs from the workspace (#581).</summary>
public interface ISourceDialogHost
{
    EditingSession Session { get; }
    SourceSelectionState Selections { get; }
    SourceContentEdits ContentEdits { get; }

    /// <summary>Whether the workspace has closed, so a late answer must change nothing.</summary>
    bool Closed { get; }

    bool CommandRefused( string id );

    Task<T> ShowAsync<T>( DialogView view );

    /// <summary>The attributes the element should have, or null when cancelled.</summary>
    Task<ImmutableArray<ElementAttribute>?> AttributesAsync( AttributeDialogRequest request );

    Task OpenAsync( DocumentLocation location );

    /// <summary>Shows a committed change that may reach other documents than the active one.</summary>
    Task RefreshAfterStructureChangeAsync();

    void ShowStatus( string message );

    void ReportFailure( Exception failure, string operation, string message );
}
