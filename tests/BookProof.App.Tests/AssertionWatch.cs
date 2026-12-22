using System.Runtime.ExceptionServices;
using Xunit.Sdk;

namespace Vipl.BookProof.App.Tests;

/// <summary>
/// Notes the first assertion that fails while it lives. A command reports an exception of its dialog, picker or writer as a failed
/// operation, so without this an answer that must not be asked for would only change the status text and the check would pass (#667).
/// </summary>
internal sealed class AssertionWatch : IDisposable
{
    private Exception? _failed;

    public AssertionWatch() => AppDomain.CurrentDomain.FirstChanceException += Note;

    public void Dispose() => AppDomain.CurrentDomain.FirstChanceException -= Note;

    /// <summary>Fails the check with the noted assertion as it was thrown.</summary>
    public void ThrowFailed()
    {
        if ( _failed is not null )
        {
            ExceptionDispatchInfo.Throw( _failed );
        }
    }

    private void Note( object? sender, FirstChanceExceptionEventArgs e )
    {
        if ( e.Exception is XunitException or CheckFailedException )
        {
            _failed ??= e.Exception;
        }
    }
}
