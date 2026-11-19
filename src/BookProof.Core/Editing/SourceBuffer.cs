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
