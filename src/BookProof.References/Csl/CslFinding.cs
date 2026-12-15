using System.Globalization;

namespace Vipl.BookProof.References;

public enum CslFindingKind
{
    /// <summary>The style uses an element the processor does not render; that element renders nothing.</summary>
    UnsupportedElement = 1,

    /// <summary>The style sets an attribute the processor does not apply; the element renders as if it were absent.</summary>
    UnsupportedAttribute,

    /// <summary>An attribute has a value the processor does not apply; the element renders with the default value.</summary>
    UnsupportedValue,

    /// <summary>No bundled or supplied locale matches the requested language, so a fallback locale supplies the terms.</summary>
    LocaleFallback,

    /// <summary>No locale in the fallback chain defines a term the style renders; the term renders nothing.</summary>
    MissingTerm,

    /// <summary>A citation cites an item that is not in the rendered data; the citation omits it.</summary>
    UnresolvedItem,

    /// <summary>An item renders an empty bibliography entry or citation because its metadata is missing.</summary>
    EmptyOutput,

    /// <summary>More findings occurred than <see cref="CslLimits.MaximumFindings"/>; the subject counts the omitted ones.</summary>
    FindingsOmitted
}

/// <summary>
/// One thing a style or its data asks for that the rendering does not show, with the element, attribute, term or item it concerns
/// and the style line where it applies (0 when the finding concerns data rather than a style line).
/// </summary>
public sealed record CslFinding( CslFindingKind Kind, string Subject, int Line = 0 )
{
    public string Message => Kind switch
    {
        CslFindingKind.UnsupportedElement => ReferenceUiText.Format( ReferenceUiText.CslFindingUnsupportedElement, Subject, Line ),
        CslFindingKind.UnsupportedAttribute => ReferenceUiText.Format( ReferenceUiText.CslFindingUnsupportedAttribute, Subject, Line ),
        CslFindingKind.UnsupportedValue => ReferenceUiText.Format( ReferenceUiText.CslFindingUnsupportedValue, Subject, Line ),
        CslFindingKind.LocaleFallback => ReferenceUiText.Format( ReferenceUiText.CslFindingLocaleFallback, Subject ),
        CslFindingKind.MissingTerm => ReferenceUiText.Format( ReferenceUiText.CslFindingMissingTerm, Subject ),
        CslFindingKind.UnresolvedItem => ReferenceUiText.Format( ReferenceUiText.CslFindingUnresolvedItem, Subject ),
        CslFindingKind.EmptyOutput => ReferenceUiText.Format( ReferenceUiText.CslFindingEmptyOutput, Subject ),
        _ => ReferenceUiText.Format( ReferenceUiText.CslFindingsOmitted, Subject )
    };
}

/// <summary>Collects findings once each, in the order they occur, up to <see cref="CslLimits.MaximumFindings"/>.</summary>
internal sealed class CslFindingLog
{
    private readonly List<CslFinding> _findings = [];
    private readonly HashSet<CslFinding> _seen = [];
    private int _omitted;

    internal void Add( CslFindingKind kind, string subject, int line = 0 )
    {
        var finding = new CslFinding( kind, subject, line );
        if ( !_seen.Add( finding ) )
            return;
        if ( _findings.Count < CslLimits.MaximumFindings )
        {
            _findings.Add( finding );
        }
        else
        {
            _omitted ++;
        }
    }

    internal void AddRange( IEnumerable<CslFinding> findings )
    {
        foreach ( var finding in findings )
        {
            Add( finding.Kind, finding.Subject, finding.Line );
        }
    }

    internal ImmutableArray<CslFinding> ToImmutable() => _omitted == 0
        ? [ .. _findings ]
        : [ .. _findings, new CslFinding( CslFindingKind.FindingsOmitted, _omitted.ToString( CultureInfo.InvariantCulture ) ) ];
}
