using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.App.Tests;

/// <summary>Answers individual confirmation prompts for one test window and shows the real dialogs for the rest.</summary>
internal sealed class ScriptedChoices : IStudioChoices
{
    private readonly StudioChoices _native = new();

    internal Func<Task<ConfirmationChoice>>? Unsaved { get; set; }
    internal Func<DocumentLocation, Task<ConfirmationChoice>>? CloseDocument { get; set; }
    internal Func<Task<ConfirmationChoice>>? ReplacePdf { get; set; }
    internal Func<string, Task<ConfirmationChoice>>? RemoveSource { get; set; }

    internal Action<string>? RemoveSourceConsequence { get; set; }
    internal Func<string, Task<ConfirmationChoice>>? WorkspaceCollision { get; set; }

    public Task<ConfirmationChoice> UnsavedProjectAsync( Window owner ) => Unsaved?.Invoke() ?? _native.UnsavedProjectAsync( owner );

    public Task<ConfirmationChoice> CloseDocumentAsync( Window owner, DocumentLocation location )
        => CloseDocument?.Invoke( location ) ?? _native.CloseDocumentAsync( owner, location );

    public Task<ConfirmationChoice> ReplacePdfAsync( Window owner ) => ReplacePdf?.Invoke() ?? _native.ReplacePdfAsync( owner );

    public Task<ConfirmationChoice> WorkspaceCollisionAsync( Window owner, string name ) => WorkspaceCollision?.Invoke( name ) ?? _native.WorkspaceCollisionAsync( owner, name );

    public Task<ConfirmationChoice> RemoveSourceAsync( Window owner, string source, string consequence )
    {
        RemoveSourceConsequence?.Invoke( consequence );
        return RemoveSource?.Invoke( source ) ?? _native.RemoveSourceAsync( owner, source, consequence );
    }
}
