using System.Xml;
using System.Xml.Linq;

namespace Vipl.BookProof.Core;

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

    /// <summary>Exact offset mapping available only while a proven source transformation raises Changed.</summary>
    public SourceFileTransformation? CurrentTransformation { get; private set; }

    public bool Modified => !ReadOnly && Draft != Baseline;

    private bool _requireXhtml = true;
    private ResourceSyntax? _resourceSyntax;

    internal ResourceSyntax? ResourceSyntax => _resourceSyntax;

    internal bool RequiresXhtml => _requireXhtml;

    public event EventHandler? Changed;

    public void Update( string value, bool requireXhtml = true )
    {
        if ( ReadOnly )
        {
            throw new BookOperationRefusedException( ErrorText.TheOriginalIsReadOnly );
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

    internal void InspectResource( BookResource resource )
    {
        _resourceSyntax = ResourceSource.SyntaxFor( resource );
        _requireXhtml = false;
        ValidateCurrent();
    }

    internal void RequireValidSource( string source )
    {
        if ( _resourceSyntax is { } syntax )
        {
            if ( ResourceSource.Diagnose( source, syntax ) is { } diagnostic )
            {
                throw new InvalidDataException( ErrorText.Format( ErrorText.LineColumn, diagnostic.Line, diagnostic.Column, diagnostic.Message ) );
            }
        }
        else if ( _requireXhtml )
        {
            ValidateXhtml( source );
        }
    }

    private void ValidateCurrent()
    {
        try
        {
            if ( _resourceSyntax is { } syntax )
            {
                if ( ResourceSource.Diagnose( Draft, syntax ) is { } diagnostic )
                {
                    Error = ErrorText.Format( ErrorText.LineColumn, diagnostic.Line, diagnostic.Column, diagnostic.Message );
                    Diagnostic = diagnostic;
                    return;
                }
            }
            else if ( _requireXhtml )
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
