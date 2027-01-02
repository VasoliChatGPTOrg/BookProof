using PackageEntry = ( string Id, string TitleKey, string Icon );

namespace Vipl.BookProof.EpubStructure;

/// <summary>The value of the package metadata at which the form opens.</summary>
public enum MetadataValue
{
    Title, Language, Identifier
}

public sealed record PackageActions( Func<MetadataValue, Task> Metadata, Func<Task> Cover, Func<Task> Manifest );

/// <summary>
/// Metadata, the cover and the manifest are written to the package document of an EPUB revision.
/// A pending draft of that document has to be applied or discarded first, so a dialog cannot overwrite it.
/// </summary>
public sealed class PackageCommands( Func<EditingSession> session, Func<string, string> text )
{
    private const string Metadata = "metadata";
    private const string Language = "metadata-language";
    private const string Identifier = "metadata-identifier";
    private const string Cover = "book-cover";
    internal const string Manifest = "edit-manifest";
    private const string Replace = "replace-resource";

    public static ImmutableArray<PackageEntry> Assets { get; } = [
        ( Cover, "RibbonBookCover", "image" ),
        ( Manifest, "RibbonManifest", "list" )
    ];

    public static ImmutableArray<PackageEntry> Resources { get; } = [ ( Replace, "ReplaceTheSelectedImageOrFont", "replace" ) ];

    public static ImmutableArray<PackageEntry> Description { get; } = [
        ( Metadata, "EditBookMetadata", "metadata" ),
        ( Language, "RibbonBookLanguage", "globe" ),
        ( Identifier, "RibbonIdentifiers", "document" )
    ];

    public void Register<T>( CommandRegistry<T> router, PackageActions actions ) where T : ICommandDeclaration
    {
        router.Register( Metadata, () => actions.Metadata( MetadataValue.Title ), Unavailable );
        router.Register( Language, () => actions.Metadata( MetadataValue.Language ), Unavailable );
        router.Register( Identifier, () => actions.Metadata( MetadataValue.Identifier ), Unavailable );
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
