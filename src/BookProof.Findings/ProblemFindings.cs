namespace Vipl.BookProof.Findings;

/// <summary>The validation and accessibility results that can share a Problems table in one editing session.</summary>
public sealed class ProblemFindings( FindingsSnapshot? validation, FindingsSnapshot? accessibility )
{
    public FindingsSnapshot? Validation { get; } = validation is { Source: FindingSource.Validation } ? validation : null;

    public FindingsSnapshot? Accessibility { get; } = accessibility is { Source: FindingSource.Accessibility, Failure: null } &&
        ( validation is null || ReferenceEquals( validation.Input.Context, accessibility.Input.Context ) ) ? accessibility : null;

    /// <summary>Only an equivalent row from a check of the same session and committed books may inherit a selection.</summary>
    public bool CanKeepSelectionFrom( ProblemFindings previous ) =>
        previous.Validation is { CanAct: true } && Validation is { CanAct: true } &&
        ReferenceEquals( previous.Validation.Input.Context, Validation.Input.Context );

    /// <summary>Applies the scope and severity before the host searches localized text. Equal severities retain source order.</summary>
    public IEnumerable<Finding> Listed( FindingLevel? severity, ValidationRuleFamily? family, bool accessibilityOnly, Func<Finding, bool>? matches )
    {
        IEnumerable<Finding> problems = !accessibilityOnly && Validation is { Failure: null }
            ? Validation.Findings.OfType<ValidationFinding>().Where( finding => family is null || finding.Row.Family == family )
            : [];
        return problems
            .Concat( family is null ? Accessibility?.Findings ?? [] : [] )
            .Where( finding => severity is null || finding.Severity == severity )
            .Where( finding => matches is null || matches( finding ) )
            .OrderBy( finding => finding.Severity );
    }
}
