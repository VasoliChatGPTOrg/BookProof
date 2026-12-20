namespace Vipl.BookProof.Findings;

/// <summary>Creates the Findings views and requests their typed results from the current platform.</summary>
public interface IFindingsDialogs<in TOwner> : IDialogPresenter<TOwner>
{
    Task<AccessibilityAuditFinding?> AccessibilityFindingsAsync( TOwner owner, FindingsSnapshot audit ) =>
        ShowAsync<AccessibilityAuditFinding?>( owner, new AccessibilityFindingsDialog( audit ) );

    /// <summary>Edits the active validation profile; null leaves it unchanged.</summary>
    Task<ValidationProfile?> ValidationProfileAsync( TOwner owner, ValidationProfile current ) =>
        ShowAsync<ValidationProfile?>( owner, new ValidationProfileDialog( current ) );
}
