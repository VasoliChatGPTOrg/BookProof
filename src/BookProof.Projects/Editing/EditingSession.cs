using Vipl.BookProof.BookModel.Localization;
using Vipl.BookProof.Projects.Localization;

namespace Vipl.BookProof.Projects;

/// <summary>Shared document, draft and transaction model; rendering never owns book data.</summary>
public sealed partial class EditingSession
{
    private const int DefaultHistoryLimit = 64;
    public const long DefaultHistoryByteLimit = 128L * 1024 * 1024;

    public ReviewProject Project { get; }
    public WorkspaceState Workspace { get; }

    private readonly List<SourceBuffer> _buffers = [];

    public IReadOnlyList<SourceBuffer> Buffers { get; }
    public bool Dirty { get; private set; }

    public event EventHandler? Changed;

    /// <summary>Identifies this session, so a preview can state which session it was read from.</summary>
    public Guid Id { get; } = Guid.NewGuid();

    public long ChangeVersion { get; private set; }

    public bool HasDrafts => Buffers.Any( b => b.Modified );

    private readonly TransactionHistory<Snapshot> _history;
    private readonly HistoryClock _clock = new();
    private readonly SuppressionScope _acceptingBuffers = new();

    public EditingSession( ReviewProject? project = null, WorkspaceState? workspace = null, int historyLimit = DefaultHistoryLimit, long historyByteLimit = DefaultHistoryByteLimit )
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero( historyLimit );
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero( historyByteLimit );
        _history = new( snapshot => snapshot.Book.Assets, historyLimit, historyByteLimit, ReviewMetadataBytes );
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

    /// <summary>The source of the active document. It is null until a view or an editor opened that document.</summary>
    public SourceBuffer? ActiveBuffer => FindBuffer( Workspace.ActiveSide, Workspace.ActivePath );

    public bool CanEditSource( BookSide side, string path ) => side == BookSide.Revision && BookFor( side )?.CanEditSource( path ) == true;

    /// <summary>
    /// Detaches one book from the project. Its open documents, reading positions and buffers go with it, the comparison
    /// decisions no longer apply, and an Original's page calibration is reset; the file it was loaded from is not touched.
    /// </summary>
    public void RemoveBook( BookSide side )
    {
        if ( BookFor( side ) is null )
        {
            throw new BookOperationRefusedException( ProjectsErrors.NoBookToRemove );
        }

        if ( _buffers.Any( buffer => buffer.Side == side && buffer.Modified ) )
        {
            throw new BookOperationRefusedException( ProjectsErrors.ApplyOrDiscardDraftsBeforeReplacingABook );
        }

        ReplaceSide( side, null );

        var remaining = side == BookSide.Original ? BookSide.Revision : BookSide.Original;
        Workspace.Mode = side == BookSide.Original || Project.Before is null ? WorkMode.Edit : WorkMode.Compare;
        Workspace.ActiveSide = remaining;
        Workspace.ActivePath = BookFor( remaining )?.Documents is [ var first, .. ] ? first.Path : null;
        Touch( SessionChangeKind.BookReplaced, side );
    }

    /// <summary>Installs or removes one side's book after forgetting its views; an Original resets the page calibration, a revision its history.</summary>
    private void ReplaceSide( BookSide side, Book? book )
    {
        ForgetSide( side );
        Project.ReplaceBook( side, book );
        if ( side == BookSide.Original )
        {
            Project.ResetPageMapping();
            Project.Sections = Project.Sections.Update( section => section.Unplaced( BookSide.Original ) ) ?? Project.Sections;
        }
        else
        {
            _history.Clear();
            Project.Sections = Project.Sections.Update( section => section.Unplaced( BookSide.Revision ) ) ?? Project.Sections;
        }
    }

    /// <summary>Drops a side's saved document views, reading positions and buffers, and the decisions that compared it.</summary>
    private void ForgetSide( BookSide side )
    {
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

        Workspace.OpenDocuments.Remove( side );
        foreach ( var buffer in _buffers.Where( buffer => buffer.Side == side ) )
        {
            buffer.Changed -= OnBufferChanged;
        }

        _buffers.RemoveAll( b => b.Side == side );
        Project.ReplaceReviewed( [] );
    }

    public void SetBook( BookSide side, Book book )
    {
        if ( HasDrafts && !CanAttachWithoutReplacement( side ) )
        {
            throw new BookOperationRefusedException( ProjectsErrors.ApplyOrDiscardDraftsBeforeReplacingABook );
        }

        if ( side == BookSide.Revision && !book.IsEpub )
        {
            throw new InvalidDataException( ProjectsErrors.TheRevisionMustBeAnEPUB );
        }

        ReplaceSide( side, book );

        Workspace.Mode = side == BookSide.Original ? WorkMode.Compare : Project.Before is null ? WorkMode.Edit : Workspace.Mode;
        Workspace.ActiveSide = side;
        Workspace.ActivePath = book.Documents is [ var first, .. ] ? first.Path : null;
        Touch( SessionChangeKind.BookReplaced, side );
    }

    public SourceBuffer Open( BookSide side, string path )
    {
        var existing = FindBuffer( side, path );
        if ( existing is not null )
            return existing;
        var book = BookFor( side ) ?? throw new BookOperationRefusedException( ProjectsErrors.OpenABookFirst );
        if ( !book.Resources.TryGetValue( path, out var bytes ) )
        {
            throw new InvalidDataException( ErrorText.Format( BookModelErrors.ResourceNoLongerExists, path ) );
        }

        var document = book.FindDocument( path );
        var resource = book.GetResource( path );
        SourceBuffer buffer = new( side, path, document?.Serialize() ?? Book.Decode( bytes ), !CanEditSource( side, path ) )
        {
            Clock = _clock
        };
        buffer.Inspect( book.IsEpub && document is not null );
        if ( document is null && resource.IsText )
        {
            buffer.InspectResource( resource );
        }
        _buffers.Add( buffer );
        buffer.Changed += OnBufferChanged;
        return buffer;
    }

    private void OnBufferChanged( object? sender, EventArgs args )
    {
        if ( sender is not SourceBuffer buffer )
            return;
        Workspace.FollowEdit( buffer.Side, buffer.Path, buffer.Marked, buffer.Draft );
        buffer.Marked = buffer.Draft;
        if ( !_acceptingBuffers.Suppressed || buffer.Modified )
        {
            Touch( SessionChangeKind.DraftChanged, buffer.Side, buffer.Path );
        }
    }

    public bool ChangeComparisonOptions( CompareOptions options ) => TouchIf( Project.ChangeOptions( options ), SessionChangeKind.SettingsChanged );

    public void ChangeValidationProfile( ValidationProfile profile )
    {
        ArgumentNullException.ThrowIfNull( profile );
        Project.ReplaceProfile( profile );
        Touch( SessionChangeKind.SettingsChanged );
    }

    public void MarkReviewedFingerprint( string fingerprint, bool reviewed )
    {
        Project.SetReviewed( fingerprint, reviewed );
        Touch();
    }

    public void Touch() => Touch( SessionChangeKind.ProjectChanged );

    private void Touch( SessionChangeKind kind, BookSide? side = null, string? path = null )
    {
        ChangeVersion ++;
        Dirty = true;
        NotifyChange( kind, side, path );
    }

    private bool TouchIf( bool changed, SessionChangeKind kind = SessionChangeKind.ProjectChanged )
    {
        if ( changed )
        {
            Touch( kind );
        }

        return changed;
    }

    public void MarkSaved()
    {
        Dirty = false;
        NotifyChange( SessionChangeKind.Saved );
    }

    public bool MarkSaved( long expectedVersion )
    {
        if ( expectedVersion != ChangeVersion || HasDrafts )
            return false;
        MarkSaved();
        return true;
    }
}
