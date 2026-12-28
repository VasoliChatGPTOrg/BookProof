using System.Globalization;
using Avalonia.Automation;
using Avalonia.LogicalTree;
using Vipl.BookProof.Shell.Themes;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ShellChecks
{
    private ImmutableArray<WorkspaceDescriptor> FullWorkspaceLayouts()
    {
        using var runtime = ScriptedRuntime();
        return [ .. runtime.Workspaces.Choices.Select( choice => runtime.Workspaces.For( choice.Kind ) ) ];
    }

    // #647 and #429: every registered workspace title must fit its button in the header picker.
    // #647, #412 and #429: buttons can fit the picker while their horizontal labels
    // run past the button edge. Measure the actual localized text in each column.
    [ AvaloniaFact( DisplayName = "Workspace picker labels fit both columns in all interface languages" ) ]
    public void WorkspacePickerLabels()
    {
        var previous = CultureInfo.CurrentUICulture;
        var studio = OpenStudio( "edit" );
        try
        {
            CheckChoices( 1440 );
            // Match SingleViewHost.UpdateFormFactor before the window reads its touch dimensions.
            WorkspaceFormFactors.Apply( studio.Resources, WorkspaceFormFactor.Phone );
            studio.Classes.Add( StudioClasses.Touch );
            studio.ApplyFormFactor( WorkspaceFormFactor.Phone );
            Pump( studio.WhenIdleAsync() );
            CheckChoices( 480 );
            CheckChoices( 320 );
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
            studio.CloseTestSession();
        }
        return;

        void CheckChoices( int width )
        {
            ResizeStudio( studio, width );
            Assert.True( studio.Bounds.Width == width );
            // #647: compact header captions disappear, but the flyout titles must remain visible.
            var compact = width < StudioLayout.Number( "Title.CompactBelow" );
            var header = studio.GetVisualDescendants().OfType<Button>()
                .Where( button => button.Classes.Contains( StudioClasses.LayoutPicker ) || button.Classes.Contains( StudioClasses.CommandSearch ) )
                .ToArray();
            Assert.True( header.Length == 2 && header.All( button => button.GetVisualDescendants().OfType<TextBlock>().Single().IsVisible != compact ) );
            foreach ( var language in new[] { "en", "sr-Latn", "sr-Cyrl" } )
            {
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( language );
                using var picker = new WorkspacePickerProbe( studio );
                Assert.True( picker.Content.Bounds.Width > 0 && picker.Content.Bounds.Width <= width );
                var choices = picker.Choices.ToArray();
                Assert.True( choices.Length == Enum.GetValues<WorkspaceKind>().Length );
                Assert.Contains( choices, choice => AutomationProperties.GetName( choice ) == UiText.WorkspacePrintTitle );
                foreach ( var choice in choices )
                {
                    var label = choice.GetVisualDescendants().OfType<TextBlock>().Single( text => text.Text == AutomationProperties.GetName( choice ) );
                    var origin = Origin( label, choice );
                    var layout = label.TextLayout;
                    Assert.True( label.IsEffectivelyVisible && layout.Width > 0 && origin.X >= 0 && origin.X + layout.Width <= choice.Bounds.Width &&
                        origin.Y >= 0 && origin.Y + layout.Height <= choice.Bounds.Height,
                        $"Workspace label {label.Text} is hidden or exceeds its button at {width} DIP in {language}" );
                }
            }
        }
    }

    // #430 and #647: verify the assembled presets after transferring ownership from Core to twelve layouts.
    [ AvaloniaFact( DisplayName = "Every built-in workspace opens with a ribbon it shows and offers no ribbon twice" ) ]
    public void EveryBuiltInWorkspaceOpensWithRibbonItShows()
    {
        var all = FullWorkspaceLayouts();
        Assert.True( all.Select( descriptor => descriptor.Kind ).SequenceEqual( Enum.GetValues<WorkspaceKind>() ), "A workspace has no definition" );
        foreach ( var descriptor in all )
        {
            Assert.True( descriptor.Tabs.Contains( descriptor.First ) && descriptor.Tabs.Contains( StudioRibbonTab.View ), descriptor.Kind + " does not show its first ribbon or View" );
            Assert.True( !descriptor.Tabs.Intersect( descriptor.Optional ).Any() && descriptor.Tabs.Concat( descriptor.Optional ).Distinct().Count() == descriptor.Tabs.Length + descriptor.Optional.Length,
                descriptor.Kind + " offers a ribbon twice" );
            Assert.True( descriptor.Offers( StudioRibbonTab.Compare ) == ( descriptor.Mode == WorkMode.Compare ), descriptor.Kind + " offers Compare outside a comparison" );
            Assert.True( WorkspaceCatalog.Ribbon( descriptor, StudioRibbonTab.Compare ) == ( descriptor.Mode == WorkMode.Compare ? StudioRibbonTab.Compare : descriptor.First )
                   && WorkspaceCatalog.Ribbon( descriptor, null ) == descriptor.First );
        }
    }

    // Issue #467: a workspace states its panes by their IDs, because its module knows no module of a pane. A reduced edition leaves out the
    // pane of a module that it does not have. The full edition has all of them.
    [ AvaloniaFact( DisplayName = "Every pane that a workspace opens with is installed in the full edition" ) ]
    public void WorkspacePanesAreInstalled()
    {
        var stated = FullWorkspaceLayouts().SelectMany( descriptor => descriptor.Panes ).ToArray();
        var studio = OpenStudio( "edit" );
        Assert.NotEmpty( stated );
        Assert.Empty( stated.Except( studio.ToolDock!.PaneIds ) );
        studio.CloseTestSession();
    }

    // Issue #470 (shared contextual validation ribbon): the V17 reference shows one Validation ribbon in the Structure,
    // Review, Publishing, Accessibility and Automation workspaces and offers it in Print and Compare, so each context
    // reaches the same validation commands without the EPUB ribbon; Accessibility opens with it.
    [ AvaloniaFact( DisplayName = "The shared Validation ribbon is shown or offered in each checking workspace and Accessibility opens with it" ) ]
    public void SharedValidationRibbonIsShown()
    {
        var all = FullWorkspaceLayouts();
        WorkspaceKind[] shown = [ WorkspaceKind.Structure, WorkspaceKind.Review, WorkspaceKind.Publishing, WorkspaceKind.Accessibility, WorkspaceKind.Automation ];
        WorkspaceKind[] offered = [ WorkspaceKind.Print, WorkspaceKind.Compare ];
        foreach ( var descriptor in all )
        {
            Assert.True( descriptor.Tabs.Contains( StudioRibbonTab.Validation ) == shown.Contains( descriptor.Kind )
                   && descriptor.Optional.Contains( StudioRibbonTab.Validation ) == offered.Contains( descriptor.Kind ),
                descriptor.Kind + " shows or offers the Validation ribbon outside the V17 contexts" );
        }
        var accessibility = all.Single( item => item.Kind == WorkspaceKind.Accessibility );
        Assert.True( accessibility.First == StudioRibbonTab.Validation && WorkspaceCatalog.Ribbon( accessibility, null ) == StudioRibbonTab.Validation,
            "Accessibility does not open with the Validation ribbon" );
        // #709. Edit opens Format when the previous tab is unavailable, while an explicit Home remains valid.
        var edit = all.Single( item => item.Kind == WorkspaceKind.Edit );
        Assert.Equal( StudioRibbonTab.Format, WorkspaceCatalog.Ribbon( edit, StudioRibbonTab.Validation ) );
        Assert.Equal( StudioRibbonTab.Home, WorkspaceCatalog.Ribbon( edit, StudioRibbonTab.Home ) );
    }

    // #647, #646 and #471: palette, picker, execution and availability use the same stable workspace IDs.
    [ AvaloniaFact( DisplayName = "Workspace composition routes all twelve commands without loading any layouts" ) ]
    public void WorkspaceCompositionRoutesAllTwelveCommands()
    {
        var definitions = StudioWorkspaces.Definitions.ToArray();
        var router = new CommandRouter( () => null, () => definitions );
        WorkspaceKind? opened = null;
        WorkspaceKind? blocked = null;
        StudioWorkspaces.Register( router, kind =>
        {
            opened = kind;
            return Task.CompletedTask;
        }, kind => blocked == kind ? ShellText.WorkspaceNotIncluded : null );
        var kinds = Enum.GetValues<WorkspaceKind>();
        Assert.True( definitions.Length == kinds.Length );
        foreach ( var ( definition, kind ) in definitions.Zip( kinds ) )
        {
            Assert.True( definition.Id == "workspace-" + kind.ToString().ToLowerInvariant() && router.HasHandler( definition.Id ) );
            Assert.True( StudioCommandCatalog.Definitions.Single( item => item.Id == definition.Id ) == definition );
            blocked = kind;
            Assert.True( router.Unavailable( definition.Id ) == ShellText.WorkspaceNotIncluded );
            blocked = null;
            Pump( router.ExecuteAsync( definition.Id ) );
            Assert.True( opened == kind );
        }
    }

    // #647 and #470: a workspace contributes a layout. The shared audit command must keep working without that layout.
    [ AvaloniaFact( DisplayName = "Workspace composition can omit Accessibility without disabling the shared audit command" ) ]
    public void WorkspaceCompositionCanOmitAccessibility()
    {
        var runtime = StudioRuntime.Create( configure: services =>
        {
            Scripted( services );
            services.Remove( services.Single( item => item.ImplementationInstance is WorkspaceDescriptor { Kind: WorkspaceKind.Accessibility } ) );
        } );
        var studio = Track( new StudioWindow( runtime, "edit" ) );
        studio.Show();
        Pump( studio.LoadDemoLiveAsync() );
        Execute( studio, "workspace-review" );
        Assert.True( studio.State.ActiveWorkspace == WorkspaceKind.Review && studio.CommandUnavailable( "accessibility-audit" ) is null );
        Assert.True( studio.CommandUnavailable( "workspace-accessibility" ) == ShellText.WorkspaceNotIncluded );
        Execute( studio, "workspace-accessibility" );
        Assert.True( studio.State.ActiveWorkspace == WorkspaceKind.Review && runtime.Workspaces.Choices.All( item => item.Kind != WorkspaceKind.Accessibility ) );
        var saved = new WorkspaceState
        {
            Mode = WorkMode.Edit,
            Workspace = WorkspaceKind.Accessibility
        };
        Assert.True( runtime.Workspaces.Current( saved ).Kind == WorkspaceKind.Edit && saved.Workspace == WorkspaceKind.Accessibility );
    }

    // #647 and #412: composition order cannot change the picker, and ambiguous or unusable layouts must fail at startup.
    [ AvaloniaFact( DisplayName = "Workspace composition validates registrations and preserves picker order" ) ]
    public void WorkspaceCompositionValidatesRegistrations()
    {
        var all = FullWorkspaceLayouts();
        var layouts = new StudioWorkspaces( all.Reverse() );
        Assert.True( layouts.Choices.Select( item => item.Kind ).SequenceEqual( all.Select( layout => layout.Kind ) ) );
        var edit = all.Single( item => item.Kind == WorkspaceKind.Edit );
        Refuses( all.Add( edit ), WorkspaceKind.Edit );
        Refuses( all.Replace( edit, edit with
        {
            Mode = ( WorkMode ) 99
        } ), WorkspaceKind.Edit );
        Refuses( all.Remove( edit ), WorkspaceKind.Edit );
        Refuses( all.Replace( edit, edit with
        {
            First = StudioRibbonTab.Compare
        } ), WorkspaceKind.Edit );
        Refuses( all.Replace( edit, edit with
        {
            Optional = [ StudioRibbonTab.Home ]
        } ), WorkspaceKind.Edit );
        // #646 and #647. On fdbeb901 an unknown tab passed composition if it did not duplicate a known one.
        Refuses( all.Replace( edit, edit with
        {
            Optional = [ ( StudioRibbonTab ) 999 ]
        } ), WorkspaceKind.Edit );
        Refuses( all.Replace( edit, edit with
        {
            Tabs = edit.Tabs.Add( ( StudioRibbonTab ) 999 )
        } ), WorkspaceKind.Edit );
        return;

        void Refuses( ImmutableArray<WorkspaceDescriptor> descriptors, WorkspaceKind kind )
        {
            try
            {
                _ = new StudioWorkspaces( descriptors );
            }
            catch ( InvalidOperationException error ) when ( error.Message == UiText.Format( UiText.WorkspaceRegistrationInvalid, kind ) )
            {
                return;
            }
            Assert.True( false );
        }
    }

    [ AvaloniaFact( DisplayName = "Workspaces keep their own ribbon tab and arrangement over one session and never touch a draft" ) ]
    public void WorkspacesKeepOwnRibbonTab()
    {
        const string path = "book.xhtml";
        var studio = OpenRevisionSource( "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Workspaces</title></head><body><p>Plain paragraph</p></body></html>" );
        ResizeStudio( studio, 1440 );
        var revision = Snapshot( studio.Session.Project.After! );
        var code = PlaceCodeCaret( studio, BookSide.Revision, path, "Plain", 2 );
        code.Document.Insert( code.CaretOffset, "DRAFT" );
        Dispatcher.UIThread.RunJobs();
        var buffer = studio.Session.Buffers.Single( candidate => candidate.Modified );
        var draft = buffer.Draft;
        Assert.True( studio.State.ActiveWorkspace == WorkspaceKind.Edit && Tab( StudioRibbonTab.Home ).IsVisible && !Tab( StudioRibbonTab.Compare ).IsVisible,
            "A project with one book did not start in the Edit workspace" );

        Execute( studio, "workspace-review" );
        Assert.True( studio.State is { ActiveWorkspace: WorkspaceKind.Review, Mode: WorkMode.Edit, EditingArrangement: EditingArrangement.Proofreading }
            && Equals( ( studio.Ribbon.SelectedItem as TabItem )?.Tag, StudioRibbonTab.Proofing ),
            "Review did not open with its own arrangement and ribbon: " + studio.GlobalStatus.Text );
        Assert.True( studio.GlobalStatus.Text == UiText.Format( ShellText.WorkspaceOpened, UiText.WorkspaceReviewTitle ), "Review did not announce itself: " + studio.GlobalStatus.Text );
        Assert.True( Tab( StudioRibbonTab.View ).IsVisible && Tab( StudioRibbonTab.Home ).IsVisible && !Tab( StudioRibbonTab.Design ).IsVisible && !Tab( StudioRibbonTab.Compare ).IsVisible,
            "Review shows ribbons that are not its own" );
        Assert.True( Kept(), "Opening Review changed the draft or the book" );

        // #709. References is one of Review's optional ribbons: it opens on request and Review remembers it.
        studio.Ribbon.SelectedItem = Tab( StudioRibbonTab.References );
        Dispatcher.UIThread.RunJobs();
        Assert.True( Tab( StudioRibbonTab.References ).IsVisible, "An optional ribbon did not open on request" );
        Execute( studio, "workspace-styles" );
        Assert.True( studio.State is { ActiveWorkspace: WorkspaceKind.Styles, EditingArrangement: EditingArrangement.Editing }
            && Equals( ( studio.Ribbon.SelectedItem as TabItem )?.Tag, StudioRibbonTab.Styles ) && !Tab( StudioRibbonTab.Proofing ).IsVisible,
            "Styles did not open with its own ribbon" );
        Execute( studio, "workspace-review" );
        Assert.True( studio.State.EditingArrangement == EditingArrangement.Proofreading && Equals( ( studio.Ribbon.SelectedItem as TabItem )?.Tag, StudioRibbonTab.References ),
            "Review did not get its own ribbon tab and arrangement back" );
        Assert.True( Kept(), "Switching between workspaces changed the draft or the book" );

        Execute( studio, "workspace-review" );
        Assert.True( studio.GlobalStatus.Text == UiText.Format( UiText.WorkspaceAlreadyOpen, UiText.WorkspaceReviewTitle ) && Kept() );

        // The picker names the workspace, lists every built-in one and marks the open one.
        var picker = studio.GetVisualDescendants().OfType<Button>().Single( button => button.Classes.Contains( "studio-layout-picker" ) );
        Assert.True( picker.GetVisualDescendants().OfType<TextBlock>().Single().Text == UiText.WorkspaceReviewTitle, "The picker does not name the open workspace" );
        var panel = ( Flyout ) picker.Flyout!;
        panel.ShowAt( picker );
        Dispatcher.UIThread.RunJobs();
        var choices = ( ( Control ) panel.Content! ).GetLogicalDescendants().OfType<Button>().Where( row => row.Classes.Contains( "studio-workspace-choice" ) ).ToArray();
        Assert.True( choices.Length == Enum.GetValues<WorkspaceKind>().Length && choices.Single( row => row.Classes.Contains( "selected" ) ).Name == "StudioWorkspaceReview",
            "The picker does not list the built-in workspaces with the open one marked" );
        panel.Hide();

        ReopenProject( studio, "workspace-review.bookproof" );
        Assert.True( studio.State.ActiveWorkspace == WorkspaceKind.Review && studio.State.Surfaces.ContainsKey( WorkspaceKind.Styles ),
            "The open workspace or another workspace's state did not survive reopening the project" );
        return;
        TabItem Tab( StudioRibbonTab kind ) => RibbonTab( studio, kind );
        bool Kept() => buffer.Draft == draft && buffer is { Modified: true, CanUndo: true } && Preserved( studio.Session.Project.After!, revision );
    }

    [ AvaloniaFact( DisplayName = "Work mode commands and workspaces stay consistent and a workspace without its sources explains why" ) ]
    public void WorkModeCommandsAndWorkspacesStayConsistent()
    {
        var studio = OpenBooks( NavigationBook(), NavigationBook() );
        ResizeStudio( studio, 1440 );
        var ( original, revision ) = SnapshotBooks( studio );
        Execute( studio, "workspace-compare" );
        Assert.True( studio.State is { ActiveWorkspace: WorkspaceKind.Compare, Mode: WorkMode.Compare } && Tab( StudioRibbonTab.Compare ).IsVisible && !Tab( StudioRibbonTab.Insert ).IsVisible,
            "Compare did not open with its ribbons" );
        // #709. The comparison task precedes proofing in the V18 header.
        Assert.Equal<StudioRibbonTab>( [ StudioRibbonTab.Home, StudioRibbonTab.Compare, StudioRibbonTab.Proofing, StudioRibbonTab.Format, StudioRibbonTab.View ], ShownRibbonTabs( studio ) );
        Execute( studio, "workspace-structure" );
        Assert.True( studio.State is { ActiveWorkspace: WorkspaceKind.Structure, Mode: WorkMode.Edit } && !Tab( StudioRibbonTab.Compare ).IsVisible
            && Equals( ( studio.Ribbon.SelectedItem as TabItem )?.Tag, StudioRibbonTab.Structure ),
            "Structure did not open on the Structure ribbon" );

        // The older mode commands leave a workspace of the other mode for that mode's own workspace and return to it.
        Execute( studio, "mode-compare" );
        Assert.True( studio.State.ActiveWorkspace == WorkspaceKind.Compare && Tab( StudioRibbonTab.Compare ).IsVisible, "Start comparison did not open the Compare workspace" );
        Execute( studio, "mode-edit" );
        Assert.True( studio.State is { ActiveWorkspace: WorkspaceKind.Edit, Mode: WorkMode.Edit }, "Return to editor did not open an editing workspace" );
        Assert.True( BooksPreserved( studio, original, revision ), "Switching workspaces changed a book" );
        studio.CloseTestSession();

        var empty = OpenStudio();
        Assert.True( empty.CommandUnavailable( "workspace-review" ) == ControlsText.OpenARevisionEPUBFirst && empty.CommandUnavailable( "workspace-compare" ) is not null,
            "A workspace without a book does not explain why it is unavailable" );
        Execute( empty, "workspace-review" );
        Assert.True( empty.State.ActiveWorkspace != WorkspaceKind.Review, "A workspace opened without its sources" );
        empty.CloseTestSession();
        return;
        TabItem Tab( StudioRibbonTab kind ) => RibbonTab( studio, kind );
    }
}
