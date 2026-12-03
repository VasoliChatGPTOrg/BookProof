namespace Vipl.BookProof.Core;

/// <summary>An intentional, localized refusal of an editing request, distinct from an unexpected programming failure.</summary>
public sealed class BookOperationRefusedException( string message ) : InvalidOperationException( message )
{
}
