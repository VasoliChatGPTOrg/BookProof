namespace Vipl.BookProof.App.Dialogs.Proofing;

internal sealed class ProofingRunDialog : StudioDialog
{
    private readonly ProgressBar _progress;

    internal ProofingRunDialog( string scope, int files )
    {
        Title = UiText.RibbonCheck;
        Classes.Add( "studio-ribbon-notice" );
        SizeToContent = SizeToContent.WidthAndHeight;
        _progress = Register( "ProofingProgress", new ProgressBar
        {
            Maximum = Math.Max( files, 1 )
        }, UiText.ProofingRunning );
        Content = new StackPanel
        {
            Classes = { "studio-dialog-form" },
            Children =
            {
                DialogTitle( Title ), StudioControls.WrappedText( scope ), _progress, CancelButton()
            }
        };
    }

    internal void Report( int completed ) => _progress.Value = completed;
}
