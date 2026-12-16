using System.Text;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private void MetadataChecks()
    {
        // Issue #45 (EPUB-09): metadata editing covers title, author, language, identifier and existing values without
        // deleting unknown fields; the edit is one undoable package change, and Cancel, refusals and the Original stay
        // unchanged.
        Test( "Metadata edits title, author, language, identifier and existing values as one undoable package edit, keeps unknown fields, and leaves Cancel, refusals and the Original unchanged",
            () =>
        {
            var studio = OpenStudio( "edit" );
            var original = Sample( "revision.epub" );
            var originalBytes = Snapshot( original );
            Pump( studio.LoadBookAsync( BookSide.Original, original ) );
            Check( studio.SearchCommandsFor( UiText.EditBookMetadata ).Single( match => match.Id == "metadata" ).DisabledReason == UiText.OpenAnEPUBRevisionToEditItsMetadata,
                "Metadata was offered without an EPUB revision" );

            var revision = Sample( "revision.epub" );
            var path = revision.PackagePath!;
            var package = Book.Decode( revision.Resources[ path ] ).Replace( "<meta property=\"dcterms:modified\">",
                "<dc:publisher>Old House</dc:publisher><x:custom xmlns:x=\"urn:example\">Unknown field</x:custom><meta property=\"dcterms:modified\">",
                StringComparison.Ordinal );
            revision.Resources[ path ] = [ .. Encoding.UTF8.GetBytes( package ) ];
            Pump( studio.LoadBookAsync( BookSide.Revision, revision ) );

            var version = studio.Session.ChangeVersion;
            MetadataForm? shown = null;
            studio.DialogAnswers.Metadata = current =>
            {
                shown = current;
                return Task.FromResult<MetadataForm?>( null );
            };
            Execute( studio, "metadata" );
            Check( shown is { Title: "A small editorial test", Creator: "", Language: "en", Identifier: "urn:bookproof:sample" } && shown.Others.Any( entry => entry is { Name: "x:custom", Value: "Unknown field" } )
                && studio.Session.ChangeVersion == version && Written() == package,
                "Cancel changed the metadata or the form was incomplete" );

            studio.DialogAnswers.Metadata = ScriptedDialogs.Unchanged;
            Execute( studio, "metadata" );
            Check( studio.GlobalStatus.Text == EpubStructureText.MetadataUnchanged && studio.Session.ChangeVersion == version, "An unchanged form was applied" );

            studio.DialogAnswers.Metadata = current => Task.FromResult<MetadataForm?>( current with
            {
                Title = "Revised title",
                Creator = "Ana Autor",
                Others = [ .. current.Others.Select( entry => entry.Name == "dc:publisher" ? entry with
                {
                    Value = "New House"
                } : entry ) ]
            } );
            Execute( studio, "metadata" );
            var written = Written();
            Check( studio.GlobalStatus.Text == EpubStructureText.MetadataChanged && studio.Session.Project.After!.Title == "Revised title" && studio.Session.Dirty
                && written.Contains( "<dc:creator>Ana Autor</dc:creator>", StringComparison.Ordinal ) && written.Contains( "<dc:publisher>New House</dc:publisher>", StringComparison.Ordinal )
                && written.Contains( "<x:custom xmlns:x=\"urn:example\">Unknown field</x:custom>", StringComparison.Ordinal ),
                "The metadata was not written into the package: " + studio.GlobalStatus.Text );

            studio.DialogAnswers.Metadata = current => Task.FromResult<MetadataForm?>( current with
            {
                Language = "not a language"
            } );
            Execute( studio, "metadata" );
            Check( studio.GlobalStatus.Text?.StartsWith( UiText.Format( EpubStructureText.MetadataCouldNotBeChanged, "" ), StringComparison.Ordinal ) == true && Written() == written,
                "An invalid language tag was written: " + studio.GlobalStatus.Text );

            var packageDraft = studio.Session.Open( BookSide.Revision, path );
            studio.Session.UpdateDraft( packageDraft, packageDraft.Draft + "<!-- pending -->" );
            studio.DialogAnswers.Metadata = _ => throw new CheckFailedException( "Metadata must not open over a pending package draft" );
            Execute( studio, "metadata" );
            Check( studio.GlobalStatus.Text == UiText.ApplyOrDiscardThePackageDraftFirst && Written() == written, "Metadata opened over a pending package draft" );
            packageDraft.Discard();

            Execute( studio, "undo" );
            Check( Written() == package && studio.Session.Project.After!.Title == "A small editorial test" && Preserved( studio.Session.Project.Before!, originalBytes ),
                "Undo did not restore the package, or the Original changed" );
            return;

            string Written() => Book.Decode( studio.Session.Project.After!.Resources[ path ] );
        } );

        Test( "The metadata dialog shows the main fields and every other element, edits single values and keeps the rest unchanged",
            () =>
        {
            var form = new MetadataForm( "Title", "", "en", "urn:id", [ new( 3, "dc:publisher", "House", true ), new( 4, "link", "", false ) ] );
            var view = new MetadataDialog( form );
            var dialog = TrackView( view );
            dialog.Show();
            Check( view.Candidate().SameValues( form ) && dialog.FindControl<TextBox>( "Metadata3" ) is { Text: "House" } && dialog.FindControl<TextBox>( "Metadata4" ) is null
                && dialog.FindControl<TextBox>( "MetadataLanguage" ) is { Text: "en" },
                "The dialog did not show the metadata as given" );
            dialog.FindControl<TextBox>( "MetadataCreator" )!.Text = "Ana Autor";
            dialog.FindControl<TextBox>( "Metadata3" )!.Text = "New House";
            var candidate = view.Candidate();
            Check( candidate.Creator == "Ana Autor" && candidate.Others[ 0 ].Value == "New House" && candidate.Others[ 1 ] == form.Others[ 1 ] && candidate.Title == "Title",
                "The dialog did not return the edited values" );
            dialog.Close();
        } );
    }
}
