namespace Vipl.BookProof.UI.Dialogs;

/// <summary>
/// A dialog that owns one operation for its whole lifetime. Release the operation before cancelling the view's
/// closing token so callbacks cannot publish a result from the previous request.
/// </summary>
public abstract class OperationDialogView<TOperation> : DialogView
    where TOperation : class, IDisposable, new()
{
    protected TOperation Operation { get; } = new();

    protected sealed override void Dispose( bool disposing )
    {
        try
        {
            if ( disposing && !IsClosed )
            {
                Operation.Dispose();
            }
        }
        finally
        {
            base.Dispose( disposing );
        }
    }
}
