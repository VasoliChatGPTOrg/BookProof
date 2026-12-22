using Vipl.BookProof.Shell;

namespace Vipl.BookProof.App.Tests;

public sealed partial class PrintChecks
{
    // Issue #465 ("Publication dashboard, metadata/cover and export readiness"; "use the existing EPUB export, do not
    // build a separate engine"; "do not export an invalid state without warning"): the dashboard states what the
    // committed revision has and what its export needs, agrees with the export command about what blocks, and settles
    // a check or exports only through the existing commands, so it never changes the book by itself.
    [ AvaloniaFact( DisplayName = "The publication dashboard lists metadata, cover, contents, drafts and validation, agrees with the export about what blocks, and settles a check or exports through the existing commands" ) ]
    public void PublicationReadinessChecks()
    {
        var studio = OpenStudio( "edit" );
        PublicationReadiness? offered = null;
        string? answer = null;
        studio.DialogAnswers.PublicationReadiness = readiness =>
        {
            offered = readiness;
            return Task.FromResult( answer );
        };

        // Without a revision the one check is the blocking one, and the dashboard still opens to say so.
        Assert.True( studio.SearchCommandsFor( PublishingText.PublicationReadinessCommandTitle ).Any( match => match is { Id: "publication-readiness", DisabledReason: null } ), "The dashboard is not a searchable, available command" );
        Show();
        Assert.True( offered is { CanExport: false, Checks: [ { Finding: PublicationFinding.NotAnEpub } ] } && studio.CommandUnavailable( "export" ) is not null
            && studio.GlobalStatus.Text == UiText.Format( PublishingText.PublicationReadinessShown, UiText.Format( PublishingText.PublicationReadinessBlocked, 1 ) ),
            "The dashboard does not state that there is no EPUB revision: " + studio.GlobalStatus.Text );

        // The sample has a title, language and identifier but no author; the dashboard names that and nothing is changed.
        Pump( studio.LoadBookAsync( BookSide.Revision, Sample( "revision.epub" ) ) );
        var baseline = Snapshot( studio.Session.Project.After! );
        var version = studio.Session.ChangeVersion;
        var dirty = studio.Session.Dirty;
        Show();
        Assert.True( offered is { } first && first.CanExport == studio.CommandUnavailable( "export" ) is null
            && first[ PublicationCheckKind.Title ] is { Level: PublicationCheckLevel.Ready, Value: "A small editorial test" } && first[ PublicationCheckKind.Language ].Value == "en"
            && first[ PublicationCheckKind.Identifier ].Value == "urn:bookproof:sample" && first[ PublicationCheckKind.Creator ] is { Level: PublicationCheckLevel.Attention, Finding: PublicationFinding.Missing }
            && first[ PublicationCheckKind.Drafts ].Finding == PublicationFinding.NoDrafts,
            "The dashboard does not describe the sample: " + string.Join( ",", offered!.Checks.Select( check => $"{check.Kind}:{check.Level}:{check.Finding}" ) ) );
        Assert.True( studio.Session.ChangeVersion == version && Preserved( studio.Session.Project.After!, baseline ) && studio.Session.Dirty == dirty, "Showing the dashboard changed the book" );

        // Settling the missing author runs the existing Metadata command, with its own form and undoable edit.
        var missing = offered[ PublicationCheckKind.Creator ];
        Assert.True( PublicationCheckCommands.For( missing ) == "metadata" && PublicationCheckCommands.For( offered[ PublicationCheckKind.Cover ] ) == "book-cover"
            && PublicationCheckCommands.For( offered[ PublicationCheckKind.Contents ] ) == "toc" && PublicationCheckCommands.For( offered[ PublicationCheckKind.Validation ] ) == "validation"
            && PublicationCheckCommands.For( offered[ PublicationCheckKind.Format ] ) is null,
            "A check does not lead to its existing command" );
        studio.DialogAnswers.Metadata = current => Task.FromResult<MetadataForm?>( current with
        {
            Creator = "Ana Autor"
        } );
        var history = studio.Session.HistoryCount;
        Show( PublicationCheckCommands.For( missing ) );
        Assert.True( studio.GlobalStatus.Text == EpubStructureText.MetadataChanged && studio.Session.HistoryCount == history + 1
            && studio.ReadPublicationReadiness()[ PublicationCheckKind.Creator ] is { Level: PublicationCheckLevel.Ready, Value: "Ana Autor" },
            "The dashboard did not settle the author through the Metadata command: " + studio.GlobalStatus.Text );

        // A pending draft is attention and leads to Apply; an invalid draft blocks exactly as the export refuses.
        Execute( studio, "view-code" );
        var buffer = studio.Session.Buffers.First( candidate => candidate.Side == BookSide.Revision && studio.Session.Project.After!.FindDocument( candidate.Path ) is not null );
        var valid = buffer.Draft;
        studio.Session.UpdateDraft( buffer, valid.Replace( "</body>", "<p>Drafted for the dashboard.</p></body>", StringComparison.Ordinal ) );
        var pending = studio.ReadPublicationReadiness();
        Assert.True( pending is { CanExport: true } && pending[ PublicationCheckKind.Drafts ] is { Level: PublicationCheckLevel.Attention, Finding: PublicationFinding.PendingDrafts, Count: 1 }
            && PublicationCheckCommands.For( pending[ PublicationCheckKind.Drafts ] ) == FileCommandRules.Apply && pending[ PublicationCheckKind.Validation ].Finding == PublicationFinding.ValidationAwaitsDrafts
            && studio.CommandUnavailable( "export" ) is null,
            "A pending draft is not attention that leads to Apply" );
        studio.Session.UpdateDraft( buffer, "<invalid" );
        var invalid = studio.ReadPublicationReadiness();
        var broken = invalid[ PublicationCheckKind.Drafts ];
        Assert.True( invalid is { CanExport: false } && broken is { Level: PublicationCheckLevel.Blocking, Finding: PublicationFinding.InvalidDrafts, Count: 1 }
            && PublicationCheckCommands.For( broken ) == "drafts" && studio.CommandUnavailable( "export" ) is not null,
            "An invalid draft does not block the dashboard as it blocks the export" );

        // The native dialog shows the same checks: the first unsettled row is selected and Export follows the readiness.
        var dialog = new DialogViewWindow( new PublicationReadinessDialog( invalid, PublicationCheckCommands.For, PublicationCheckCommands.Export ) );
        dialog.Show( studio );
        dialog.UpdateLayout();
        var rows = Find<ListBox>( dialog, "PublicationReadinessChecks" );
        Assert.True( rows.ItemCount == invalid.Checks.Length && rows.SelectedItem?.ToString() == PublicationReadinessText.Row( broken ) && !Find<Button>( dialog, "PublicationReadinessExport" ).IsEnabled
            && Find<Button>( dialog, "PublicationReadinessSettle" ).IsEnabled && Find<TextBlock>( dialog, "PublicationReadinessSummary" ).Text == UiText.Format( PublishingText.PublicationReadinessBlocked, invalid.Blocking ),
            "The dialog does not show the blocked publication" );
        rows.SelectedIndex = 0;
        Assert.False( Find<Button>( dialog, "PublicationReadinessSettle" ).IsEnabled, "The revision row offers a command although nothing settles it" );
        SaveCapture( dialog, "publication-readiness-dialog.png" );
        dialog.Close();
        studio.Session.UpdateDraft( buffer, valid );

        // Export from the dashboard is the existing EPUB export: it asks for the destination and writes the revision.
        var target = Path.Combine( TempDirectory, "published-from-dashboard.epub" );
        studio.Files.SavePath = ( _, _ ) => Task.FromResult<string?>( target );
        Assert.True( studio.ReadPublicationReadiness().CanExport && studio.CommandUnavailable( "export" ) is null, "The dashboard and the export disagree before exporting" );
        Show( FileCommandRules.Export );
        Assert.True( File.Exists( target ), "Export from the dashboard did not run the EPUB export: " + studio.GlobalStatus.Text );
        studio.CloseTestSession();
        return;

        void Show( string? command = null )
        {
            answer = command;
            Execute( studio, "publication-readiness" );
        }
    }
}
