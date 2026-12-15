namespace Vipl.BookProof.Proofing;

/// <summary>
/// The progress of a proofing run. Closing it before the run finishes dismisses the run: <see cref="Dismissed"/> is
/// cancelled then, and only then, so the run's own cancellation stays with the run.
/// </summary>
public sealed class ProofingRunDialog : DialogView
{
    private readonly ProgressBar _progress;
    private readonly CancellationTokenSource _dismissed = new();
    private bool _finished;

    public ProofingRunDialog( string scope, int files )
    {
        Title = ProofingText.RibbonCheck;
        Classes.Add( StudioClasses.RibbonNotice );
        SizeToContent = SizeToContent.WidthAndHeight;
        _progress = Forms.Register( "ProofingProgress", new ProgressBar
        {
            Maximum = Math.Max( files, 1 )
        }, ProofingText.ProofingRunning );
        Content = ChoiceForm( [ DialogTitle( Title ), WrappedText( scope ), _progress ], null, Forms.CancelButton() );
    }

    /// <summary>Cancelled when the person closes the dialog before the run finished.</summary>
    public CancellationToken Dismissed => _dismissed.Token;

    public void Report( int completed ) => _progress.Value = completed;

    /// <summary>Closes the dialog because the run ended; this dismisses nothing.</summary>
    public void Finish()
    {
        _finished = true;
        if ( IsEffectivelyVisible )
        {
            Close();
        }
    }

    /// <summary>
    /// Releases the dismissal source. The host disposes the view when its window has closed, so a close before the run
    /// finished signals the dismissal here, before the source is released.
    /// </summary>
    protected override void Dispose( bool disposing )
    {
        if ( !IsClosed )
        {
            if ( !_finished )
            {
                _dismissed.Cancel();
            }

            _dismissed.Dispose();
        }

        base.Dispose( disposing );
    }
}
