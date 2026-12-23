using System.Collections.Immutable;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Shell.Preferences;

namespace Vipl.BookProof.Shell.Dialogs;

/// <summary>Creates the Shell views and requests their typed results from the current platform.</summary>
public interface IShellDialogs<in TOwner> : IDialogPresenter<TOwner>
{
    Task<HistoryDirection?> HistoryAsync( TOwner owner, HistoryOverview overview ) =>
        ShowAsync<HistoryDirection?>( owner, new HistoryDialog( overview ) );

    /// <summary>The interface language to show from now on, or null when cancelled (#521).</summary>
    Task<InterfaceLanguage?> InterfaceLanguageAsync( TOwner owner, InterfaceLanguageRequest request ) =>
        ShowAsync<InterfaceLanguage?>( owner, new InterfaceLanguageDialog( request ) );

    /// <summary>The name for a saved layout, or null when cancelled.</summary>
    Task<string?> LayoutNameAsync( TOwner owner, LayoutNameRequest request ) =>
        ShowAsync<string?>( owner, new LayoutNameDialog( request ) );

    /// <summary>Edits a workspace definition; null when cancelled.</summary>
    Task<CustomWorkspace?> WorkspaceDesignAsync( TOwner owner, WorkspaceDesignRequest request ) =>
        ShowAsync<CustomWorkspace?>( owner, new WorkspaceDesignerDialog( request ) );

    /// <summary>The edited list of saved layouts, or null when cancelled.</summary>
    Task<ImmutableArray<NamedWorkspaceLayout>?> ManageLayoutsAsync( TOwner owner, LayoutNameRequest request, Func<WorkspaceLayoutKind, string> kindTitle ) =>
        ShowAsync<ImmutableArray<NamedWorkspaceLayout>?>( owner, new ManageLayoutsDialog( request.Layouts, request.Reserved, kindTitle ) );

    /// <summary>The edited list of kept workspaces, or null when cancelled.</summary>
    Task<ImmutableArray<CustomWorkspace>?> ManageWorkspacesAsync( TOwner owner, ImmutableArray<CustomWorkspace> kept, Func<WorkspaceKind, string> kindTitle ) =>
        ShowAsync<ImmutableArray<CustomWorkspace>?>( owner, new ManageWorkspacesDialog( kept, kindTitle ) );

    Task<PendingDraftChoice?> PendingDraftsAsync( TOwner owner, PendingChanges changes, string? activePath ) =>
        ShowAsync<PendingDraftChoice?>( owner, new PendingDraftsDialog( changes, activePath ) );

    /// <summary>Asks which recovery version to restore, whether to discard them all, or to decide at a later start.</summary>
    async Task<RecoveryDecision> RecoveryAsync( TOwner owner, IReadOnlyList<RecoveryVersion> versions ) =>
        await ShowAsync<RecoveryDecision?>( owner, new RecoveryDialog( versions ) ) ?? new( RecoveryAction.Later );
}
