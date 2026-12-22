namespace Vipl.BookProof.App.Tests;

/// <summary>
/// What a scripted dialog was asked. A check reads it after the command: a command reports an exception of its dialog as a failed
/// operation, so an assertion inside the answer would end the command without failing the check (#667).
/// </summary>
internal sealed class AskedDialog<TRequest>
{
    private readonly List<TRequest> _requests = [];

    /// <summary>The request of the one time the dialog was opened.</summary>
    public TRequest Request => Assert.Single( _requests );

    /// <summary>The dialog answer: keeps the request and closes with the result.</summary>
    public Task<TResult?> Answer<TResult>( TRequest request, TResult? result )
    {
        _requests.Add( request );
        return Task.FromResult( result );
    }
}
