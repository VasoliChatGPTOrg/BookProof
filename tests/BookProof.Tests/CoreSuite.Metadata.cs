using Vipl.BookProof.Core.Localization;

namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private async Task MetadataEditing()
    {
        await Test( "Metadata editing writes changed title, author, language, identifier and existing values into the package, keeps unknown fields, refuses invalid values and undoes as one step",
            async () =>
            {
                var book = await Sample( "revision.epub" ).ConfigureAwait( false );
                var path = book.PackagePath!;
                var package = Book.Decode( book.Resources[ path ] )
                    .Replace( "<dc:language>en</dc:language>", "<dc:language>EN</dc:language>", StringComparison.Ordinal )
                    .Replace( "<meta property=\"dcterms:modified\">",
                        "<dc:publisher>Old House</dc:publisher><meta name=\"cover\" content=\"cover-image\"/><x:custom xmlns:x=\"urn:example\" x:keep=\"yes\">Unknown field</x:custom><meta property=\"dcterms:modified\">",
                        StringComparison.Ordinal );
                book.Resources[ path ] = [ .. Encoding.UTF8.GetBytes( package ) ];
                var session = new EditingSession( new ReviewProject
                {
                    After = book
                } );
                var form = PackageMetadata.Read( book );
                Check( form is { Title: "A small editorial test", Creator: "", Language: "EN", Identifier: "urn:bookproof:sample" }
                       && form.Others.Select( entry => entry.Name ).SequenceEqual( new[] { "dc:publisher", "meta cover", "x:custom", "meta dcterms:modified" } )
                       && form.Others.Single( entry => entry.Name == "meta cover" ).Value == "cover-image" && form.Others.All( entry => entry.Editable ),
                    "The metadata form did not list the main fields and every other element" );

                var profile = session.Project.Profile;
                session.ChangeValidationProfile( profile with
                {
                    AllowedMetadata = ValidationProfile.Set( profile.AllowedMetadata.Where( name => name != "creator" ) )
                } );

                Check( await MetadataEditRefusal( form with
                {
                    Creator = "Ana Autor"
                } ).ConfigureAwait( false ) == ErrorText.Format( ErrorText.TheActiveProfileDoesNotPermitMetadata, "creator" ), "An author the profile does not permit was added" );
                session.ChangeValidationProfile( profile );

                await session.EditMetadataAsync( form with
                {
                    Title = "A revised title",
                    Creator = "Ana Autor",
                    Others = [ .. form.Others.Select( entry => entry.Name == "dc:publisher" ? entry with
                    {
                        Value = "New House"
                    } : entry ) ]
                } ).ConfigureAwait( false );
                var revised = session.Project.After!;
                var written = Book.Decode( revised.Resources[ path ] );
                var reread = PackageMetadata.Read( revised );
                Check( reread is { Title: "A revised title", Creator: "Ana Autor", Language: "EN", Identifier: "urn:bookproof:sample" } && revised.Title == "A revised title"
                    && reread.Others.Single( entry => entry.Name == "dc:publisher" ).Value == "New House" && session.Dirty
                    && written.Contains( "<dc:creator>Ana Autor</dc:creator>", StringComparison.Ordinal ) && written.Contains( "x:keep=\"yes\">Unknown field</x:custom>", StringComparison.Ordinal )
                    && written.Contains( "content=\"cover-image\"", StringComparison.Ordinal ) && written.Contains( "2026-11-13T00:00:00Z", StringComparison.Ordinal )
                    && written.Contains( "unique-identifier=\"id\"", StringComparison.Ordinal ),
                    "The edit did not write the changed values while keeping every other field: " + written );

                foreach ( var ( change, message ) in new ( MetadataForm, string )[]
                         {
                             ( reread with
                             {
                                 Title = " "
                             }, ErrorText.EnterABookTitle ),
                             ( reread with
                             {
                                 Identifier = ""
                             }, ErrorText.EnterABookIdentifier ),
                             ( reread with
                             {
                                 Creator = ""
                             }, ErrorText.Format( ErrorText.MetadataValueCannotBeEmpty, "dc:creator" ) ),
                             ( reread with
                             {
                                 Others = [ .. reread.Others.Select( entry => entry.Name == "x:custom" ? entry with
                                 {
                                     Value = "Bad \u0001"
                                 } : entry ) ]
                             }, ErrorText.Format( ErrorText.MetadataValueHasCharactersXmlCannotHold, "x:custom" ) ),
                             ( reread with
                             {
                                 Others = [ reread.Others[ 0 ] with
                                 {
                                     Name = "dc:rights"
                                 } ]
                             }, ErrorText.TheMetadataChangedBeforeItWasApplied )
                         } )
                {
                    var refusal = await MetadataEditRefusal( change ).ConfigureAwait( false );
                    Check( refusal == message, $"Expected the refusal '{message}' but got '{refusal}'" );
                }

                Check( await MetadataEditRefusal( reread with
                {
                    Language = "not a language"
                } ).ConfigureAwait( false ) is not null, "An invalid language tag was accepted" );

                await session.EditMetadataAsync( reread with
                {
                    Language = "sr-latn"
                } ).ConfigureAwait( false );
                Check( PackageMetadata.Read( session.Project.After! ).Language == "sr-Latn", "The changed language was not written in its conventional form" );
                await session.UndoAsync().ConfigureAwait( false );
                await session.UndoAsync().ConfigureAwait( false );
                Check( Book.Decode( session.Project.After!.Resources[ path ] ) == package && session.Project.After!.Title == "A small editorial test", "Undo did not restore the package" );
                return;

                async Task<string?> MetadataEditRefusal( MetadataForm change )
                {
                    var version = session.ChangeVersion;
                    var committed = session.Project.After!.Resources[ path ];
                    try
                    {
                        await session.EditMetadataAsync( change ).ConfigureAwait( false );
                    }
                    catch ( Exception error ) when ( error is InvalidDataException or InvalidOperationException )
                    {
                        Check( session.ChangeVersion == version && session.Project.After!.Resources[ path ] == committed, "A refused metadata edit changed the package" );
                        return error.Message;
                    }

                    return null;
                }
            } ).ConfigureAwait( false );
    }
}
