namespace Vipl.BookProof.App.Dialogs.Proofing;

/// <summary>
/// The progress of a proofing run. Closing it before the run finishes dismisses the run: <see cref="Dismissed"/> is
/// cancelled then, and only then, so the run's own cancellation stays with the run.
/// </summary>
internal sealed class ProofingRunDialog : StudioDialog, IDisposable
{
    private readonly ProgressBar _progress;
    private readonly CancellationTokenSource _dismissed = new();
    private bool _finished;
    private bool _disposed;

    internal ProofingRunDialog( string scope, int files )
    {
        Title = UiText.RibbonCheck;
        Classes.Add( "studio-ribbon-notice" );
        SizeToContent = SizeToContent.WidthAndHeight;
        _progress = Register( "ProofingProgress", new ProgressBar
        {
            Maximum = Math.Max( files, 1 )
        }, UiText.ProofingRunning );
        Content = ChoiceForm( [ DialogTitle( Title ), StudioControls.WrappedText( scope ), _progress ], null, CancelButton() );
    }

    /// <summary>Cancelled when the person closes the dialog before the run finished.</summary>
    internal CancellationToken Dismissed => _dismissed.Token;

    internal void Report( int completed ) => _progress.Value = completed;

    /// <summary>Closes the dialog because the run ended; this dismisses nothing.</summary>
    internal void Finish()
    {
        _finished = true;
        if ( IsVisible )
        {
            Close();
        }
    }

    /// <summary>
    /// Releases the dismissal source. Closing the dialog disposes it (<see cref="StudioDialog"/>), so a close before the
    /// run finished signals the dismissal here, before the source is released.
    /// </summary>
    public void Dispose()
    {
        if ( _disposed )
            return;
        _disposed = true;
        if ( !_finished )
        {
            _dismissed.Cancel();
        }

        _dismissed.Dispose();
    }
}
