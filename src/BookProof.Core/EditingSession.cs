using System.Xml;
using System.Xml.Linq;

namespace BookProof.Core;

/// <summary>A source buffer lives independently of its open/closed editor controls.</summary>
public sealed partial class SourceBuffer( BookSide side, string path, string source, bool readOnly )
{
    public BookSide Side
    {
        get;
    } = side;
    public string Path
    {
        get;
    } = path;
    public bool ReadOnly
    {
        get;
    } = readOnly;
    public string Baseline
    {
        get; internal set;
    } = source;
    public string Draft
    {
        get; private set;
    } = source;
    public string ValidPreview
    {
        get; private set;
    } = source;
    public string? Error
    {
        get; private set;
    }
    public SourceDiagnostic? Diagnostic
    {
        get; private set;
    }
    public int Revision
    {
        get; private set;
    }
    public bool Modified=>! ReadOnly && Draft != Baseline;
    private bool _requireXhtml = true;
    public event EventHandler? Changed;
    public void Update( string value, bool requireXhtml = true )
    {
        if ( ReadOnly )
        {
            throw new InvalidOperationException( "The original is read only." );
        }

        if ( value == Draft )
            return;
        var before = Draft;
        var beforeXhtml = _requireXhtml;
        var beforePreview = Error == null ? null:ValidPreview;
        Draft = value;
        Revision ++;
        _requireXhtml = requireXhtml;
        ValidateCurrent( );
        RecordDraftEdit( before, beforeXhtml, beforePreview );
        Changed?.Invoke( this, EventArgs.Empty );
    }
    internal void Inspect( bool requireXhtml )
    {
        _requireXhtml = requireXhtml;
        ValidateCurrent( );
    }
    private void ValidateCurrent( )
    {
        try
        {
            if ( _requireXhtml )
            {
                ValidateXhtml( Draft );
            }

            ValidPreview = Draft;
            Error = null;
            Diagnostic = null;
        }
        catch ( XmlException ex )
        {
            Error = $"Line {ex.LineNumber}, column {ex.LinePosition}: {ex.Message}";
            Diagnostic = SourceDiagnostic.Syntax( Draft, ex );
        }
        catch ( InvalidDataException ex )
        {
            Error = ex.Message;
            Diagnostic = SourceDiagnostic.Root( Draft, ex.Message );
        }
    }
    public void Discard( )
    {
        ClearDraftHistory( );
        Draft = Baseline;
        ValidPreview = Baseline;
        ValidateCurrent( );
        Revision ++;
        Changed?.Invoke( this, EventArgs.Empty );
    }
    internal void Accept( string source )
    {
        ClearDraftHistory( );
        Baseline = source;
        Draft = source;
        ValidPreview = source;
        ValidateCurrent( );
        Revision ++;
        Changed?.Invoke( this, EventArgs.Empty );
    }
    internal void CommitBaseline( string source, int stagedRevision )
    {
        if ( Revision == stagedRevision )
        {
            Accept( source );
            return;
        }
        Baseline = source;
        RebaseDraftHistory( source );
        Revision ++;
        Changed?.Invoke( this, EventArgs.Empty );
    }
    public static void ValidateXhtml( string source )
    {
        using var reader = SourceText.ReadXml( source );
        var document = XDocument.Load( reader );
        if ( document.Root?.Name != XName.Get( "html", "http://www.w3.org/1999/xhtml" ) )
        {
            throw new InvalidDataException( "EPUB source requires an html root in the XHTML namespace." );
        }
    }
}

/// <summary>Shared document, draft and transaction model; rendering never owns book data.</summary>
public sealed partial class EditingSession
{
    public ReviewProject Project
    {
        get; private set;
    }
    public WorkspaceState Workspace
    {
        get;
    }
    private readonly List<SourceBuffer> _buffers = [ ];
    public IReadOnlyList<SourceBuffer> Buffers
    {
        get;
    }
    public bool Dirty
    {
        get; private set;
    }
    public event EventHandler? Changed;
    public long ChangeVersion
    {
        get; private set;
    }
    public bool HasDrafts=>Buffers.Any( b=>b.Modified );
    private readonly TransactionHistory<Snapshot> _history;
    private readonly SnapshotAssets _snapshotAssets = new( );
    private bool _acceptingBuffers;
    public bool CanUndo=>_history.CanUndo;
    public bool CanRedo=>_history.CanRedo;
    public long HistoryBytes=>_history.Bytes;
    public int HistoryCount=>_history.Count;
    public int TrimmedHistoryCount=>_history.Dropped;
    public EditingSession( ReviewProject? project = null, WorkspaceState? workspace = null, int historyLimit = 64, long historyByteLimit = 128L * 1024 * 1024 )
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero( historyLimit );
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero( historyByteLimit );
        _history = new( snapshot=>snapshot.Book.Assets, historyLimit, historyByteLimit );
        Buffers = _buffers.AsReadOnly( );
        Project = project ?? new( );
        Workspace = workspace ?? Project.Workspace;
        Project.Workspace = Workspace;
    }
    public Book? BookFor( BookSide side )=>side == BookSide.Original ? Project.Before:Project.After;
    public void SetBook( BookSide side, Book book )
    {
        if ( HasDrafts )
        {
            throw new InvalidOperationException( "Apply or discard drafts before replacing a book." );
        }

        if ( side == BookSide.Revision && ! book.IsEpub )
        {
            throw new InvalidDataException( "The revision must be an EPUB." );
        }

        if ( BookFor( side ) != null )
        {
            foreach ( var key in Workspace.Documents.Keys.Where( k=>k.StartsWith( side + ":", StringComparison.Ordinal ) ).ToArray( ) )
            {
                Workspace.Documents.Remove( key );
            }

            Workspace.ActiveResources.Remove( side );
            Workspace.ReadingResources.Remove( side );
            Workspace.CodeReadingResources.Remove( side );
            Workspace.DesignReadingResources.Remove( side );
        }
        if ( side == BookSide.Original )
        {
            Project.Before = book;
            Project.PageMapping = new( );
        }
        else
        {
            Project.After = book;
            _history.Clear( );
            _snapshotAssets.Clear( );
        }
        Workspace.OpenDocuments.Remove( side );
        foreach ( var buffer in _buffers.Where( buffer=>buffer.Side == side ) )
        {
            buffer.Changed -= OnBufferChanged;
        }

        _buffers.RemoveAll( b=>b.Side == side );
        Project.Reviewed.Clear( );
        Workspace.Mode = Project.Before == null ? WorkMode.Edit:WorkMode.Compare;
        Workspace.ActiveSide = side;
        Workspace.ActivePath = book.Documents.FirstOrDefault( )?.Path;
        Touch( );
    }
    public SourceBuffer Open( BookSide side, string path )
    {
        var existing = Buffers.FirstOrDefault( b=>b.Side == side && b.Path == path );
        if ( existing != null )
            return existing;
        var book = BookFor( side ) ?? throw new InvalidOperationException( "Open a book first." );
        if ( ! book.Resources.TryGetValue( path, out var bytes ) )
        {
            throw new InvalidDataException( "Resource no longer exists: " + path );
        }

        var document = book.AllDocuments.FirstOrDefault( d=>d.Path == path );
        var editable = side == BookSide.Revision && document != null;
        var buffer = new SourceBuffer( side, path, document?.Serialize( ) ?? Book.Decode( bytes ), ! editable );
        buffer.Inspect( book.IsEpub && document != null );
        _buffers.Add( buffer );
        buffer.Changed += OnBufferChanged;
        return buffer;
    }
    private void OnBufferChanged( object? sender, EventArgs args )
    {
        if ( sender is SourceBuffer buffer && ( ! _acceptingBuffers || buffer.Modified ) )
        {
            Touch( );
        }
    }
    public void UpdateDraft( SourceBuffer buffer, string source )
    {
        if ( ! Buffers.Contains( buffer ) )
        {
            throw new InvalidOperationException( "Buffer belongs to another session." );
        }

        buffer.Update( source, BookFor( buffer.Side )?.IsEpub == true );
    }
    public async Task ApplyDraftsAsync( CancellationToken ct = default )
    {
        var modified = Buffers.Where( b=>b.Modified ).Select( b=>( Buffer:b, Revision:b.Revision, Draft:b.Draft, Baseline:b.Baseline ) ).ToArray( );
        if ( modified.Length == 0 )
            return;
        var after = Project.After ?? throw new InvalidOperationException( "Open a revision first." );
        var snapshot = Capture( after, ct );
        var staged = await snapshot.Book.RestoreAsync( ct );
        foreach ( var buffer in modified )
        {
            if ( after.GetDocumentSource( buffer.Buffer.Path ) != buffer.Baseline )
            {
                throw new InvalidOperationException( "Draft conflict in " + buffer.Buffer.Path + "; reload or discard the draft." );
            }

            try
            {
                await staged.ReplaceDocumentSourceAsync( buffer.Buffer.Path, buffer.Draft, ct );
            }
            catch ( Exception ex ) when ( ex is XmlException or InvalidDataException )
            {
                throw new InvalidDataException( buffer.Buffer.Path + ": " + ex.Message, ex );
            }
        }
        ct.ThrowIfCancellationRequested( );
        if ( ! ReferenceEquals( Project.After, after ) )
        {
            throw new InvalidOperationException( "The revision changed while applying drafts; retry with the current book." );
        }

        _history.Push( snapshot );
        Project.After = staged;
        Project.Reviewed.Clear( );
        Touch( );
        AcceptBuffers( ( )=>
        {
            foreach ( var buffer in modified )
            {
                buffer.Buffer.CommitBaseline( staged.GetDocumentSource( buffer.Buffer.Path ), buffer.Revision );
            }
        } );
        RefreshCleanBuffers( );
    }
    public async Task ReplaceChangeAsync( Comparison comparison, TextChange change, string replacement, CancellationToken ct = default )
    {
        if ( HasDrafts )
        {
            throw new InvalidOperationException( "Apply or discard source drafts before correcting differences." );
        }

        var after = Project.After ?? throw new InvalidOperationException( "Open a revision first." );
        var version = ChangeVersion;
        var snapshot = Capture( after, ct );
        var staged = await snapshot.Book.RestoreAsync( ct );
        var fresh = ComparisonEngine.Compare( Project.Before !, staged, Project.Options, ct );
        var selected = fresh.Changes.FirstOrDefault( c=>c.Fingerprint == change.Fingerprint )
            ?? throw new InvalidOperationException( "This change is stale; compare again." );
        TextEditor.Replace( fresh.After, selected.AfterStart, selected.AfterLength, replacement );
        if ( staged.IsEpub )
        {
            foreach ( var document in staged.AllDocuments.Where( d=>d.Dirty ) )
            {
                SourceBuffer.ValidateXhtml( document.Serialize( ) );
            }
        }

        ct.ThrowIfCancellationRequested( );
        if ( ! ReferenceEquals( Project.After, after ) || version != ChangeVersion || HasDrafts )
        {
            throw new InvalidOperationException( "The session changed while correcting the difference. Your current work is retained; compare again." );
        }

        _history.Push( snapshot );
        Project.After = staged;
        Project.Reviewed.Clear( );
        Touch( );
        RefreshCleanBuffers( );
    }
    public void MarkReviewed( TextChange change, bool reviewed )
    {
        if ( reviewed )
        {
            Project.Reviewed.Add( change.Fingerprint );
        }
        else
        {
            Project.Reviewed.Remove( change.Fingerprint );
        }

        Touch( );
    }
    public void Touch( )
    {
        ChangeVersion ++;
        Dirty = true;
        Changed?.Invoke( this, EventArgs.Empty );
    }
    public void MarkSaved( )
    {
        Dirty = false;
        Changed?.Invoke( this, EventArgs.Empty );
    }
    public bool MarkSaved( long expectedVersion )
    {
        if ( expectedVersion != ChangeVersion || HasDrafts )
            return false;
        MarkSaved( );
        return true;
    }
    public async Task UndoAsync( CancellationToken ct = default )=>await RestoreAsync( false, ct );
    public async Task RedoAsync( CancellationToken ct = default )=>await RestoreAsync( true, ct );
    private async Task RestoreAsync( bool redo, CancellationToken ct )
    {
        if ( HasDrafts )
        {
            throw new InvalidOperationException( "Apply or discard drafts before Undo/Redo." );
        }

        if ( ! ( redo ? CanRedo:CanUndo ) || Project.After == null )
            return;
        var previous = _history.Peek( redo );
        var after = Project.After;
        var version = ChangeVersion;
        var staged = await previous.Book.RestoreAsync( ct );
        var current = Capture( after, ct );
        ct.ThrowIfCancellationRequested( );
        if ( ! ReferenceEquals( after, Project.After ) || version != ChangeVersion || HasDrafts )
        {
            throw new InvalidOperationException( "The session changed while restoring history. Your current work is retained." );
        }

        _history.Move( current, redo );
        Project.After = staged;
        Project.Reviewed = new( previous.Reviewed );
        Touch( );
        RefreshCleanBuffers( );
    }
    private Snapshot Capture( Book book, CancellationToken ct )=>new( BookSnapshot.Capture( book, _snapshotAssets, ct ), [ .. Project.Reviewed ] );
    private void RefreshCleanBuffers( )
    {
        AcceptBuffers( ( )=>
        {
            foreach ( var buffer in Buffers.Where( b=>! b.Modified && b.Side == BookSide.Revision ) )
            {
                if ( Project.After?.Resources.TryGetValue( buffer.Path, out var bytes ) == true )
                {
                    buffer.Accept( Project.After.AllDocuments.Any( d=>d.Path == buffer.Path ) ? Project.After.GetDocumentSource( buffer.Path ):Book.Decode( bytes ) );
                }
            }
        } );
    }
    private void AcceptBuffers( Action action )
    {
        _acceptingBuffers = true;
        try
        {
            action( );
        }
        finally
        {
            _acceptingBuffers = false;
        }
    }
    private sealed record Snapshot( BookSnapshot Book, string[ ] Reviewed );
}
