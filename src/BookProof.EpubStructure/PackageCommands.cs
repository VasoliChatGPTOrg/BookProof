using PackageEntry = ( string Id, string TitleKey, string Icon );

namespace Vipl.BookProof.EpubStructure;

public sealed record PackageActions( Func<Task> Metadata, Func<Task> Cover, Func<Task> Manifest );

/// <summary>
/// Metadata, the cover and the manifest are written to the package document of an EPUB revision.
/// A pending draft of that document has to be applied or discarded first, so a dialog cannot overwrite it.
/// </summary>
public sealed class PackageCommands( Func<EditingSession> session, Func<string, string> text )
{
    private const string Metadata = "metadata";
    private const string Cover = "book-cover";
    internal const string Manifest = "edit-manifest";
    private const string Replace = "replace-resource";

    public static ImmutableArray<PackageEntry> Assets { get; } = [
        ( Cover, "RibbonBookCover", "image" ),
        ( Manifest, "RibbonManifest", "list" )
    ];

    public static ImmutableArray<PackageEntry> Resources { get; } = [ ( Replace, "ReplaceTheSelectedImageOrFont", "replace" ) ];

    public static ImmutableArray<PackageEntry> Description { get; } = [
        ( Metadata, "EditBookMetadata", "metadata" )
    ];

    public void Register<T>( CommandRegistry<T> router, PackageActions actions ) where T : ICommandDeclaration
    {
        router.Register( Metadata, actions.Metadata, Unavailable );
        router.Register( Cover, actions.Cover, Unavailable );
        router.Register( Manifest, actions.Manifest, Unavailable );
    }

    public static void RegisterResource<T>( CommandRegistry<T> router, Func<Task> replace, Func<string?> unavailable ) where T : ICommandDeclaration =>
        router.Register( Replace, replace, unavailable );

    public string? Unavailable()
    {
        var current = session();
        if ( current.Project.After is not { } revision || !PackageMetadata.CanEdit( revision ) )
            return text( "OpenAnEPUBRevisionToEditItsMetadata" );
        return current.FindBuffer( BookSide.Revision, revision.PackagePath ) is { Modified: true } ? text( "ApplyOrDiscardThePackageDraftFirst" ) : null;
    }
}
