namespace Vipl.BookProof.PrintSetup;

/// <summary>Creates the PrintSetup views and requests their typed results from the current platform.</summary>
public interface IPrintSetupDialogs<in TOwner> : IDialogPresenter<TOwner>
{
    /// <summary>Shows the preflight of a print; true when its report should be saved.</summary>
    async Task<PrintPreflightChoice> PrintPreflightAsync( TOwner owner, PrintPreflightReport report ) =>
        await ShowAsync<PrintPreflightChoice?>( owner, new PrintPreflightDialog( report ) ) ?? new( PrintPreflightAction.Close );

    /// <summary>Shows what preparing a print changed (#427); null when it is closed without going on beside the pages.</summary>
    Task<PrintChangesChoice?> PrintChangesAsync( TOwner owner, PrintArtifacts print ) => ShowAsync<PrintChangesChoice?>( owner, new PrintChangesDialog( print ) );

    /// <summary>Shows the print dialog (#418); null when it is cancelled.</summary>
    Task<PrintJobChoice?> PrintJobAsync( TOwner owner, PrintJobRequest request ) => ShowAsync<PrintJobChoice?>( owner, new PrintJobDialog( request ) );

    /// <summary>Shows the paper catalog (#415); null when it is cancelled.</summary>
    Task<PaperChoice?> PaperCatalogAsync( TOwner owner, PaperCatalogRequest request ) => ShowAsync<PaperChoice?>( owner, new PaperCatalogDialog( request ) );
}
