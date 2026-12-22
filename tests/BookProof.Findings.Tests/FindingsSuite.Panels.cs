using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Vipl.BookProof.Core;
using Vipl.BookProof.Findings.Localization;
using Xunit;

namespace Vipl.BookProof.Findings.Tests;

// #667 and #581. The panel and the profile dialog need a UI thread, not the application's window, so their checks moved here from
// GuiSuite.ValidationAndFind, GuiSuite.FindingsRegistry and GuiSuite.ValidationProfile with the same assertions.
public sealed partial class FindingsSuite
{
    // Issue #164 (VALID-03, e9e62d57): the Problems panel lists errors, warnings and suggestions with their rule, location and source
    // navigation, and keeps its selection and severity filter without a Studio window. Issue #470: Step walks the listed problems in
    // order and wraps at either end. Issue #602 (the Review table consumes the registry's results): the panel lists the findings of a
    // registry snapshot.
    [ AvaloniaFact( DisplayName = "The Problems panel owns selection, filtering and stepping without a Studio window" ) ]
    public void ListsProblems()
    {
        InspectionRow error = new( "Issues", "Rule", "Error finding", "one.xhtml", "Error" )
        {
            Source = new( BookSide.Revision, "one.xhtml", "<p>checked</p>" )
        };
        InspectionRow warning = new( "Issues", "Rule", "Warning finding", "two.xhtml", "Warning" );
        EditingSession session = new();
        ProblemsView view = new();
        Show( new( version: 3, findings: [ warning, error ] ) );
        Assert.Equal( 2, view.List.ItemCount );
        Assert.Equal( error, view.List.Items[ 0 ] );
        view.List.SelectedItem = error;
        Assert.True( view.Open.IsEnabled );
        Show( new( version: 4, findings: [ error, warning ] ) );
        Assert.Same( error, view.List.SelectedItem );
        Assert.Null( view.Opened );
        Assert.Same( warning, view.Panel.Step( 1 ) );
        Assert.Same( error, view.Panel.Step( 1 ) );
        Assert.Same( warning, view.Panel.Step( - 1 ) );
        Assert.Same( error, view.Panel.Step( 1 ) );
        Assert.Same( error, view.List.SelectedItem );
        // Opening the source is left to the window.
        Assert.Null( view.Opened );
        Assert.Equal( 2, view.Listed );
        view.Open.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Assert.Same( error, view.Opened );
        view.Named<ComboBox>( "StudioProblemFilter" ).SelectedIndex = 2;
        Assert.Same( warning, Assert.Single( view.List.Items ) );
        Assert.False( view.Open.IsEnabled );
        Show( new( failure: "Profile failed" ) );
        Assert.Equal( 0, view.List.ItemCount );
        Assert.Equal( FindingsText.ValidationFailedSummary, view.Named<TextBlock>( "StudioProblemCounts" ).Text );
        Assert.False( view.Panel.HasListedProblems );
        Assert.Null( view.Panel.Step( 1 ) );
        Assert.Equal( 4, view.Listed );
        return;

        void Show( ValidationCheck check ) =>
            view.Panel.Show( FindingsSnapshot.ForValidation( new( FindingSource.Validation, FindingsInput.Of( session ), check.Version ), check ), check, true );
    }

    // Issue #602: equal validation rows have distinct IDs. Marking the table stale or filtering it must keep the selected occurrence.
    [ AvaloniaFact( DisplayName = "Problems keeps the exact duplicate occurrence across status and severity changes" ) ]
    public async Task KeepsDuplicateSelection()
    {
        var first = Duplicate();
        var second = Duplicate();
        var session = await RegistrySession();
        ProblemsView view = new();
        view.Publish( new(), session, first, second );
        view.List.SelectedIndex = 1;
        view.Panel.MarkStale( true );
        CheckSecond();
        view.Panel.Filter = FindingLevel.Error;
        CheckSecond();
        Assert.Same( first, view.Panel.Step( 1 ) );
        Assert.Same( second, view.Panel.Step( - 1 ) );
        view.Panel.Filter = FindingLevel.Warning;
        Assert.Equal( - 1, view.List.SelectedIndex );
        Assert.False( view.Panel.HasListedProblems );
        view.Panel.SelectError( second );
        CheckSecond();
        Assert.Null( view.Opened );
        return;

        static InspectionRow Duplicate() => new( InspectionRow.IssueCategory, "Rule", "Same evidence", "book.xhtml", InspectionRow.ErrorSeverity );

        void CheckSecond()
        {
            Assert.Equal( 1, view.List.SelectedIndex );
            Assert.Same( second, view.List.SelectedItem );
        }
    }

    // Issue #602: identical evidence can keep the current row only within the same editing session and book.
    [ AvaloniaFact( DisplayName = "Problems drops a matching validation selection when the session or book changes" ) ]
    public async Task DropsForeignSelection()
    {
        FindingsRegistry registry = new();
        ProblemsView view = new();
        var first = await RegistrySession();
        EditingSession second = new();
        second.SetBook( BookSide.Revision, first.Project.After! );

        Show( first );
        view.List.SelectedIndex = 0;
        Assert.True( view.Open.IsEnabled );
        Show( first );
        Assert.Same( view.List.Items[ 0 ], view.List.SelectedItem );
        Assert.True( view.Open.IsEnabled );
        Show( second );
        CheckDropped();
        view.List.SelectedIndex = 0;
        second.SetBook( BookSide.Revision, await LoadSourceSample( "revision.epub", TestContext.Current.CancellationToken ) );
        Show( second );
        CheckDropped();
        Assert.Equal( 4, view.Listed );
        Assert.Null( view.Opened );
        return;

        void Show( EditingSession session ) => view.Publish( registry,
            session,
            new InspectionRow( InspectionRow.IssueCategory, "Rule", "detail", "book.xhtml", InspectionRow.ErrorSeverity )
            {
                Source = new( BookSide.Revision, "book.xhtml", "<p>checked</p>" )
            } );

        void CheckDropped()
        {
            Assert.Null( view.List.SelectedItem );
            Assert.False( view.Open.IsEnabled );
        }
    }

    // Issue #50 (VALID-07, 121d9bd8a): the profile changes on purpose only. Its dialog lists what the profile allows, one name per line.
    [ AvaloniaFact( DisplayName = "The validation profile dialog lists every allowed set, refuses names with whitespace and yields an equal profile when unchanged" ) ]
    public void EditsValidationProfile()
    {
        ValidationProfile current = new();
        using ValidationProfileDialog view = new( current );
        Assert.Equal( current.ToJson(), view.Candidate()?.ToJson() );
        var elements = view.FindControl<TextBox>( "ProfileElements" )!;
        Assert.Equal( current.AllowedElements.Count, elements.Text!.Split( '\n' ).Length );
        Assert.Equal( 6, view.FindControl<TabControl>( "ProfileLists" )!.ItemCount );
        elements.Text += "\nnot allowed";
        Assert.Null( view.Candidate() );
        Assert.True( view.FindControl<TextBlock>( "ProfileError" )!.IsVisible, "A name with whitespace was accepted" );
        elements.Text = elements.Text.Replace( "\nnot allowed", "\nmark", StringComparison.Ordinal );
        view.FindControl<CheckBox>( "ProfileBlockExport" )!.IsChecked = false;
        view.FindControl<CheckBox>( "ProfileGeneratedStyles" )!.IsChecked = false;
        var changed = view.Candidate();
        Assert.True( changed is { BlockExportOnErrors: false, AllowGeneratedStyleClasses: false } && changed.AllowedElements.Contains( "mark" ) && changed.AllowedClasses.SetEquals( current.AllowedClasses ) );
    }

    /// <summary>The Problems panel on its own: the controls it names, the row it opened and how often it listed its findings.</summary>
    private sealed class ProblemsView
    {
        private readonly NameScope _names = new();

        internal ProblemsView() => Panel = new( _names, ( _, _ ) => new Border(), row => Opened = row, () => Listed ++ );

        internal ProblemsPanel Panel { get; }

        internal InspectionRow? Opened { get; private set; }

        internal int Listed { get; private set; }

        internal ListBox List => Named<ListBox>( "StudioProblems" );

        internal Button Open => Named<Button>( "StudioProblemOpenSource" );

        internal T Named<T>( string name ) where T : Control => ( T ) _names.Find( name )!;

        /// <summary>Publishes the rows as a new validation run of the session's revision and shows them.</summary>
        internal void Publish( FindingsRegistry registry, EditingSession session, params InspectionRow[] rows )
        {
            var run = registry.Begin( FindingSource.Validation, FindingsInput.Of( session ) );
            ValidationCheck check = new( version: session.ChangeVersion, findings: rows );
            var snapshot = FindingsSnapshot.ForValidation( run, check );
            Assert.True( registry.Publish( snapshot ) );
            Panel.Show( snapshot, check, true );
        }
    }
}
