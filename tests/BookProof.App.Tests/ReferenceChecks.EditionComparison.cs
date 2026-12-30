using TextEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ReferenceChecks
{
    /// <summary>The A edition of the #609 fixture, open as the revision: A19, A20, A21 and the A-only A341.</summary>
    private const string FirstEditionSource = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>A</title></head><body>" +
        "<p id='a19'>Transcendental aesthetic as the first edition reads it.</p>" +
        "<p id='a20'>Space is not an empirical concept drawn from outer experiences.</p>" +
        "<p id='a21'>Space is a necessary representation a priori.</p>" +
        "<p id='a341'>Of the paralogisms of pure reason in the first edition only.</p></body></html>";

    /// <summary>The B edition, open as the read-only original: B33, B34, B35, the added B36 and the B-only B274.</summary>
    private const string SecondEditionSource = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>B</title></head><body>" +
        "<p id='b33'>Transcendental aesthetic as the second edition reads it.</p>" +
        "<p id='b34'>Space is no empirical concept, the second edition says.</p>" +
        "<p id='b35'>Space is a necessary representation, the second edition holds.</p>" +
        "<p id='b36'>An addition of the second edition on geometry.</p>" +
        "<p id='b274'>Refutation of idealism only in the second edition.</p></body></html>";

    private const string EditionBasis = "Concordance A/B";

    private const string ParallelBasis = "Kant on the ideas of the Republic";

    /// <summary>A scheme of another work than the Kant schemes, for a parallel between works (#686).</summary>
    private static readonly ReferenceScheme PlatoPages = new( "stephanus", 1, "Stephanus", "plato", [ new( "page", ReferenceLevelKind.Number ) ] );

    /// <summary>A on the revision, B on the original, A19/B33 and the split A21 into B35 and B36 confirmed.</summary>
    private static ReferenceSystemLibrary EditionLibrary()
    {
        return LocatorLibrary() with
        {
            Coordinates =
            [
                On( BookSide.Revision, LocatorKantA, "19", "a19", "Transcendental aesthetic" ),
                On( BookSide.Revision, LocatorKantA, "20", "a20", "Space is not" ),
                On( BookSide.Revision, LocatorKantA, "21", "a21", "Space is a" ),
                On( BookSide.Revision, LocatorKantA, "341", "a341", "Of the paralogisms" ),
                On( BookSide.Original, LocatorKantB, "33", "b33", "Transcendental aesthetic" ),
                On( BookSide.Original, LocatorKantB, "34", "b34", "Space is no" ),
                On( BookSide.Original, LocatorKantB, "35", "b35", "Space is a" ),
                On( BookSide.Original, LocatorKantB, "36", "b36", "An addition" ),
                On( BookSide.Original, LocatorKantB, "274", "b274", "Refutation" )
            ],
            Correspondences = [ Confirmed( "19", "33" ), Confirmed( "21", "35" ), Confirmed( "21", "36" ) ]
        };

        ReferenceCoordinate On( BookSide side, ReferenceScheme scheme, string label, string id, string text ) => Placed( scheme, label, id, text ) with
        {
            Side = side
        };

        ReferenceCorrespondence Confirmed( string from, string to ) => new( Guid.NewGuid(),
            new( LocatorKantA.Id, new( [ from ] ) ),
            new( LocatorKantB.Id, new( [ to ] ) ),
            new( ReferenceCertainty.Verified )
            {
                Evidence = EditionBasis
            } );
    }

    /// <summary>The B edition as the original and the A edition as the revision, both in Code, with the edition library.</summary>
    private StudioWindow OpenEditionComparison()
    {
        var original = Sample( "revision.epub" );
        Pump( original.ReplaceDocumentSourceAsync( "book.xhtml", SecondEditionSource ) );
        var revision = Sample( "revision.epub" );
        Pump( revision.ReplaceDocumentSourceAsync( "book.xhtml", FirstEditionSource ) );
        var studio = OpenComparison( original, revision );
        ShowEditionChapters( studio );
        studio.Session.ChangeReferences( studio.Session.Project.References, EditionLibrary() );
        return studio;
    }

    /// <summary>Opens the chapter of each edition in Code, the revision active.</summary>
    private static void ShowEditionChapters( StudioWindow studio )
    {
        foreach ( var side in new[] { BookSide.Original, BookSide.Revision } )
        {
            studio.ActivateBookSource( side, "book.xhtml" );
            Execute( studio, "view-code" );
        }
    }

    /// <summary>The workbench the command offers, captured from a dialog answer.</summary>
    private static EditionComparisonWorkbench OfferedComparison( StudioWindow studio, Func<EditionComparisonWorkbench, EditionComparisonChoice?>? answer = null ) =>
        OfferedWorkbench( studio, "compare-editions", ( dialogs, script ) => dialogs.EditionComparison = script, answer );

    private static ( TextEditor Original, TextEditor Revision ) SelectOriginalPassage( StudioWindow studio )
    {
        var original = studio.Views[ BookSide.Original ].Editors[ "book.xhtml" ];
        var revision = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        original.Select( SecondEditionSource.IndexOf( "Refutation", StringComparison.Ordinal ), 10 );
        return ( original, revision );
    }

    // #659, #609: a removed correspondence must not navigate either pane after a delayed comparison dialog returns.
    [ AvaloniaFact( DisplayName = "Edition comparison leaves both selections alone when the mapping changed while the dialog was open" ) ]
    public void StaleEditionComparison()
    {
        var studio = OpenEditionComparison();
        // The revision caret moves the original in locked mode. Finish that navigation before selecting the original independently.
        var revisionCode = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        revisionCode.Select( FirstEditionSource.IndexOf( "paralogisms", StringComparison.Ordinal ), 11 );
        SettleSynchronization( studio );
        var ( original, revision ) = SelectOriginalPassage( studio );
        CheckSelections( "before comparison" );

        OfferedComparison( studio,
            offered =>
        {
            var comparing = offered.CompareAsync( "A19", LocatorKantA.Id, offered.Available );
            Pump( comparing );
            var comparison = comparing.GetAwaiter().GetResult().Rows[ 0 ].Comparison;
            var choice = EditionComparisonWorkbench.Targets( comparison, offered.Library );
            Assert.True( choice?.Matches.Length == 2, "The comparison did not offer both panes" );
            offered.Remove( offered.Library.Correspondences[ 0 ] );
            return choice;
        } );

        Assert.True( studio.GlobalStatus.Text == ReferenceUiText.EditionComparisonContextChanged, "Studio accepted a superseded edition mapping" );
        CheckSelections( "after dialog return" );
        studio.CloseTestSession();
        return;

        void CheckSelections( string phase )
        {
            Assert.True( original.SelectedText == "Refutation" && revision.SelectedText == "paralogisms",
                $"Edition selections {phase} were '{original.SelectedText}' and '{revision.SelectedText}'" );
        }
    }

    // Issue #609 ("match textual ranges across editions/translations with equivalent canonical coordinates, preserve source identities
    // and independent pane state"; "one-to-many, missing ... explicitly"; "user-confirmed correspondences with provenance and Undo";
    // "two/three source changes, read-only original preservation and exact navigation"; "Native GUI evidence"): the native dialog lists
    // A19 through its confirmed B33 in the original, an A-only and a split passage, follows a change of the compared sources, confirms and
    // removes a correspondence as Undo steps with its basis, and the command shows a match in its own pane only, or each source's match in
    // its pane, with synchronization held back and the original's bytes untouched.
    [ AvaloniaFact( DisplayName = "Edition comparison matches A and B editions through confirmed correspondences, records them with Undo and shows each match in its own pane" ) ]
    public void EditionComparisonChecks()
    {
        var empty = OpenRevisionSource( FirstEditionSource );
        Assert.True( empty.SearchCommandsFor( UiText.EditionComparisonTitle ).Single( match => match.Id == "compare-editions" ).DisabledReason == ReferenceUiText.ReferenceLocatorsNoSchemes,
            "Edition comparison was offered without a reference scheme" );
        empty.CloseTestSession();

        var studio = OpenEditionComparison();
        var session = studio.Session;
        var bytes = session.Project.Before!.OriginalContent.ToArray();
        var history = session.HistoryCount;
        var confirmedByFixture = session.Project.References;
        var workbench = OfferedComparison( studio );
        Assert.True( workbench.Available.SequenceEqual( [ ReferenceWitnessKind.Revision, ReferenceWitnessKind.Original ] ), "The project's sources were not offered" );
        var dialog = ComparingKantA();

        // The approval captures of 2026-12-22 (#686) showed the choices of the sources without a gap between them.
        var choices = workbench.Available.Select( kind => Find<CheckBox>( dialog, "EditionComparisonSource" + kind ).Bounds ).ToArray();
        Assert.True( choices[ 0 ].Right < choices[ 1 ].Left, "The source choices touch each other: " + DescribeBounds( choices ) );

        var a19 = Compare( "A19" );
        Assert.True( a19.SequenceEqual( [ Own( "A19", ControlsText.Revision, Exact( "Transcendental aesthetic" ) ),
            Own( "A19", ControlsText.Original, ReferenceUiText.EditionComparisonMissing ),
            Row( "B33", "Kant B", Basis(), ControlsText.Revision, ReferenceUiText.EditionComparisonMissing ),
            Row( "B33", "Kant B", Basis(), ControlsText.Original, Exact( "Transcendental aesthetic" ) ) ] ) &&
            Text( "EditionComparisonSummary" ) == UiText.Format( ReferenceUiText.EditionComparisonSummary, 2, 0, 0, 0, 2, 0 ),
            "A19 was not matched through its confirmed correspondence: " + string.Join( " | ", a19 ) );
        var a21 = Compare( "A21" );
        Assert.True( a21.Length == 6 && Text( "EditionComparisonSummary" ).EndsWith( UiText.Format( ReferenceUiText.EditionComparisonOneToMany, "Kant B" ), StringComparison.Ordinal ),
            "The split passage was not reported one-to-many: " + Text( "EditionComparisonSummary" ) );
        var a341 = Own( "A341", ControlsText.Revision, Exact( "Of the paralogisms" ) );
        Assert.True( Compare( "A341" ).SequenceEqual( [ a341, Own( "A341", ControlsText.Original, ReferenceUiText.EditionComparisonMissing ) ] ),
            "An A-only passage was matched in the B edition" );

        // Two sources, then one: the revision's rows stay the same when the original is no longer compared.
        CompareOriginal( false );
        Assert.True( Rows().SequenceEqual( [ a341 ] ), "Removing the original from the comparison changed the revision's match" );
        CompareOriginal( true );

        // A20 has no correspondence until the reader confirms one with its basis; confirming and removing are single Undo steps.
        Compare( "A20" );
        Find<ComboBox>( dialog, "EditionComparisonTargetScheme" ).SelectedIndex = 1;
        Write( "EditionComparisonTarget", "B34" );
        Write( "EditionComparisonBasis", EditionBasis );
        Click( "EditionComparisonConfirm" );
        Assert.True( ConfirmedAs( "A20", "B34", 1, EditionBasis ) &&
            Rows().Contains( Row( "B34", "Kant B", Basis(), ControlsText.Original, Exact( "Space is no" ) ) ),
            "The confirmed correspondence was not recorded with its basis or not listed: " + Text( "EditionComparisonStatus" ) );
        var results = Find<ListBox>( dialog, "EditionComparisonResults" );
        results.SelectedItem = results.Items.OfType<EditionComparisonRow>().First( row => row.Equivalent.Correspondence is not null );
        Click( "EditionComparisonRemove" );
        Assert.True( session.HistoryCount == history + 2 && session.Project.References.Correspondences.Length == 3 && Rows().Length == 2,
            "Removing the correspondence was not one step" );

        // Issue #686 (from #609's open point "confirming a co-located label pair with one action"): a B label placed where A341 stands
        // in the revision is offered beside the comparison and confirmed by one button with the stated basis, as one Undo step; the
        // offer is gone once it is recorded. Both steps are undone here, so the checks below start from the state they always had.
        session.ChangeReferences( session.Project.References, session.Project.References with
        {
            Coordinates = session.Project.References.Coordinates.Add( Placed( LocatorKantB, "432", "a341", "Of the paralogisms" ) )
        } );
        Write( "EditionComparisonBasis", "" );
        Compare( "A341" );
        var colocated = Find<ComboBox>( dialog, "EditionComparisonColocated" );
        var confirmColocated = Find<Button>( dialog, "EditionComparisonConfirmColocated" );
        Assert.True( colocated.Items.Select( pair => pair!.ToString() ).SequenceEqual( [ UiText.Format( ReferenceUiText.EditionComparisonColocatedPair, "A341", "B432" ) ] ) &&
            colocated.SelectedIndex == 0 && confirmColocated.IsEnabled && session.Project.References.Correspondences.Length == 3,
            "The label standing where A341 stands was not offered, or was recorded without a confirmation" );
        Click( "EditionComparisonConfirmColocated" );
        Assert.True( ConfirmedAs( "A341", "B432", 4, ReferenceUiText.EditionComparisonColocatedBasis ) && colocated.ItemCount == 0 && !confirmColocated.IsEnabled,
            "The offered pair was not confirmed in one step with its basis: " + Text( "EditionComparisonStatus" ) );
        Execute( studio, "undo" );
        Execute( studio, "undo" );
        dialog.Close();
        Execute( studio, "undo" );
        Assert.True( session.Project.References.Correspondences.Length == 4, "Undo did not restore the removed correspondence" );
        Execute( studio, "undo" );
        Assert.True( session.Project.References == confirmedByFixture, "Undo did not remove the confirmed correspondence" );

        // Issue #686 ("cross-work correspondences where specified", runner decision of 2026-12-18: a parallel is its own relation,
        // recorded only on an explicit confirmation and listed apart): with a scheme of another work as the target, the confirm button
        // says that it records a parallel, the parallel is listed after the equivalents without becoming one of them, and the button
        // that removes the selected line names the parallel. The scheme, the parallel and its removal are undone afterwards.
        session.ChangeReferences( confirmedByFixture, confirmedByFixture with
        {
            Works = [ .. confirmedByFixture.Works, new( PlatoPages.Work, "Republic" ) ],
            Schemes = [ .. confirmedByFixture.Schemes, PlatoPages ]
        } );
        dialog = ComparingKantA();
        var equivalents = Compare( "A19" );
        var confirm = Find<Button>( dialog, "EditionComparisonConfirm" );
        var remove = Find<Button>( dialog, "EditionComparisonRemove" );
        Assert.True( Equals( confirm.Content, ReferenceUiText.EditionComparisonConfirm ) && Equals( remove.Content, ReferenceUiText.EditionComparisonRemove ),
            "The buttons named a parallel while a scheme of the same work was the target" );
        Find<ComboBox>( dialog, "EditionComparisonTargetScheme" ).SelectedIndex = 2;
        Write( "EditionComparisonTarget", "514" );
        Write( "EditionComparisonBasis", ParallelBasis );
        Assert.True( Equals( confirm.Content, ReferenceUiText.EditionComparisonConfirmParallel ), "The confirm button did not say that it records a parallel between works" );
        Click( "EditionComparisonConfirm" );
        var parallel = UiText.Format( ReferenceUiText.EditionComparisonParallelRow, UiText.Format( ReferenceUiText.EditionComparisonLocator, "514", PlatoPages.Name ), "A19", "Republic", ParallelBasis );
        Assert.True( Text( "EditionComparisonStatus" ) == UiText.Format( ReferenceUiText.EditionComparisonParallelStatus, "A19", "514" ) &&
            session.Project.References.Correspondences[ ^ 1 ] is { Relation: ReferenceRelation.Parallel, Provenance.Evidence: ParallelBasis } &&
            Rows().SequenceEqual( [ .. equivalents, parallel ] ),
            "The parallel was not recorded with its basis or not listed apart from the equivalents: " + Text( "EditionComparisonStatus" ) + " | " + string.Join( " | ", Rows() ) );
        var lines = Find<ListBox>( dialog, "EditionComparisonResults" );
        lines.SelectedIndex = lines.ItemCount - 1;
        Assert.True( Equals( remove.Content, ReferenceUiText.EditionComparisonRemoveParallel ) && remove.IsEnabled && !Find<Button>( dialog, "EditionComparisonShow" ).IsEnabled,
            "The selected parallel could not be removed, or was offered to be shown as a place" );
        Click( "EditionComparisonRemove" );
        Assert.True( Text( "EditionComparisonStatus" ) == UiText.Format( ReferenceUiText.EditionComparisonParallelRemovedStatus, "A19", "514" ) &&
            session.Project.References.Correspondences.Length == 3 && Rows().SequenceEqual( equivalents ),
            "Removing the parallel did not leave the equivalents as they were: " + Text( "EditionComparisonStatus" ) );
        dialog.Close();
        Execute( studio, "undo" );
        Execute( studio, "undo" );
        Execute( studio, "undo" );
        Assert.True( session.Project.References == confirmedByFixture, "Undo did not remove the parallel and the other work's scheme" );

        // Showing one match moves only its pane: the original keeps its selection and the synchronization stays as it was.
        ShowEditionChapters( studio );
        var ( original, revision ) = SelectOriginalPassage( studio );
        var ( sync, group ) = ( studio.State.SyncMode, studio.State.EffectiveSyncGroup );
        OfferedComparison( studio, offered => Choose( offered, "A341", row => row.Match.Witness.Kind == ReferenceWitnessKind.Revision ) );
        Assert.True( revision.SelectedText.StartsWith( "Of the paralogisms", StringComparison.Ordinal ) && original.SelectedText == "Refutation" &&
            studio.GlobalStatus.Text == UiText.Format( ReferenceUiText.EditionComparisonShown, "A341", ControlsText.Revision ),
            $"Showing a revision match moved the original: '{revision.SelectedText}' / '{original.SelectedText}' {studio.GlobalStatus.Text}" );

        // Showing in each source selects A19 in the revision and its confirmed B33 in the original, each in its own pane.
        OfferedComparison( studio,
            offered =>
        {
            var comparing = offered.CompareAsync( "A19", LocatorKantA.Id, offered.Available );
            Pump( comparing );
            return EditionComparisonWorkbench.Targets( comparing.GetAwaiter().GetResult().Rows[ 0 ].Comparison, offered.Library );
        } );
        Assert.True( revision.SelectedText.StartsWith( "Transcendental aesthetic as the first", StringComparison.Ordinal ) &&
            original.SelectedText.StartsWith( "Transcendental aesthetic as the second", StringComparison.Ordinal ) &&
            studio.GlobalStatus.Text == UiText.Format( ReferenceUiText.EditionComparisonShown, "A19", ControlsText.Revision + ", " + ControlsText.Original ) &&
            studio.State.SyncMode == sync && studio.State.EffectiveSyncGroup == group,
            $"A19 was not shown in each pane: '{revision.SelectedText}' / '{original.SelectedText}' {studio.GlobalStatus.Text}" );

        // The split passage chooses no place in the original.
        OfferedComparison( studio,
            offered =>
        {
            var comparing = offered.CompareAsync( "A21", LocatorKantA.Id, offered.Available );
            Pump( comparing );
            var targets = EditionComparisonWorkbench.Targets( comparing.GetAwaiter().GetResult().Rows[ 0 ].Comparison, offered.Library );
            Assert.True( targets?.Matches.Select( match => match.Witness.Kind ).SequenceEqual( [ ReferenceWitnessKind.Revision ] ), "A one-to-many match chose a place" );
            return null;
        } );
        Assert.True( session.Project.Before.OriginalContent.SequenceEqual( bytes ) && session.Project.Before.GetDocumentSource( "book.xhtml" ) == SecondEditionSource,
            "Comparing editions changed the original" );
        studio.CloseTestSession();
        return;

        // The dialog over the schemes the project has now, shown and comparing in Kant A.
        DialogViewWindow ComparingKantA()
        {
            var shown = new DialogViewWindow( new EditionComparisonDialog( UiText.EditionComparisonTitle, workbench ) );
            shown.Show( studio );
            shown.UpdateLayout();
            Find<ComboBox>( shown, "EditionComparisonScheme" ).SelectedIndex = 1;
            return shown;
        }

        string[] Compare( string text )
        {
            Write( "EditionComparisonLocator", text );
            Click( "EditionComparisonCompare" );
            return Rows();
        }

        void CompareOriginal( bool compared )
        {
            Find<CheckBox>( dialog, "EditionComparisonSourceOriginal" ).IsChecked = compared;
            Pump( () => ViewOf<EditionComparisonDialog>( dialog ).Comparing );
        }

        // Whether the status names the pair, the confirmation is that many steps after the start and the last correspondence is verified on the basis.
        bool ConfirmedAs( string from, string to, int steps, string basis ) =>
            Text( "EditionComparisonStatus" ) == UiText.Format( ReferenceUiText.EditionComparisonConfirmedStatus, from, to ) && session.HistoryCount == history + steps &&
            session.Project.References.Correspondences[ ^ 1 ].Provenance is { Certainty: ReferenceCertainty.Verified, Evidence: var evidence } && evidence == basis;

        string[] Rows() => [ .. Find<ListBox>( dialog, "EditionComparisonResults" ).Items.Select( row => row!.ToString()! ) ];

        string Text( string name ) => Find<TextBlock>( dialog, name ).Text ?? "";

        void Write( string name, string text ) => Find<TextBox>( dialog, name ).Text = text;

        // Every button this check presses starts a comparison, which the check waits for.
        void Click( string name )
        {
            Find<Button>( dialog, name ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Pump( () => ViewOf<EditionComparisonDialog>( dialog ).Comparing );
        }

        static string Row( string locator, string scheme, string basis, string source, string status ) =>
            UiText.Format( ReferenceUiText.EditionComparisonRow, UiText.Format( ReferenceUiText.EditionComparisonLocator, locator, scheme ), basis, source, status );

        static string Own( string locator, string source, string status ) => Row( locator, "Kant A", ReferenceUiText.EditionComparisonSameLabel, source, status );

        static string Basis() => UiText.Format( ReferenceUiText.EditionComparisonByCorrespondence, EditionBasis );

        static string Exact( string text ) => UiText.Format( ReferenceUiText.EditionComparisonExact, UiText.Format( ReferenceUiText.EditionComparisonAt, text, "book.xhtml" ) );

        static EditionComparisonChoice Choose( EditionComparisonWorkbench offered, string text, Func<EditionComparisonRow, bool> row )
        {
            var comparing = offered.CompareAsync( text, LocatorKantA.Id, offered.Available );
            Pump( comparing );
            var chosen = comparing.GetAwaiter().GetResult().Rows.First( row );
            return new( [ chosen.Match ], text );
        }
    }

    // Issue #609 (native GUI evidence; captures await a person's approval): the edition comparison dialog with A19 matched in the revision
    // and through its confirmed correspondence in the original, rendered in every application theme.
    internal void CaptureEditionComparison( GuiCaptureReport report )
    {
        var studio = OpenEditionComparison();
        var workbench = OfferedComparison( studio );
        CaptureDialogInEachTheme( studio,
            report,
            "edition-comparison",
            () =>
        {
            var dialog = new DialogViewWindow( new EditionComparisonDialog( UiText.EditionComparisonTitle, workbench ) );
            return ShowSearched( studio, dialog, "EditionComparisonLocator", "A21", "EditionComparisonCompare", () => ViewOf<EditionComparisonDialog>( dialog ).Comparing );
        } );
    }

    // #709, "No clipped controls or unreachable commands", and #521, "Avoid clipping, overlapping or inaccessible controls in long translations": in German the fields
    // beside the results were higher than the dialog, which cut the button that shows the chosen place in half and could not scroll to it.
    [ AvaloniaFact( DisplayName = "The dialog that compares editions shows every command or scrolls to it in a language with long texts" ) ]
    public void EditionComparisonReachesEveryCommand()
    {
        var studio = OpenEditionComparison();
        var workbench = OfferedComparison( studio );
        InEachLanguage( [ "en", "de" ],
            _ =>
        {
            var dialog = new DialogViewWindow( new EditionComparisonDialog( UiText.EditionComparisonTitle, workbench ) );
            ShowSearched( studio, dialog, "EditionComparisonLocator", "A21", "EditionComparisonCompare", () => ViewOf<EditionComparisonDialog>( dialog ).Comparing );
            dialog.UpdateLayout();
            Assert.Empty( GuiCaptureReport.Faults( dialog ) );
            var show = Find<Button>( dialog, "EditionComparisonShow" );
            show.BringIntoView();
            dialog.UpdateLayout();
            var fields = show.FindAncestorOfType<ScrollViewer>()!;
            Assert.InRange( show.TranslatePoint( new( 0, show.Bounds.Height ), fields )!.Value.Y, 0, fields.Bounds.Height );
            dialog.Close();
        } );
        studio.CloseTestSession();
    }

    // Shared by the source coordinate (#607), reference locator (#608) and edition comparison (#609) dialog captures: one owner for
    // opening a prepared dialog in each application theme, settling its layout and recording it, required by the duplicate-code gate
    // (scripts/check_clones.py).
    private static void CaptureDialogInEachTheme( StudioWindow studio, GuiCaptureReport report, string name, Func<Window> open )
    {
        foreach ( var ( theme, _ ) in ShowEachCaptureTheme( studio ) )
        {
            var dialog = open();
            Dispatcher.UIThread.RunJobs();
            dialog.UpdateLayout();
            report.Add( dialog, name + "-" + theme, "popup-or-dialog", theme );
            dialog.Close();
        }
    }

    // Shared by the reference locator (#608) and edition comparison (#609) captures, required by the duplicate-code gate once #609
    // repeated the #608 steps: shows the dialog, writes the searched text, presses the search button and waits for the search to finish.
    private static TDialog ShowSearched<TDialog>( StudioWindow studio, TDialog dialog, string field, string text, string button, Func<Task> searching )
        where TDialog : Window
    {
        dialog.Show( studio );
        Find<TextBox>( dialog, field ).Text = text;
        Find<Button>( dialog, button ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Pump( searching );
        return dialog;
    }
}
