using System.Text.Json.Serialization.Metadata;

namespace Vipl.BookProof.Projects.Tests;

// #621. Use generated metadata for the persisted workspace in trim and AOT checks.
public sealed partial class ProjectSuite
{
    /// <summary>The project's generated metadata for a saved workspace, which <see cref="ReviewProject"/> reads and writes.</summary>
    private static readonly JsonTypeInfo<WorkspaceState> WorkspaceJson = ReviewProject.JsonOptions.GetTypeInfo<WorkspaceState>();
}
