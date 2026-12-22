using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using Avalonia.LogicalTree;
using Avalonia.Media.Imaging;
using AvaloniaEdit.Editing;
using Vipl.BookProof.Ribbon.Rendering;
using TextEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ReviewChecks
{
    /// <summary>Shows a theme, lays a dialog out again and returns its rendered frame.</summary>
    private static WriteableBitmap? RenderInTheme( Window dialog, AppearancePreference theme )
    {
        StudioAppearance.Show( theme );
        Dispatcher.UIThread.RunJobs();
        dialog.UpdateLayout();
        return dialog.CaptureRenderedFrame();
    }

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

    private static Border[] ChangeCards( StudioWindow studio ) =>
    [
        .. Find<ListBox>( studio, "StudioChanges" ).GetVisualDescendants().OfType<Border>()
            .Where( border => border.Classes.Contains( "studio-change-card" ) )
    ];

    [ AvaloniaFact( DisplayName = "Change type reports use committed evidence without changing the correction queue drafts or saved state" ) ]
    public void ChangeTypeReportsUseCommittedEvidence()
    {
        var studio = ComparisonWorkspace();
        var ( original, revision, originalBytes, revisionBytes ) = SnapshotProjectBooks( studio );
        var dirty = studio.Session.Dirty;
        var count = Find<ListBox>( studio, "StudioChanges" ).ItemCount;
        var captured = CaptureChangeTypes( studio );
        Assert.True( captured is { Observations.Length: > 0 }, "The comparison report did not reach the injected dialog service" );
        Assert.True( captured!.Observations.Any( row => row.Aspect == ChangeAspect.Semantic ), "The semantic audit was absent from change types" );
        Assert.True( Find<ListBox>( studio, "StudioChanges" ).ItemCount == count, "Style or semantic findings became editable text hunks" );
        Assert.True( !studio.Session.HasDrafts && studio.Session.Dirty == dirty, "Read-only analysis changed draft or saved state" );
        Assert.True( Preserved( original, originalBytes ) && Preserved( revision, revisionBytes ), "Type analysis wrote source bytes" );
        var cards = ChangeCards( studio );
        Assert.True( cards.Length > 0, "The change type cards were not visible" );
        foreach ( var card in cards )
        {
            var label = card.GetVisualDescendants().OfType<TextBlock>().Single( text => text.Classes.Contains( "studio-change-type" ) );
            Assert.True( AutomationProperties.GetName( card )!.Contains( label.Text! ), "The accessible card name hid its type" );
            Assert.False( string.IsNullOrWhiteSpace( AutomationProperties.GetHelpText( label ) ), "A type label did not explain its evidence" );
        }
    }

    [ AvaloniaFact( DisplayName = "A stale change type dialog cannot navigate over a newer draft" ) ]
    public void StaleChangeTypeDialogCannotNavigateOverNewerDraft()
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
        Assert.True( buffer.Draft.EndsWith( "<broken>", StringComparison.Ordinal ) && buffer.Error is not null, "A returned observation replaced the newer invalid draft" );
        Assert.True( studio.State.ActiveSide == active && ReferenceEquals( studio.Views[ BookSide.Revision ].Editors[ buffer.Path ], code ), "Stale evidence changed the active editor" );
    }

    [ AvaloniaFact( DisplayName = "Evidence navigation refuses a pending source draft and opens a matching Original source read-only" ) ]
    public void EvidenceNavigationRefusesPendingSourceDraft()
    {
        var studio = ComparisonWorkspace();
        var buffer = AppendToDraft( studio, "book.xhtml", "<broken>" );
        var draft = buffer.Draft;
        studio.DialogAnswers.ComparisonDetails = report => Task.FromResult( report.Observations.Select( row => row.Revision ).OfType<InspectionSource>().FirstOrDefault( source => source.Path == buffer.Path ) );
        Execute( studio, "change-types" );
        Assert.True( buffer.Draft == draft && studio.GlobalStatus.Text == UiText.ThisFindingDescribesCommittedContentItsSourceHasA, "Committed evidence navigated into a newer draft" );
        InspectionSource? selected = null;
        studio.DialogAnswers.ComparisonDetails = report =>
        {
            selected = report.Observations.Select( row => row.Original ).OfType<InspectionSource>().First( source => source.Offset.HasValue );
            return Task.FromResult<InspectionSource?>( selected );
        };
        Execute( studio, "change-types" );
        Assert.True( selected is not null && studio.State.ActiveSide == BookSide.Original, "The matching Original evidence source did not open" );
        var editor = studio.Views[ BookSide.Original ].Editors[ selected!.Path ];
        Assert.True( editor.IsReadOnly && editor.SelectionStart == selected.Offset && editor.SelectionLength == selected.Length, "Evidence navigation lost its read-only range" );
        Assert.True( buffer.Draft == draft, "Opening Original evidence changed the Revision draft" );
    }

    [ AvaloniaFact( DisplayName = "The native evidence dialog filters types localizes uncertainty and returns only the chosen immutable source" ) ]
    public void EvidenceDialogLocalizesUncertainty()
    {
        InEnglishAndSerbian( () =>
        {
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
            var dialog = Track( new DialogViewWindow( new ComparisonDetailsDialog( report ) )
            {
                Width = 880
            } );
            var result = dialog.ShowDialog<InspectionSource?>( studio );
            var filter = Find<ComboBox>( dialog, "ChangeAspectFilter" );
            var rows = Find<ListBox>( dialog, "ComparisonObservations" );
            filter.SelectedItem = filter.Items.Cast<object>().Single( item => item.ToString() == ReviewText.ChangeAspectMissingWords );
            Dispatcher.UIThread.RunJobs();
            dialog.UpdateLayout();
            Assert.True( rows is { ItemCount: 1, SelectedItem: ComparisonObservation { Suggested: true } }, "The native filter hid uncertainty or included another type" );
            Assert.True( rows.GetVisualDescendants().OfType<TextBlock>().Any( label => label.Text?.Contains( ReviewText.ChangeTypeSuggestion ) == true ), "An automatic omission was presented as fact" );
            foreach ( var theme in LightAndDarkThemes )
            {
                using var frame = RenderInTheme( dialog, theme );
                Assert.True( frame is not null, "The themed evidence dialog did not render" );
                Assert.True( dialog.Width == 880, "The themed evidence dialog ignored its explicit size" );
            }

            filter.SelectedItem = filter.Items.Cast<object>().Single( item => item.ToString() == ReviewText.ChangeAspectStyle );
            Dispatcher.UIThread.RunJobs();
            Find<Button>( dialog, "ComparisonObservationRevision" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Pump( result );
            Assert.True( ReferenceEquals( result.GetAwaiter().GetResult(), revision ), "The dialog returned the wrong evidence source" );
            studio.CloseTestSession();
        } );
    }

    [ AvaloniaFact( DisplayName = "Change type analysis is unavailable until both comparison inputs are ready" ) ]
    public void ChangeTypeAnalysisNeedsBothInputs()
    {
        var studio = OpenStudio();
        var called = false;
        studio.DialogAnswers.ComparisonDetails = _ =>
        {
            called = true;
            return Task.FromResult<InspectionSource?>( null );
        };
        Execute( studio, "change-types" );
        Assert.True( !called && studio.GlobalStatus.Text == ReviewText.ChangeTypesUnavailable, "An unavailable comparison opened an evidence dialog" );
        Assert.True( CommandMenuItems( studio, "change-types" ).All( item => !item.IsEnabled ), "The comparison menu offered unavailable analysis" );
    }
}
