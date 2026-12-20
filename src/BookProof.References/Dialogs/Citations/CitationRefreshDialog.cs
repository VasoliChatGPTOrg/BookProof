using Avalonia.Automation;
using Avalonia.Controls;

namespace Vipl.BookProof.References;

/// <summary>
/// Previews a citation refresh (#394) before it is applied: each change with its location and its text before and after, what stays
/// as written and why, the citations the reading order leaves out and the processor's findings. Nothing changes until the dialog is
/// confirmed; confirming returns true, and Apply is offered only when the refresh changes something.
/// </summary>
public sealed class CitationRefreshDialog : DialogView
{
    public CitationRefreshDialog( string title, CitationRefreshPlan plan )
    {
        Title = title;
        Classes.Add( StudioClasses.CitationRefreshDialog );
        var documents = plan.Paths.Count();
        var summary = plan.Changes.IsEmpty ? ReferenceUiText.RefreshCitationsUpToDate : ReferenceUiText.Format( ReferenceUiText.RefreshCitationsSummary, plan.Changes.Length, documents );
        if ( plan.LeftOut > 0 )
        {
            summary += Environment.NewLine + ReferenceUiText.Format( ReferenceUiText.CitationsLeftOut, plan.LeftOut );
        }

        var changes = Forms.Register( "CitationRefreshChanges", new ListBox
        {
            Classes = { StudioClasses.CitationRefreshList },
            ItemsSource = plan.Changes.Select( ChangeItem ).ToArray()
        }, ReferenceUiText.RefreshCitationsChanges );
        var kept = plan.Kept.IsEmpty ? ReferenceUiText.RefreshCitationsNothingKept : string.Join( Environment.NewLine, plan.Kept.Select( entry => "• " + KeptText( entry ) ) );
        var apply = Forms.Register( "CitationRefreshApply", Forms.PrimaryButton( ReferenceUiText.RefreshCitationsApply, () => true ) );
        apply.IsEnabled = !plan.Changes.IsEmpty;

        var fields = FormFields( Forms.Register( "CitationRefreshSummary", WrappedText( summary ) ),
            SectionTitle( ReferenceUiText.RefreshCitationsChanges ),
            changes,
            SectionTitle( ReferenceUiText.RefreshCitationsKept ),
            Forms.Register( "CitationRefreshKept", WrappedText( kept ) ),
            Forms.Register( "CitationRefreshFindings", WrappedText( CitationStyleText.Findings( plan.Findings ) ) ) );
        Content = Forms.ScrollingForm( [ DialogTitle( Title ), WrappedText( ReferenceUiText.Format( ReferenceUiText.RefreshCitationsIntro, plan.Style, plan.Language ) ) ], apply, fields );
    }

    /// <summary>The text of a change as the list shows it and a screen reader reads it: its location, then the text before and after.</summary>
    public static string ChangeText( CitationRefreshChange change ) => string.Join( Environment.NewLine,
        Location( change ),
        ReferenceUiText.Format( ReferenceUiText.RefreshCitationsBefore, Shown( change.Before ) ),
        ReferenceUiText.Format( ReferenceUiText.RefreshCitationsAfter, Shown( change.After ) ) );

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
        CitationRefreshTarget.Citation => ReferenceUiText.Format( ReferenceUiText.RefreshCitationsCitationLocation, change.Position, change.Path, change.ElementId ),
        CitationRefreshTarget.BibliographyEntry => ReferenceUiText.Format( ReferenceUiText.RefreshCitationsEntryLocation, change.Position, change.Path, change.ElementId ),
        CitationRefreshTarget.NoteNumber => ReferenceUiText.Format( ReferenceUiText.RefreshCitationsNoteNumberLocation, change.Position, change.Path, change.ElementId ),
        CitationRefreshTarget.MovedIntoNote => ReferenceUiText.Format( ReferenceUiText.RefreshCitationsIntoNoteLocation, change.Position, change.Path, change.ElementId ),
        CitationRefreshTarget.MovedIntoText => ReferenceUiText.Format( ReferenceUiText.RefreshCitationsIntoTextLocation, change.Position, change.Path, change.ElementId ),
        CitationRefreshTarget.BibliographyHeading => ReferenceUiText.Format( ReferenceUiText.RefreshCitationsHeadingLocation, change.Path, change.ElementId ),
        _ => ReferenceUiText.Format( ReferenceUiText.RefreshCitationsLanguageLocation, change.Path, change.ElementId )
    };

    private static string Shown( string text ) => text.Length == 0 ? ReferenceUiText.RefreshCitationsNone : text;

    public static string KeptText( CitationRefreshKept kept ) => kept.Reason switch
    {
        CitationRefreshKeptReason.LinkedText => ReferenceUiText.Format( ReferenceUiText.RefreshCitationsKeptLinked, kept.Path, kept.ElementId, kept.Text, kept.Rendered ),
        CitationRefreshKeptReason.ManualEdit => ReferenceUiText.Format( ReferenceUiText.RefreshCitationsKeptEdited, kept.Path, kept.ElementId, kept.Text, kept.Rendered ),
        CitationRefreshKeptReason.InsideLinkedText => ReferenceUiText.Format( ReferenceUiText.RefreshCitationsKeptInsideLinked, kept.Path, kept.ElementId, kept.Text, kept.Rendered ),
        CitationRefreshKeptReason.RendersEmpty => ReferenceUiText.Format( ReferenceUiText.RefreshCitationsKeptEmpty, kept.Path, kept.ElementId ),
        CitationRefreshKeptReason.NoteEdited => ReferenceUiText.Format( ReferenceUiText.RefreshCitationsKeptNote, kept.Path, kept.ElementId, kept.Text, kept.Rendered ),
        CitationRefreshKeptReason.HeadingEdited => ReferenceUiText.Format( ReferenceUiText.RefreshCitationsKeptHeading, kept.Path, kept.ElementId, kept.Text, kept.Rendered ),
        _ => ReferenceUiText.Format( ReferenceUiText.RefreshCitationsKeptBibliography, kept.Path, kept.ElementId )
    };

    private static TextBlock SectionTitle( string text ) => new()
    {
        Text = text,
        Classes = { StudioClasses.DialogTitle }
    };
}
