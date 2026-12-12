namespace Vipl.BookProof.Findings;

/// <summary>The existing service that reported a finding; the registry keeps one current result for each.</summary>
public enum FindingSource
{
    Validation, Proofing, Accessibility
}

/// <summary>How much of the book a finding concerns: the whole book, one resource, or an exact range in one resource.</summary>
public enum FindingScope
{
    Book, Resource, Range
}

/// <summary>What a person decided about one finding of a result: nothing yet, its correction was accepted, or it was ignored.</summary>
public enum FindingResolution
{
    Open, Accepted, Ignored
}

/// <summary>
/// The identity of one finding: the source that reported it, the run that produced it and its position in that run's result.
/// Two runs never share an identity, so a finding of an outdated result can never be mistaken for a current one.
/// </summary>
public readonly record struct FindingId( FindingSource Source, long Run, int Ordinal );

/// <summary>
/// Where a finding stands in the book: the side, the resource path and, for a range, its source offset and length. A finding
/// without a path concerns the whole book.
/// </summary>
public sealed record FindingAnchor( BookSide Side, string? Path = null, int? Offset = null, int Length = 0 )
{
    public FindingScope Scope => Path is null ? FindingScope.Book : Offset is null ? FindingScope.Resource : FindingScope.Range;
}

/// <summary>
/// One finding of a registry result. Each source keeps its own typed evidence in a derived record, so consumers read the
/// shared columns from here and the source's own detail without a parallel analysis model.
/// </summary>
public abstract record Finding( FindingId Id, FindingLevel Severity, FindingAnchor Anchor, string Message )
{
    public FindingSource Source => Id.Source;

    public FindingScope Scope => Anchor.Scope;

    public FindingResolution Resolution { get; init; } = FindingResolution.Open;

    /// <summary>The source's own category: a validation rule family, a proofing kind or an accessibility rule.</summary>
    public abstract Enum Category { get; }

    /// <summary>Whether the finding carries a correction that can be applied to the revision.</summary>
    public virtual bool Correctable => false;

    internal bool MatchesEvidence( Finding other ) => Resolution == other.Resolution ? this == other :
        this == other with
        {
            Resolution = Resolution
        };
}

/// <summary>A validation problem; its row keeps the rule, the detail and the exact source the Problems panel shows.</summary>
public sealed record ValidationFinding( FindingId Id, InspectionRow Row ) : Finding( Id, Row.Level, AnchorOf( Row.Source ), Row.DisplayValue )
{
    public override Enum Category => Row.Family;

    private static FindingAnchor AnchorOf( InspectionSource? source ) =>
        source is null ? new( BookSide.Revision ) : new( source.Side, source.Path, source.Offset, source.Length );
}

/// <summary>
/// A proofing finding in the revision. Proofing never blocks export, and every finding is a proposal for a person to review,
/// so each has the suggestion severity.
/// </summary>
public sealed record ProofingFinding( FindingId Id, ProofingDiagnostic Diagnostic )
    : Finding( Id, FindingLevel.Suggestion, new( BookSide.Revision, Diagnostic.Path, Diagnostic.Range.Offset, Diagnostic.Range.Length ), Diagnostic.Evidence )
{
    public override Enum Category => Diagnostic.Category;

    public override bool Correctable => Diagnostic.Suggestion is not null;
}

/// <summary>An accessibility audit finding at the exact start tag it concerns; the audit names what is missing and proposes no text.</summary>
public sealed record AccessibilityAuditFinding( FindingId Id, AccessibilityFinding Audit )
    : Finding( Id, Audit.Severity == AccessibilitySeverity.Error ? FindingLevel.Error : FindingLevel.Warning,
        new( BookSide.Revision, Audit.Path, Audit.Offset, Audit.Length ), Audit.Evidence )
{
    public override Enum Category => Audit.Rule;
}
