namespace Vipl.BookProof.PrintSetup;

/// <summary>Creates the PrintSetup views and requests their typed results from the current platform.</summary>
public interface IPrintSetupDialogs<in TOwner> : IDialogPresenter<TOwner>
{
    /// <summary>Shows the preflight of a print; true when its report should be saved.</summary>
    async Task<PrintPreflightChoice> PrintPreflightAsync( TOwner owner, PrintPreflightReport report ) =>
        await ShowAsync<PrintPreflightChoice?>( owner, new PrintPreflightDialog( report ) ) ?? new( PrintPreflightAction.Close );
}
