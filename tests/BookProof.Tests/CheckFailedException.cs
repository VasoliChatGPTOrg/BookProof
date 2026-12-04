namespace Vipl.BookProof.Tests;

/// <summary>
/// A failed check of the Core suite: a condition that did not hold, a call that a scenario must not make, such as a
/// dialog opened over protected source, or an operation that completed although it had to be refused. Throwing this type
/// instead of <see cref="Exception"/> keeps such a failure apart from an exception that the code under test raises (#512).
/// The GUI suite declares its own, because a project of the solution never compiles another project's sources (#491).
/// </summary>
internal sealed class CheckFailedException( string message ) : Exception( message );
