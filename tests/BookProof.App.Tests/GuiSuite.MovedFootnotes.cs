using System.Text;
using Avalonia.Automation;
using Vipl.BookProof.Review.Localization;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private const string MovedNote = "The editor's note explains the power of judgement in detail and at length.";

    /// <summary>An unmarked HTML Original that keeps a note in its running text and an EPUB Revision that makes it a footnote.</summary>
    private StudioWindow OpenMovedFootnoteBooks()
    {
        var original = Task.Run( () => Book.LoadBytesAsync( "unmarked.html", Encoding.UTF8.GetBytes(
            $"<html><head><title>Notes</title></head><body><p>Kant begins the critique.</p><p>1 {MovedNote}</p><p>He continues with taste.</p></body></html>" ) ) ).GetAwaiter().GetResult();
        var revision = Sample( "revision.epub" );
        Pump( revision.ReplaceDocumentSourceAsync( "book.xhtml",
            "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Notes</title></head><body>"
            + "<p>Kant begins<a id='r1' role='doc-noteref' href='#n1'>1</a> the critique.</p><p>He continues with taste.</p>"
            + $"<aside id='n1' role='doc-footnote'><p>{MovedNote}</p></aside></body></html>" ) );
        return OpenComparison( original, revision );
    }

    private void MovedFootnoteChecks()
    {
        Test( "A note that the Revision moved out of the running text is one footnote change reaching its note and reference",
            () =>
        {
            var studio = OpenMovedFootnoteBooks();
            var noteCard = ChangeCards( studio ).SingleOrDefault( card => card.GetVisualDescendants().OfType<TextBlock>().Any( text => text.Text?.Contains( "explains" ) == true ) );
            var type = noteCard?.GetVisualDescendants().OfType<TextBlock>().Single( text => text.Classes.Contains( "studio-change-type" ) );
            Check( type?.Text == ReviewText.ChangeAspectFootnote && AutomationProperties.GetHelpText( type ) == ReviewText.ChangeEvidenceFootnoteMovedOutOfText,
                $"The running-text note was not listed as a moved footnote: {type?.Text}" );

            var captured = CaptureChangeTypes( studio );
            var moved = captured?.Observations.Where( row => row.Evidence == ChangeEvidence.FootnoteMovedOutOfText ).ToArray() ?? [];
            Check( moved.Length == 2 && moved.All( row => row.Aspect == ChangeAspect.Footnote )
                && moved.Count( row => row is { Original.Path: "unmarked.html", Revision.Path: "book.xhtml", RevisionReference.Path: "book.xhtml" } ) == 1
                && captured!.Observations.All( row => !row.Excerpt.Contains( "explains" ) || row.Aspect == ChangeAspect.Footnote ),
                "The moved note was not one footnote observation reaching the running text, the note and its reference, beside its running-text change" );

            var dialog = TrackView( new ComparisonDetailsDialog( captured! ) );
            var result = dialog.ShowDialog<InspectionSource?>( studio );
            var filter = Find<ComboBox>( dialog, "ChangeAspectFilter" );
            filter.SelectedItem = filter.Items.Cast<object>().Single( item => item.ToString() == ReviewText.ChangeAspectFootnote );
            Dispatcher.UIThread.RunJobs();
            var rows = Find<ListBox>( dialog, "ComparisonObservations" );
            rows.SelectedItem = rows.Items.OfType<ComparisonObservation>().Single( row => row.RevisionReference is not null );
            Dispatcher.UIThread.RunJobs();
            var reference = Find<Button>( dialog, "ComparisonObservationRevisionReference" );
            Check( Find<Button>( dialog, "ComparisonObservationOriginalReference" ).IsVisible && reference is { IsVisible: true, IsEnabled: true },
                "The footnote evidence did not offer its reference" );
            reference.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Dispatcher.UIThread.RunJobs();
            Check( result is { IsCompleted: true, Result: { Path: "book.xhtml" } source } && source.Text[ source.Offset!.Value .. ].StartsWith( "<a id='r1'", StringComparison.Ordinal ),
                "The reference button did not return the Revision reference" );
        } );
    }
}
