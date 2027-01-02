namespace Vipl.BookProof.App.Tests;

/// <summary>
/// Issue #739 (WIN19-014): "Insert, split and delete paragraphs while scrolling. Update matches, counts and linked positions after a typing pause
/// without manual refresh. Discard stale results after further input or a book switch. Preserve caret and anchor. Repeat after undo."
/// </summary>
public sealed partial class SynchronizationChecks
{
    private static string NumberedText( int index ) => NumberedPassage( index )[ "<p>".Length .. ^ "</p>".Length ];

    /// <summary>Puts the caret before some words of a numbered passage of the revision with a click, as the reader does.</summary>
    private static void EditPassage( StudioWindow studio, int index, string before )
    {
        ClickDesignText( studio, EditableDesignParagraph.DisplayOf( PassageBlock( studio, BookSide.Revision, $"Paragraph {index}:" ) )!, before );
        Assert.StartsWith( $"Paragraph {index}:", EditedParagraph( studio ).Text, StringComparison.Ordinal );
    }

    private static DesignParagraphTextBox EditedParagraph( StudioWindow studio ) =>
        studio.EditorHost.GetVisualDescendants().OfType<DesignParagraphTextBox>().Single( editor => editor.IsKeyboardFocusWithin );

    private static string ChangeCount( StudioWindow studio ) => Find<TextBlock>( studio, "StudioChangeCount" ).Text!;

    /// <summary>
    /// Waits for the typing pause and its comparison. The counts, the marks of both texts and the linked pane have to follow, and the caret and
    /// the text around it have to stay where the reader has them.
    /// </summary>
    private static void AssertFollowsEdit( StudioWindow studio, int changes, string passage )
    {
        var editor = EditedParagraph( studio );
        var ( text, caret, top ) = ( editor.Text, editor.CaretIndex, Top() );
        Settle( studio );
        studio.UpdateLayout();
        Assert.True( editor.IsKeyboardFocusWithin && ReferenceEquals( editor, EditedParagraph( studio ) ), "The comparison took the caret" );
        Assert.Equal( ( text, caret ), ( editor.Text, editor.CaretIndex ) );
        Assert.Equal( top, Top(), 1.0 );
        Assert.StartsWith( ControlsText.Format( ReviewText.VisibleChangeCount, changes, changes, "" ), ChangeCount( studio ), StringComparison.Ordinal );
        Assert.Contains( passage, PassagesInView( studio, BookSide.Original ) );
        return;

        double Top() => editor.TranslatePoint( default, DesignScroll( studio, BookSide.Revision ) )!.Value.Y;
    }

    /// <summary>The words that a text marks as different in a block.</summary>
    private static string MarkedWords( Control block ) => string.Concat( EditableDesignParagraph.DisplayOf( block )!.Inlines!
        .OfType<Run>()
        .Where( run => run.Background is not null )
        .Select( run => run.Text ) );

    [ Trait( "Category", "WindowsAcceptance" ) ]
    [ AvaloniaFact( DisplayName = "Inserting, splitting and deleting paragraphs updates counts, marks and the linked text at every pause and keeps caret and place" ) ]
    public void ComparisonFollowsParagraphEdits()
    {
        var studio = OpenLinkedPassages();
        ScrollPane( studio, BookSide.Revision, 700 );
        var buffer = studio.Session.Open( BookSide.Revision, "second.xhtml" );
        var source = buffer.Draft;
        var committed = studio.Session.Project.After!;
        Assert.Single( Flow( studio, BookSide.Original ).ComparisonGaps );

        // A word in a passage marks it in both texts.
        EditPassage( studio, 8, "Enough" );
        studio.KeyTextInput( "Scarcely " );
        Dispatcher.UIThread.RunJobs();
        Assert.Contains( ReviewText.ComparisonDraftsPendingSuffix, ChangeCount( studio ), StringComparison.Ordinal );
        AssertFollowsEdit( studio, 2, NumberedText( 8 ) );
        Assert.Equal( 2, Flow( studio, BookSide.Original ).ComparisonGaps.Count );

        // A new paragraph after the next passage. The original has a gap there.
        EditPassage( studio, 9, "Enough" );
        KeyStroke( studio, Key.End, RawInputModifiers.Control, PhysicalKey.End, null );
        PressParagraphEnter( studio );
        studio.KeyTextInput( "Nobody expected this sentence." );
        AssertFollowsEdit( studio, 3, NumberedText( 9 ) );
        Assert.Contains( Flow( studio, BookSide.Original ).ComparisonGaps, gap => gap.Gap is { Passages: 1, Change.AfterText: var inserted } && inserted.Contains( "Nobody expected", StringComparison.Ordinal ) );

        // Further input before the pause leaves the earlier comparison no chance to appear.
        studio.KeyTextInput( " Or so" );
        Dispatcher.UIThread.RunJobs();
        var abandoned = studio.DraftReviewTask;
        studio.KeyTextInput( " they said." );
        Dispatcher.UIThread.RunJobs();
        Assert.NotSame( abandoned, studio.DraftReviewTask );
        AssertFollowsEdit( studio, 3, NumberedText( 9 ) );
        Assert.Contains( Find<ListBox>( studio, "StudioChanges" ).Items.OfType<TextChange>(), change => change.AfterText.EndsWith( "sentence. Or so they said.", StringComparison.Ordinal ) );

        // A split changes no word, so the counts stay and both halves keep their place beside the whole.
        EditPassage( studio, 11, "target" );
        PressParagraphEnter( studio );
        AssertFollowsEdit( studio, 3, NumberedText( 11 ) );

        // A deleted passage leaves a gap in the revision.
        Assert.Empty( Flow( studio, BookSide.Revision ).ComparisonGaps );
        EditPassage( studio, 13, "Enough" );
        var emptied = EditedParagraph( studio );
        emptied.SelectAll();
        KeyStroke( studio, Key.Delete, RawInputModifiers.None, PhysicalKey.Delete, null );
        KeyStroke( studio, Key.Back, RawInputModifiers.None, PhysicalKey.Backspace, null );
        WaitForUi( () => studio.EditorHost.GetVisualDescendants().OfType<DesignParagraphTextBox>().Any( other => other != emptied && other.IsKeyboardFocusWithin ) );
        AssertFollowsEdit( studio, 4, NumberedText( 12 ) );
        Assert.Equal( NumberedText( 13 ), MarkedWords( PassageBlock( studio, BookSide.Original, NumberedText( 13 ) ) ) );
        SaveCapture( studio, "win19-739-edited-comparison.png" );

        // Undo takes the same way back, the empty paragraph first, until the books are compared as they were committed.
        foreach ( var changes in new[] { 4, 3, 3 } )
        {
            Execute( studio, "undo" );
            Settle( studio );
            Assert.StartsWith( ControlsText.Format( ReviewText.VisibleChangeCount, changes, changes, "" ), ChangeCount( studio ), StringComparison.Ordinal );
        }
        // The change that is selected disappears with the last undo. No other change takes its place, and the status line keeps the outcome of the command.
        var changeList = Find<ListBox>( studio, "StudioChanges" );
        changeList.SelectedItem = changeList.Items.OfType<TextChange>().Single( change => change.AfterText.Contains( "Scarcely", StringComparison.Ordinal ) );
        Settle( studio );
        while ( buffer.Modified )
        {
            Execute( studio, "undo" );
        }
        var outcome = studio.GlobalStatus.Text;
        Settle( studio );
        Assert.Equal( outcome, studio.GlobalStatus.Text );
        Assert.Null( changeList.SelectedItem );
        Assert.True( buffer.Draft == source && ReferenceEquals( committed, studio.Session.Project.After ) );
        Assert.StartsWith( ControlsText.Format( ReviewText.VisibleChangeCount, 1, 1, "" ), ChangeCount( studio ), StringComparison.Ordinal );
        Assert.Single( Flow( studio, BookSide.Original ).ComparisonGaps );
        Assert.Equal( "", MarkedWords( PassageBlock( studio, BookSide.Original, NumberedText( 13 ) ) ) );
    }

    private static void PressParagraphEnter( StudioWindow studio )
    {
        var editor = EditedParagraph( studio );
        KeyStroke( studio, Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null );
        WaitForUi( () => studio.EditorHost.GetVisualDescendants().OfType<DesignParagraphTextBox>().Any( other => other != editor && other.IsKeyboardFocusWithin ) );
    }
}
