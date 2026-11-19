using System.Xml;
using System.Xml.Linq;

namespace BookProof.Core;

/// <summary>A source buffer lives independently of its open/closed editor controls.</summary>
public sealed partial class SourceBuffer( BookSide side, string path, string source, bool readOnly )
{
    public BookSide Side { get; } = side;
    public string Path { get; } = path;
    public bool ReadOnly { get; } = readOnly;
    public string Baseline { get; internal set; } = source;
    public string Draft { get; private set; } = source;
    public string ValidPreview { get; private set; } = source;
    public string? Error { get; private set; }
    public SourceDiagnostic? Diagnostic { get; private set; }
    public int Revision { get; private set; }

    public bool Modified => !ReadOnly && Draft != Baseline;

    private bool _requireXhtml = true;

    public event EventHandler? Changed;

    public void Update( string value, bool requireXhtml = true )
    {
        if ( ReadOnly )
        {
            throw new InvalidOperationException( ErrorText.TheOriginalIsReadOnly );
        }

        if ( value == Draft )
            return;
        var before = Draft;
        var beforeXhtml = _requireXhtml;
        var beforePreview = Error is null ? null : ValidPreview;
        Draft = value;
        Revision ++;
        _requireXhtml = requireXhtml;
        ValidateCurrent();
        RecordDraftEdit( before, beforeXhtml, beforePreview );
        Changed?.Invoke( this, EventArgs.Empty );
    }

    internal void Inspect( bool requireXhtml )
    {
        _requireXhtml = requireXhtml;
        ValidateCurrent();
    }

    private void ValidateCurrent()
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
            Error = ErrorText.Format( ErrorText.LineColumn, ex.LineNumber, ex.LinePosition, ex.Message );
            Diagnostic = SourceDiagnostic.Syntax( Draft, ex );
        }
        catch ( InvalidDataException ex )
        {
            Error = ex.Message;
            Diagnostic = SourceDiagnostic.Root( Draft, ex.Message );
        }
    }

    public void Discard()
    {
        ClearDraftHistory();
        Draft = Baseline;
        ValidPreview = Baseline;
        ValidateCurrent();
        Revision ++;
        Changed?.Invoke( this, EventArgs.Empty );
    }

    internal void Accept( string source )
    {
        ClearDraftHistory();
        Baseline = source;
        Draft = source;
        ValidPreview = source;
        ValidateCurrent();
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
        if ( document.Root?.Name != XName.Get( HtmlTags.Html, XmlNamespaces.Xhtml ) )
        {
            throw new InvalidDataException( ErrorText.EPUBSourceRequiresAnHtmlRootInTheXHTML );
        }
    }
}

/// <summary>Shared document, draft and transaction model; rendering never owns book data.</summary>
public sealed partial class EditingSession
{
    public const int DefaultHistoryLimit = 64;
    public const long DefaultHistoryByteLimit = 128L * 1024 * 1024;

    public ReviewProject Project { get; private set; }
    public WorkspaceState Workspace { get; }

    private readonly List<SourceBuffer> _buffers = [];

    public IReadOnlyList<SourceBuffer> Buffers { get; }
    public bool Dirty { get; private set; }

    public event EventHandler? Changed;

    public long ChangeVersion { get; private set; }

    public bool HasDrafts => Buffers.Any( b => b.Modified );

    private readonly TransactionHistory<Snapshot> _history;
    private bool _acceptingBuffers;

    public bool CanUndo => _history.CanUndo;

    public bool CanRedo => _history.CanRedo;

    public long HistoryBytes => _history.Bytes;

    public int HistoryCount => _history.Count;

    public int TrimmedHistoryCount => _history.Dropped;

    public EditingSession( ReviewProject? project = null, WorkspaceState? workspace = null, int historyLimit = DefaultHistoryLimit, long historyByteLimit = DefaultHistoryByteLimit )
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero( historyLimit );
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero( historyByteLimit );
        _history = new( snapshot => snapshot.Book.Assets, historyLimit, historyByteLimit );
        Buffers = _buffers.AsReadOnly();
        Project = project ?? new();
        Workspace = workspace ?? Project.Workspace;
        Project.ReplaceWorkspace( Workspace );
    }

    public Book? BookFor( BookSide side ) => side == BookSide.Original ? Project.Before : Project.After;

    public bool CanAttachWithoutReplacement( BookSide side ) => side == BookSide.Original && Project.Before is null
        && Project.Reviewed.Count == 0 && Project.PageMapping is { Offset: 0, Anchors.Count: 0 };

    public SourceBuffer? FindBuffer( BookSide side, string? path ) =>
        path is null ? null : Buffers.FirstOrDefault( buffer => buffer.Side == side && buffer.Path == path );

    public void SetBook( BookSide side, Book book )
    {
        if ( HasDrafts && !CanAttachWithoutReplacement( side ) )
        {
            throw new InvalidOperationException( ErrorText.ApplyOrDiscardDraftsBeforeReplacingABook );
        }

        if ( side == BookSide.Revision && !book.IsEpub )
        {
            throw new InvalidDataException( ErrorText.TheRevisionMustBeAnEPUB );
        }

        if ( BookFor( side ) is not null )
        {
            foreach ( var key in Workspace.Documents.Keys.Where( k => k.StartsWith( side + ":", StringComparison.Ordinal ) ).ToArray() )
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
            Project.ReplaceBook( BookSide.Original, book );
            Project.ResetPageMapping();
        }
        else
        {
            Project.ReplaceBook( BookSide.Revision, book );
            _history.Clear();
        }
        Workspace.OpenDocuments.Remove( side );
        foreach ( var buffer in _buffers.Where( buffer => buffer.Side == side ) )
        {
            buffer.Changed -= OnBufferChanged;
        }

        _buffers.RemoveAll( b => b.Side == side );
        Project.ReplaceReviewed( [] );
        if ( side == BookSide.Original )
        {
            Workspace.Mode = WorkMode.Compare;
        }
        else if ( Project.Before is null )
        {
            Workspace.Mode = WorkMode.Edit;
        }
        Workspace.ActiveSide = side;
        Workspace.ActivePath = book.Documents.FirstOrDefault()?.Path;
        Touch();
    }

    public SourceBuffer Open( BookSide side, string path )
    {
        var existing = FindBuffer( side, path );
        if ( existing is not null )
            return existing;
        var book = BookFor( side ) ?? throw new InvalidOperationException( ErrorText.OpenABookFirst );
        if ( !book.Resources.TryGetValue( path, out var bytes ) )
        {
            throw new InvalidDataException( ErrorText.Format( ErrorText.ResourceNoLongerExists, path ) );
        }

        var document = book.FindDocument( path );
        var editable = side == BookSide.Revision && document is not null;
        var buffer = new SourceBuffer( side, path, document?.Serialize() ?? Book.Decode( bytes ), !editable );
        buffer.Inspect( book.IsEpub && document is not null );
        _buffers.Add( buffer );
        buffer.Changed += OnBufferChanged;
        return buffer;
    }

    private void OnBufferChanged( object? sender, EventArgs args )
    {
        if ( sender is SourceBuffer buffer && ( !_acceptingBuffers || buffer.Modified ) )
        {
            Touch();
        }
    }

    public void UpdateDraft( SourceBuffer buffer, string source )
    {
        if ( !Buffers.Contains( buffer ) )
        {
            throw new InvalidOperationException( ErrorText.BufferBelongsToAnotherSession );
        }

        buffer.Update( source, BookFor( buffer.Side )?.IsEpub == true );
    }

    public async Task ApplyDraftsAsync( CancellationToken ct = default )
    {
        var modified = Buffers
            .Where( b => b.Modified )
            .Select( b => ( Buffer: b, Revision: b.Revision, Draft: b.Draft, Baseline: b.Baseline ) )
            .ToArray();
        if ( modified.Length == 0 )
            return;
        var after = Project.After ?? throw new InvalidOperationException( ErrorText.OpenARevisionFirst );
        var revision = BookRevision.Capture( after );
        var snapshot = Capture( after, ct );
        var inputs = modified.Select( entry =>
            ( Path: entry.Buffer.Path, entry.Draft, MatchesBaseline: after.GetDocumentSource( entry.Buffer.Path ) == entry.Baseline ) ).ToArray();
        var staged = await Task.Run( async () =>
        {
            var book = await snapshot.Book.RestoreAsync( ct ).ConfigureAwait( false );
            foreach ( var ( path, source, matchesBaseline ) in inputs )
            {
                if ( !matchesBaseline )
                {
                    throw new InvalidOperationException( ErrorText.Format( ErrorText.DraftConflictInReloadOrDiscardTheDraft, path ) );
                }
                try
                {
                    await book.ReplaceDocumentSourceAsync( path, source, ct ).ConfigureAwait( false );
                }
                catch ( Exception ex ) when ( ex is XmlException or InvalidDataException )
                {
                    throw new InvalidDataException( ErrorText.Format( ErrorText.Message, path, ex.Message ), ex );
                }
            }

            return book;
        },
            ct ).ConfigureAwait( ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.ForceYielding );

        ct.ThrowIfCancellationRequested();
        if ( !revision.MatchesCurrent( Project.After ) )
        {
            throw new InvalidOperationException( ErrorText.TheRevisionChangedWhileApplyingDraftsRetryWithThe );
        }

        _history.Push( snapshot );
        Project.ReplaceBook( BookSide.Revision, staged );
        Project.ReplaceReviewed( [] );
        Touch();
        AcceptBuffers( () =>
        {
            foreach ( var buffer in modified )
            {
                buffer.Buffer.CommitBaseline( staged.GetDocumentSource( buffer.Buffer.Path ), buffer.Revision );
            }
        } );
        RefreshCleanBuffers();
    }

    public async Task ReplaceChangeAsync( Comparison comparison, TextChange change, string replacement, CancellationToken ct = default )
    {
        if ( HasDrafts )
        {
            throw new InvalidOperationException( ErrorText.ApplyOrDiscardSourceDraftsBeforeCorrectingDifferences );
        }

        var after = Project.After ?? throw new InvalidOperationException( ErrorText.OpenARevisionFirst );
        var version = ChangeVersion;
        var original = BookRevision.Capture( Project.Before );
        var options = Project.Options;
        var revision = BookRevision.Capture( after );
        var snapshot = Capture( after, ct );
        var staged = await snapshot.Book.RestoreAsync( ct );
        var fresh = ComparisonEngine.Compare( original.Book!, staged, options, ct );
        var selected = fresh.Changes.FirstOrDefault( c => c.Fingerprint == change.Fingerprint )
            ?? throw new InvalidOperationException( ErrorText.ThisChangeIsStaleCompareAgain );
        TextEditor.Replace( fresh.After, selected.AfterStart, selected.AfterLength, replacement );
        if ( staged.IsEpub )
        {
            foreach ( var document in staged.AllDocuments.Where( d => d.Dirty ) )
            {
                SourceBuffer.ValidateXhtml( document.Serialize() );
            }
        }

        ct.ThrowIfCancellationRequested();
        if ( !revision.MatchesCurrent( Project.After ) || !original.MatchesCurrent( Project.Before ) ||
            options != Project.Options || version != ChangeVersion || HasDrafts )
        {
            throw new InvalidOperationException( ErrorText.TheSessionChangedWhileCorrectingTheDifferenceYourCurrent );
        }

        _history.Push( snapshot );
        Project.ReplaceBook( BookSide.Revision, staged );
        Project.ReplaceReviewed( [] );
        Touch();
        RefreshCleanBuffers();
    }

    public bool ChangeComparisonOptions( CompareOptions options ) => TouchIf( Project.ChangeOptions( options ) );

    public void ChangeValidationProfile( ValidationProfile profile )
    {
        ArgumentNullException.ThrowIfNull( profile );
        Project.ReplaceProfile( profile );
        Touch();
    }

    public void MarkReviewed( TextChange change, bool reviewed )
    {
        Project.SetReviewed( change.Fingerprint, reviewed );
        Touch();
    }

    public void Touch()
    {
        ChangeVersion ++;
        Dirty = true;
        Changed?.Invoke( this, EventArgs.Empty );
    }

    private bool TouchIf( bool changed )
    {
        if ( changed )
        {
            Touch();
        }

        return changed;
    }

    public void MarkSaved()
    {
        Dirty = false;
        Changed?.Invoke( this, EventArgs.Empty );
    }

    public bool MarkSaved( long expectedVersion )
    {
        if ( expectedVersion != ChangeVersion || HasDrafts )
            return false;
        MarkSaved();
        return true;
    }

    public async Task UndoAsync( CancellationToken ct = default ) => await RestoreAsync( false, ct );

    public async Task RedoAsync( CancellationToken ct = default ) => await RestoreAsync( true, ct );

    private async Task RestoreAsync( bool redo, CancellationToken ct )
    {
        if ( HasDrafts )
        {
            throw new InvalidOperationException( ErrorText.ApplyOrDiscardDraftsBeforeUndoRedo );
        }

        if ( !( redo ? CanRedo : CanUndo ) || Project.After is null )
            return;
        var previous = _history.Peek( redo );
        var after = Project.After;
        var version = ChangeVersion;
        var revision = BookRevision.Capture( after );
        var staged = await previous.Book.RestoreAsync( ct );
        ct.ThrowIfCancellationRequested();
        if ( !revision.MatchesCurrent( Project.After ) || version != ChangeVersion || HasDrafts )
        {
            throw new InvalidOperationException( ErrorText.TheSessionChangedWhileRestoringHistoryYourCurrentWork );
        }

        _history.Move( Capture( after, ct ), redo );
        Project.ReplaceBook( BookSide.Revision, staged );
        Project.ReplaceReviewed( previous.Reviewed );
        Touch();
        RefreshCleanBuffers();
    }

    private Snapshot Capture( Book book, CancellationToken ct ) => new( BookSnapshot.Capture( book, ct ), [ .. Project.Reviewed ] );

    private void RefreshCleanBuffers()
    {
        AcceptBuffers( () =>
        {
            foreach ( var buffer in Buffers.Where( b => !b.Modified && b.Side == BookSide.Revision ) )
            {
                if ( Project.After?.Resources.TryGetValue( buffer.Path, out var bytes ) == true )
                {
                    buffer.Accept( Project.After.FindDocument( buffer.Path )?.Serialize() ?? Book.Decode( bytes ) );
                }
            }
        } );
    }

    private void AcceptBuffers( Action action )
    {
        _acceptingBuffers = true;
        try
        {
            action();
        }
        finally
        {
            _acceptingBuffers = false;
        }
    }

    private sealed record Snapshot( BookSnapshot Book, string[] Reviewed );
}
