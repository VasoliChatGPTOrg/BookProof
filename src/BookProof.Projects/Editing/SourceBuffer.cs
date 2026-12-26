using System.Xml;
using Vipl.BookProof.BookModel.Localization;
using Vipl.BookProof.Projects.Localization;

namespace Vipl.BookProof.Projects;

/// <summary>A source buffer lives independently of its open/closed editor controls.</summary>
public sealed partial class SourceBuffer( BookSide side, string path, string source, bool readOnly ) : INavigationSource, IValidationDraft
{
    public BookSide Side { get; } = side;
    public string Path { get; } = path;
    public bool ReadOnly { get; } = readOnly;
    public string Baseline { get; private set; } = source;
    public string Draft { get; private set; } = source;

    /// <summary>The draft in which the reader's marks were placed last.</summary>
    internal string Marked { get; set; } = source;

    public string ValidPreview { get; private set; } = source;
    public string? Error { get; private set; }

    bool IValidationDraft.HasSyntaxError => Error is not null;

    public SourceDiagnostic? Diagnostic { get; private set; }
    public int Revision { get; private set; }

    /// <summary>Exact offset mapping available only while a proven source transformation raises Changed.</summary>
    public SourceFileTransformation? CurrentTransformation { get; private set; }

    public bool Modified => !ReadOnly && Draft != Baseline;

    public ResourceSyntax? ResourceSyntax { get; private set; }

    public bool RequiresXhtml { get; private set; } = true;

    public event EventHandler? Changed;

    public void Update( string value, bool requireXhtml = true )
    {
        if ( ReadOnly )
        {
            throw new BookOperationRefusedException( ProjectsErrors.TheOriginalIsReadOnly );
        }

        if ( value == Draft )
            return;
        var before = Draft;
        var beforeXhtml = RequiresXhtml;
        var beforePreview = Error is null ? null : ValidPreview;
        Draft = value;
        Revision ++;
        RequiresXhtml = requireXhtml;
        ValidateCurrent();
        RecordDraftEdit( Clock.Next(), before, beforeXhtml, beforePreview );
        Changed?.Invoke( this, EventArgs.Empty );
    }

    internal void Inspect( bool requireXhtml )
    {
        RequiresXhtml = requireXhtml;
        ValidateCurrent();
    }

    internal void InspectResource( BookResource resource )
    {
        ResourceSyntax = ResourceSource.SyntaxFor( resource );
        RequiresXhtml = false;
        ValidateCurrent();
    }

    /// <summary>Validates a proposed draft against this resource's syntax without changing the session.</summary>
    public void RequireValidSource( string source )
    {
        if ( ResourceSyntax is { } syntax )
        {
            if ( ResourceSource.Diagnose( source, syntax ) is { } diagnostic )
            {
                throw new InvalidDataException( ErrorText.Format( BookModelErrors.LineColumn, diagnostic.Line, diagnostic.Column, diagnostic.Message ) );
            }
        }
        else if ( RequiresXhtml )
        {
            ValidateXhtml( source );
        }
    }

    private void ValidateCurrent()
    {
        try
        {
            if ( ResourceSyntax is { } syntax )
            {
                if ( ResourceSource.Diagnose( Draft, syntax ) is { } diagnostic )
                {
                    Error = ErrorText.Format( BookModelErrors.LineColumn, diagnostic.Line, diagnostic.Column, diagnostic.Message );
                    Diagnostic = diagnostic;
                    return;
                }
            }
            else if ( RequiresXhtml )
            {
                ValidateXhtml( Draft );
            }

            ValidPreview = Draft;
            Error = null;
            Diagnostic = null;
        }
        catch ( XmlException ex )
        {
            Error = ErrorText.Format( BookModelErrors.LineColumn, ex.LineNumber, ex.LinePosition, FailureReason.Of( ex ) );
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

    internal void Accept( string source, SourceFileTransformation? transformation = null )
    {
        var previous = Draft;
        ClearDraftHistory();
        Baseline = source;
        Draft = source;
        ValidPreview = source;
        ValidateCurrent();
        Revision ++;
        NotifySourceChanged( transformation is not null && transformation.Before == previous && transformation.After == source ? transformation : null );
    }

    private void NotifySourceChanged( SourceFileTransformation? transformation )
    {
        CurrentTransformation = transformation;
        try
        {
            Changed?.Invoke( this, EventArgs.Empty );
        }
        finally
        {
            CurrentTransformation = null;
        }
    }

    internal void CommitBaseline( string source, int stagedRevision, SourceFileTransformation? transformation = null )
    {
        if ( Revision == stagedRevision )
        {
            Accept( source, transformation );
            return;
        }
        Baseline = source;
        RebaseDraftHistory( source );
        Revision ++;
        Changed?.Invoke( this, EventArgs.Empty );
    }

    public static void ValidateXhtml( string source ) => SourceText.ValidateXhtml( source );
}
