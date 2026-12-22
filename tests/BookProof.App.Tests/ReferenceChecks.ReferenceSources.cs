using Avalonia.Automation;
using Avalonia.LogicalTree;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ReferenceChecks
{
    // #433 (8ee06a55) and #647. The packaged selector must read each source's current visibility and
    // availability on every opening, without detaching a source or changing the comparison and synchronization.
    [ AvaloniaFact( DisplayName = "Compare puts each reference in or out of view on its own, always keeps one, and a hidden reference stays attached with the comparison, sync and books unchanged" ) ]
    public void ReferenceSourceVisibility()
    {
        var studio = OpenRomanBooks();
        AnchorRomanPdfPage( studio );
        ResizeStudio( studio, 1440 );
        var ( original, revision ) = SnapshotBooks( studio );
        var anchors = studio.Session.Project.PageMapping.Anchors.Count;
        var sync = ( studio.State.EffectiveSyncMode, studio.State.EffectiveSyncGroup );

        Assert.True( Columns() == 3 && studio.Views[ BookSide.Original ].Host is not null && studio.State.OriginalPaneShown, "Three-way does not start with three sources" );

        // The selector is one icon with an accessible name; its two choices are independent check boxes.
        var selector = studio.Ribbon.GetLogicalDescendants().OfType<Button>().First( button => button is { Name: "StudioReferenceSources", IsEffectivelyVisible: true } );
        Assert.True( AutomationProperties.GetName( selector ) == CompareWorkspaceText.VisibleReferenceSources && !selector.GetLogicalDescendants().OfType<TextBlock>().Any(),
            "The reference selector is not an icon with an accessible name" );

        CheckChoices( originalShown: true, pdfShown: true, enabled: true );
        Execute( studio, "reference-original" );
        CheckChoices( originalShown: false, pdfShown: true, enabled: true );
        Assert.True( Columns() == 2 && studio.Views[ BookSide.Original ].Host is null && studio.State is { OriginalPaneShown: false, ThreeWay: true, ActiveSide: BookSide.Revision }
            && studio.GlobalStatus.Text == CompareWorkspaceText.OriginalReferenceHiddenStatus,
            "The original did not leave the view alone: " + studio.GlobalStatus.Text );
        Assert.True( Attached(), "Hiding the original detached a source, changed a book or changed synchronization" );
        Assert.True( Reason( "reference-pdf" ) is null && Reason( "reference-original" ) is null, "A reference toggle became unavailable while both are attached" );

        // Changes still come from the hidden original, and moving through them does not need its pane.
        Execute( studio, "next", "previous" );
        Assert.True( Columns() == 2 && Attached(), "Change navigation brought the original back or changed a book" );

        ReopenProject( studio, "hidden-original.bookproof" );
        Assert.True( studio.State is { OriginalPaneShown: false, ThreeWay: true } && Columns() == 2 && studio.Session.Project.Before is not null, "A reopened project did not keep the original out of view and attached" );

        // Putting the scan out of view while it is the only visible reference shows the original again.
        Execute( studio, "reference-pdf" );
        Assert.True( Columns() == 2 && studio.State is { OriginalPaneShown: true, ThreeWay: false } && studio.Views[ BookSide.Original ].Host is not null
            && studio.GlobalStatus.Text == CompareWorkspaceText.PdfReferenceHiddenStatus && !studio.Session.Project.PdfContent.IsDefault,
            "The scan did not leave the view alone: " + studio.GlobalStatus.Text );
        Execute( studio, "reference-pdf" );
        Assert.True( Columns() == 3 && studio.State.ThreeWay && studio.Session.Project.PageMapping.Anchors.Count == anchors, "The scan did not return with its alignment" );

        // Two-way and three-way name whole comparisons and show the original again.
        Execute( studio, "reference-original", "three-way" );
        Assert.True( Columns() == 3 && studio.State.OriginalPaneShown, "Three-way did not show the original again" );

        // Without a scan the original is the only reference and stays in view.
        studio.Answers.RemoveSource = _ => Task.FromResult( ConfirmationChoice.Discard );
        Execute( studio, "remove-pdf-source" );
        CheckChoices( originalShown: true, pdfShown: false, enabled: false );
        Assert.True( Reason( "reference-original" ) == CompareWorkspaceText.KeepOneReferenceVisible && Reason( "reference-pdf" ) == CompareWorkspaceText.AttachPdfToShowIt, "The only reference can be hidden or a missing scan shown" );
        Execute( studio, "reference-original" );
        Assert.True( studio.State.OriginalPaneShown && studio.Views[ BookSide.Original ].Host is not null && studio.GlobalStatus.Text == CompareWorkspaceText.KeepOneReferenceVisible );
        Execute( studio, "mode-edit" );
        Assert.True( Reason( "reference-original" ) == CompareWorkspaceText.ReferenceSourcesNeedComparison, "A reference toggle is offered outside a comparison" );
        studio.CloseTestSession();
        return;

        void CheckChoices( bool originalShown, bool pdfShown, bool enabled )
        {
            var menu = ( MenuFlyout ) selector.Flyout!;
            menu.ShowAt( selector );
            Dispatcher.UIThread.RunJobs();
            var choices = menu.Items.OfType<MenuItem>().ToArray();
            Assert.True( choices is [ { Tag: "reference-original" }, { Tag: "reference-pdf" } ] );
            Assert.True( choices.All( item => item.ToggleType == MenuItemToggleType.CheckBox && item.IsEnabled == enabled ) );
            Assert.True( choices[ 0 ].IsChecked == originalShown && choices[ 1 ].IsChecked == pdfShown );
            menu.Hide();
            Dispatcher.UIThread.RunJobs();
        }

        int Columns() => studio.EditorHost.GetVisualDescendants().OfType<Border>().Count( border => border.Classes.Contains( "studio-source" ) );

        bool Attached() => studio.Session.Project.Before is not null && !studio.Session.Project.PdfContent.IsDefault && studio.Session.Project.PageMapping.Anchors.Count == anchors
                           && BooksPreserved( studio, original, revision ) && sync == ( studio.State.EffectiveSyncMode, studio.State.EffectiveSyncGroup );

        string? Reason( string id ) => studio.SearchCommandsFor( id ).Single( match => match.Id == id ).DisabledReason;
    }
}
