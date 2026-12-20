using Vipl.BookProof.TestFixtures;
using Xunit;

namespace Vipl.BookProof.Projection.Tests;

public sealed partial class ProjectionSuite : DocumentFixtures
{
    private static TextProjection DefaultProjection( Book book ) =>
        TextProjection.Build( book, new CompareOptions(), cancellationToken: TestContext.Current.CancellationToken );

    private static Task<Book> LoadSourceSample( string name, CancellationToken token ) =>
        Book.LoadAsync( Path.Combine( AppContext.BaseDirectory, "Samples", name ), token );
}
