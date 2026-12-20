namespace Vipl.BookProof.Publishing;

/// <summary>Shows the publication dashboard with only the actions installed for its owner.</summary>
public interface IPublishingDialogs<in TOwner> : IDialogPresenter<TOwner>
{
    PublicationTargets TargetsFor( TOwner owner );

    Task<string?> PublicationReadinessAsync( TOwner owner, PublicationReadiness readiness )
    {
        var targets = TargetsFor( owner );
        return ShowAsync<string?>( owner, new PublicationReadinessDialog( readiness, targets.Settle, targets.Epub ) );
    }
}
