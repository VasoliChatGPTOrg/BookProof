using CultureInfo = System.Globalization.CultureInfo;
using Avalonia.Automation;
using Vipl.BookProof.App.Review.Classification;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    /// <summary>The change type report the Change types command produces, captured instead of shown.</summary>
    private static ComparisonDetails? CaptureChangeTypes( StudioWindow studio )
    {
        ComparisonDetails? captured = null;
        studio.DialogAnswers.ComparisonDetails = report =>
        {
            captured = report;
            return Task.FromResult<InspectionSource?>( null );
        };
        Execute( studio, "change-types" );
        return captured;
    }

    private static Border[] ChangeCards( StudioWindow studio ) => Find<ListBox>( studio, "StudioChanges" ).GetVisualDescendants().OfType<Border>()
        .Where( border => border.Classes.Contains( "studio-change-card" ) )
        .ToArray();

    private void ChangeTypeChecks()
    {
        Test( "Change type reports use committed evidence without changing the correction queue drafts or saved state",
            () =>
        {
            var studio = ComparisonWorkspace();
            var original = studio.Session.Project.Before!;
            var revision = studio.Session.Project.After!;
            var originalBytes = Snapshot( original );
            var revisionBytes = Snapshot( revision );
            var dirty = studio.Session.Dirty;
            var count = Find<ListBox>( studio, "StudioChanges" ).ItemCount;
            var captured = CaptureChangeTypes( studio );
            Check( captured is { Observations.Length: > 0 }, "The comparison report did not reach the injected dialog service" );
            Check( captured!.Observations.Any( row => row.Aspect == ChangeAspect.Semantic ), "The semantic audit was absent from change types" );
            Check( Find<ListBox>( studio, "StudioChanges" ).ItemCount == count, "Style or semantic findings became editable text hunks" );
            Check( !studio.Session.HasDrafts && studio.Session.Dirty == dirty, "Read-only analysis changed draft or saved state" );
            Check( Preserved( original, originalBytes ) && Preserved( revision, revisionBytes ), "Type analysis wrote source bytes" );
            var cards = ChangeCards( studio );
            Check( cards.Length > 0, "The change type cards were not visible" );
            foreach ( var card in cards )
            {
                var label = card.GetVisualDescendants().OfType<TextBlock>().Single( text => text.Classes.Contains( "studio-change-type" ) );
                Check( AutomationProperties.GetName( card )!.Contains( label.Text! ), "The accessible card name hid its type" );
                Check( !string.IsNullOrWhiteSpace( AutomationProperties.GetHelpText( label ) ), "A type label did not explain its evidence" );
            }

            studio.CloseTestSession();
        } );

        Test( "A stale change type dialog cannot navigate over a newer draft",
            () =>
        {
            var studio = ComparisonWorkspace();
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            var code = studio.Views[ BookSide.Revision ].Editors[ buffer.Path ];
            var active = studio.State.ActiveSide;
            studio.DialogAnswers.ComparisonDetails = report =>
            {
                studio.Session.UpdateDraft( buffer, buffer.Draft + "<broken>" );
                return Task.FromResult( report.Observations.Select( row => row.Original ).OfType<InspectionSource>().FirstOrDefault() );
            };
            Execute( studio, "change-types" );
            Check( buffer.Draft.EndsWith( "<broken>", StringComparison.Ordinal ) && buffer.Error is not null, "A returned observation replaced the newer invalid draft" );
            Check( studio.State.ActiveSide == active && ReferenceEquals( studio.Views[ BookSide.Revision ].Editors[ buffer.Path ], code ), "Stale evidence changed the active editor" );
            studio.CloseTestSession();
        } );

        Test( "Evidence navigation refuses a pending source draft and opens a matching Original source read-only",
            () =>
        {
            var studio = ComparisonWorkspace();
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            studio.Session.UpdateDraft( buffer, buffer.Draft + "<broken>" );
            var draft = buffer.Draft;
            studio.DialogAnswers.ComparisonDetails = report => Task.FromResult( report.Observations.Select( row => row.Revision ).OfType<InspectionSource>().FirstOrDefault( source => source.Path == buffer.Path ) );
            Execute( studio, "change-types" );
            Check( buffer.Draft == draft && studio.GlobalStatus.Text == UiText.ThisFindingDescribesCommittedContentItsSourceHasA, "Committed evidence navigated into a newer draft" );
            InspectionSource? selected = null;
            studio.DialogAnswers.ComparisonDetails = report =>
            {
                selected = report.Observations.Select( row => row.Original ).OfType<InspectionSource>().First( source => source.Offset.HasValue );
                return Task.FromResult<InspectionSource?>( selected );
            };
            Execute( studio, "change-types" );
            Check( selected is not null && studio.State.ActiveSide == BookSide.Original, "The matching Original evidence source did not open" );
            var editor = studio.Views[ BookSide.Original ].Editors[ selected!.Path ];
            Check( editor.IsReadOnly && editor.SelectionStart == selected.Offset && editor.SelectionLength == selected.Length, "Evidence navigation lost its read-only range" );
            Check( buffer.Draft == draft, "Opening Original evidence changed the Revision draft" );
            studio.CloseTestSession();
        } );

        Test( "The native evidence dialog filters types localizes uncertainty and returns only the chosen immutable source",
            () =>
        {
            var culture = CultureInfo.CurrentUICulture;
            try
            {
                foreach ( var language in new[] { "en", "sr-Latn" } )
                {
                    CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( language );
                    var studio = OpenStudio();
                    const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head/><body><p>word</p></body></html>";
                    var original = new InspectionSource( BookSide.Original, "original.xhtml", source, source.IndexOf( "<p>", StringComparison.Ordinal ), 3 );
                    var revision = original with
                    {
                        Side = BookSide.Revision,
                        Path = "revision.xhtml"
                    };
                    var report = new ComparisonDetails( new(),
                        [
                            new( ChangeAspect.Punctuation, ChangeEvidence.PunctuationOnly, ". → !", original, revision ),
                            new( ChangeAspect.MissingWords, ChangeEvidence.OneSidedWords, " → word", original, revision, true ),
                            new( ChangeAspect.Style, ChangeEvidence.StyleDeclarations, "word", original, revision )
                    ] );
                    var dialog = Track( new ComparisonDetailsDialog( report )
                    {
                        Width = 880
                    } );
                    var result = dialog.ShowDialog<InspectionSource?>( studio );
                    var filter = Find<ComboBox>( dialog, "ChangeAspectFilter" );
                    var rows = Find<ListBox>( dialog, "ComparisonObservations" );
                    filter.SelectedItem = filter.Items.Cast<object>().Single( item => item.ToString() == UiText.ChangeAspectMissingWords );
                    Dispatcher.UIThread.RunJobs();
                    dialog.UpdateLayout();
                    Check( rows.ItemCount == 1 && rows.SelectedItem is ComparisonObservation { Suggested: true }, "The native filter hid uncertainty or included another type" );
                    Check( rows.GetVisualDescendants().OfType<TextBlock>().Any( label => label.Text?.Contains( UiText.ChangeTypeSuggestion ) == true ), "An automatic omission was presented as fact" );
                    foreach ( var theme in new[] { AppearancePreference.Light, AppearancePreference.Dark } )
                    {
                        StudioAppearance.Show( theme );
                        Dispatcher.UIThread.RunJobs();
                        dialog.UpdateLayout();
                        using var frame = dialog.CaptureRenderedFrame();
                        Check( frame is not null, "The themed evidence dialog did not render" );
                        Check( dialog.Width == 880, "The themed evidence dialog ignored its explicit size" );
                    }

                    filter.SelectedItem = filter.Items.Cast<object>().Single( item => item.ToString() == UiText.ChangeAspectStyle );
                    Dispatcher.UIThread.RunJobs();
                    Find<Button>( dialog, "ComparisonObservationRevision" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
                    Pump( result );
                    Check( ReferenceEquals( result.GetAwaiter().GetResult(), revision ), "The dialog returned the wrong evidence source" );
                    studio.CloseTestSession();
                }
            }
            finally
            {
                CultureInfo.CurrentUICulture = culture;
                StudioAppearance.Show( AppearancePreference.Light );
            }
        } );

        Test( "Change type analysis is unavailable until both comparison inputs are ready",
            () =>
        {
            var studio = OpenStudio();
            var called = false;
            studio.DialogAnswers.ComparisonDetails = _ =>
            {
                called = true;
                return Task.FromResult<InspectionSource?>( null );
            };
            Execute( studio, "change-types" );
            Check( !called && studio.GlobalStatus.Text == UiText.ChangeTypesUnavailable, "An unavailable comparison opened an evidence dialog" );
            Check( CommandMenuItems( studio, "change-types" ).All( item => !item.IsEnabled ), "The comparison menu offered unavailable analysis" );
            studio.CloseTestSession();
        } );
    }
}
