using Vipl.BookProof.Modules;
using Vipl.BookProof.Projects;
using Vipl.BookProof.SourceModel;
using Vipl.BookProof.WorkspaceModel;
using NativeCodeEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.SourceEditing.Tests;

// #654 and #581. The window owns controls, so this host rejects any attempt to use a Code editor in Design.
internal sealed class DesignSelectionHost( EditingSession session, List<string>? log = null ) : ISourceSelectionHost, ISourceEditHost, IDisposable
{
    private readonly SourceCommandWorkflows _commands = new();
    private readonly LatestOperation _transforms = new();

    public SourceContentEdits Edits => field ??= new( this, _commands, _transforms );

    public void Dispose()
    {
        _transforms.Dispose();
        _commands.Dispose();
    }

    public EditingSession Session { get; } = session;
    public bool CanApply { get; set; } = true;
    public bool PdfFocused { get; set; }

    public SourceSelectionState Selections => field ??= new( this );

    public bool CanEdit => CanApply;

    public string? Status { get; private set; }
    public int Refreshes { get; private set; }

    public bool CommandRefused( string command ) => false;

    public NativeCodeEditor? FindEditor( SourceBuffer buffer ) => null;

    public void SetContentSelection( SourceBuffer buffer, SourceStructureResult result ) =>
        Selections.SetResult( buffer, result, ( source, offset ) => new( source.Side, source.Path )
        {
            SourceOffset = offset,
            BlockIndex = 0
        } );

    public Task RefreshAfterDraftEditAsync()
    {
        Refreshes ++;
        return Task.CompletedTask;
    }

    public void Report( string message )
    {
        Status = message;
        log?.Add( message );
    }

    public void UpdateDocumentStatus() => log?.Add( "status" );

    public void BeginCodeEdit() => throw new InvalidOperationException();

    public NativeCodeEditor EditorFor( SourceBuffer buffer ) => throw new InvalidOperationException();

    public bool IsCurrent( SourceBuffer buffer, NativeCodeEditor editor ) => throw new InvalidOperationException();

    public int Offset( SourceBuffer buffer, DocumentLocation location ) => location.SourceOffset ?? location.TextOffset;
}
