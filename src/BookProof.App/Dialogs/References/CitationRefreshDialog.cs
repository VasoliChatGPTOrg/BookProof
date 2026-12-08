using Avalonia.Automation;

namespace Vipl.BookProof.App.Dialogs.References;

/// <summary>
/// Previews a citation refresh (#394) before it is applied: each change with its location and its text before and after, what stays
/// as written and why, the citations the reading order leaves out and the processor's findings. Nothing changes until the dialog is
/// confirmed; confirming returns true, and Apply is offered only when the refresh changes something.
/// </summary>
internal sealed class CitationRefreshDialog : StudioDialog
{
    internal CitationRefreshDialog( CitationRefreshPlan plan )
    {
        Title = UiText.RefreshCitationsTitle;
        Classes.Add( StudioClasses.CitationRefreshDialog );
        var documents = plan.Paths.Count();
        var summary = plan.Changes.IsEmpty ? UiText.RefreshCitationsUpToDate : UiText.Format( UiText.RefreshCitationsSummary, plan.Changes.Length, documents );
        if ( plan.LeftOut > 0 )
        {
            summary += Environment.NewLine + UiText.Format( UiText.CitationsLeftOut, plan.LeftOut );
        }

        var changes = Register( "CitationRefreshChanges", new ListBox
        {
            Classes = { StudioClasses.CitationRefreshList },
            ItemsSource = plan.Changes.Select( ChangeItem ).ToArray()
        }, UiText.RefreshCitationsChanges );
        var kept = plan.Kept.IsEmpty ? UiText.RefreshCitationsNothingKept : string.Join( Environment.NewLine, plan.Kept.Select( entry => "• " + KeptText( entry ) ) );
        var apply = Register( "CitationRefreshApply", PrimaryButton( UiText.RefreshCitationsApply, () => true ) );
        apply.IsEnabled = !plan.Changes.IsEmpty;

        var fields = FormFields( Register( "CitationRefreshSummary", WrappedText( summary ) ),
            SectionTitle( UiText.RefreshCitationsChanges ),
            changes,
            SectionTitle( UiText.RefreshCitationsKept ),
            Register( "CitationRefreshKept", WrappedText( kept ) ),
            Register( "CitationRefreshFindings", WrappedText( CitationStyleDialog.FindingsText( plan.Findings ) ) ) );
        Content = ScrollingForm( [ DialogTitle( Title ), WrappedText( UiText.Format( UiText.RefreshCitationsIntro, plan.Style, plan.Language ) ) ], apply, fields );
    }

    /// <summary>The text of a change as the list shows it and a screen reader reads it: its location, then the text before and after.</summary>
    internal static string ChangeText( CitationRefreshChange change ) => string.Join( Environment.NewLine,
        Location( change ),
        UiText.Format( UiText.RefreshCitationsBefore, Shown( change.Before ) ),
        UiText.Format( UiText.RefreshCitationsAfter, Shown( change.After ) ) );

    private static ListBoxItem ChangeItem( CitationRefreshChange change )
    {
        var text = ChangeText( change );
        var item = new ListBoxItem
        {
            Content = WrappedText( text )
        };
        AutomationProperties.SetName( item, text );
        return item;
    }

    private static string Location( CitationRefreshChange change ) => change.Target switch
    {
        CitationRefreshTarget.Citation => UiText.Format( UiText.RefreshCitationsCitationLocation, change.Position, change.Path, change.ElementId ),
        CitationRefreshTarget.BibliographyEntry => UiText.Format( UiText.RefreshCitationsEntryLocation, change.Position, change.Path, change.ElementId ),
        CitationRefreshTarget.NoteNumber => UiText.Format( UiText.RefreshCitationsNoteNumberLocation, change.Position, change.Path, change.ElementId ),
        CitationRefreshTarget.MovedIntoNote => UiText.Format( UiText.RefreshCitationsIntoNoteLocation, change.Position, change.Path, change.ElementId ),
        CitationRefreshTarget.MovedIntoText => UiText.Format( UiText.RefreshCitationsIntoTextLocation, change.Position, change.Path, change.ElementId ),
        CitationRefreshTarget.BibliographyHeading => UiText.Format( UiText.RefreshCitationsHeadingLocation, change.Path, change.ElementId ),
        _ => UiText.Format( UiText.RefreshCitationsLanguageLocation, change.Path, change.ElementId )
    };

    private static string Shown( string text ) => text.Length == 0 ? UiText.RefreshCitationsNone : text;

    internal static string KeptText( CitationRefreshKept kept ) => kept.Reason switch
    {
        CitationRefreshKeptReason.LinkedText => UiText.Format( UiText.RefreshCitationsKeptLinked, kept.Path, kept.ElementId, kept.Text, kept.Rendered ),
        CitationRefreshKeptReason.ManualEdit => UiText.Format( UiText.RefreshCitationsKeptEdited, kept.Path, kept.ElementId, kept.Text, kept.Rendered ),
        CitationRefreshKeptReason.InsideLinkedText => UiText.Format( UiText.RefreshCitationsKeptInsideLinked, kept.Path, kept.ElementId, kept.Text, kept.Rendered ),
        CitationRefreshKeptReason.RendersEmpty => UiText.Format( UiText.RefreshCitationsKeptEmpty, kept.Path, kept.ElementId ),
        CitationRefreshKeptReason.NoteEdited => UiText.Format( UiText.RefreshCitationsKeptNote, kept.Path, kept.ElementId, kept.Text, kept.Rendered ),
        CitationRefreshKeptReason.HeadingEdited => UiText.Format( UiText.RefreshCitationsKeptHeading, kept.Path, kept.ElementId, kept.Text, kept.Rendered ),
        _ => UiText.Format( UiText.RefreshCitationsKeptBibliography, kept.Path, kept.ElementId )
    };

    private static TextBlock SectionTitle( string text ) => new()
    {
        Text = text,
        Classes = { StudioClasses.DialogTitle }
    };
}
