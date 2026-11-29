internal sealed partial class GuiSuite
{
    /// <summary>The Revision's Design text runs drawn with the comparison's insertion colors.</summary>
    private static int DifferenceRuns( StudioWindow studio )
    {
        studio.TryFindResource( "Studio.Diff.InsertBackground", studio.ActualThemeVariant, out var inserted );
        return RevisionDesignRuns( studio )
            .Count( run => run.Background is not null && run.Background.ToString() == inserted?.ToString() );
    }

    private void OcrDifferenceChecks()
    {
        Test( "OCR difference marks switch off and on without changing the comparison, the selected change or the books",
            () =>
        {
            var studio = ComparisonWorkspace();
            Check( studio.SearchCommandsFor( "show-ocr-diffs" ).Single( match => match.Id == "show-ocr-diffs" ).DisabledReason == UiText.OcrDifferencesRequireDesign,
                "Code offered OCR difference marks it does not draw" );
            Execute( studio, "view-design" );
            var original = Snapshot( studio.Session.Project.Before! );
            var revision = Snapshot( studio.Session.Project.After! );
            var list = Find<ListBox>( studio, "StudioChanges" );
            var selected = list.SelectedItem;
            var changes = list.ItemCount;
            var marked = DifferenceRuns( studio );
            Check( marked > 0 && studio.State.ShowOcrDifferences, "The compared Design text had no difference marks" );

            Execute( studio, "show-ocr-diffs" );
            Check( !studio.State.ShowOcrDifferences && DifferenceRuns( studio ) == 0, "Turning OCR difference marks off left them drawn" );
            Check( ReferenceEquals( list.SelectedItem, selected ) && list.ItemCount == changes, "Hiding the marks changed the comparison or the selected change" );
            Execute( studio, "show-ocr-diffs" );
            Check( studio.State.ShowOcrDifferences && DifferenceRuns( studio ) == marked, "Turning OCR difference marks on did not restore them" );
            Check( Preserved( studio.Session.Project.Before!, original ) && Preserved( studio.Session.Project.After!, revision ) && !studio.Session.HasDrafts,
                "OCR difference marks changed a book" );

            Execute( studio, "mode-edit" );
            Check( studio.SearchCommandsFor( "show-ocr-diffs" ).Single( match => match.Id == "show-ocr-diffs" ).DisabledReason == UiText.OcrDifferencesRequireCompare,
                "Edit offered OCR difference marks without a comparison" );
            studio.CloseTestSession();
        } );
    }
}
