using System.Text;
using System.Text.RegularExpressions;
using Avalonia.Media;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ReadingChecks
{
    private const string RightToLeftSource = "<html xmlns='http://www.w3.org/1999/xhtml' lang='ar' dir='rtl'><head><title>RTL</title></head><body>"
        + "<p>مرحبا بالعالم</p><p dir='ltr'>Latin inside an Arabic book</p><p lang='he' dir='auto'>שלום עולם</p><p style='text-align: left'>نص إلى اليسار</p></body></html>";

    // Issue #618 (Design blocks take their base direction from dir on the element, its ancestors, html/body, and the book's
    // language; Code view keeps working and no source bytes change; tests with an Arabic or Hebrew sample): the Design view lays
    // an Arabic book's blocks right to left from html's dir, a dir="ltr" paragraph left to right, a dir="auto" Hebrew paragraph
    // right to left, starts right-to-left text at its leading edge unless the book states an alignment, and changes no byte.
    [ AvaloniaFact( DisplayName = "Design lays out blocks in the base direction their dir or language states, aligns right-to-left text to its start and changes no source byte" ) ]
    public void RightToLeftDesignBlocks()
    {
        var studio = OpenRevisionSource( RightToLeftSource );
        var revision = Snapshot( studio.Session.Project.After! );
        Execute( studio, "view-design" );
        Settle( studio );
        var blocks = RevisionDesignBlocks( studio );
        Assert.True( blocks.Select( block => block.FlowDirection ).SequenceEqual( [ FlowDirection.RightToLeft, FlowDirection.LeftToRight, FlowDirection.RightToLeft, FlowDirection.RightToLeft ] ),
            "The blocks did not take the direction their dir or language states: " + string.Join( ", ", blocks.Select( block => block.FlowDirection ) ) );
        Assert.True( blocks[ 0 ].TextAlignment == TextAlignment.Start && blocks[ 3 ].TextAlignment == TextAlignment.Left,
            "Right-to-left text without an alignment does not start at its leading edge, or a stated alignment was overridden" );
        SaveCapture( studio, "right-to-left-design.png" );
        Execute( studio, "view-code" );
        Assert.True( Preserved( studio.Session.Project.After!, revision ) && !studio.Session.HasDrafts, "Showing right-to-left text changed the book" );
    }

    // Issue #618 (caret mapping stays exact; Code view, selections and annotations keep working on right-to-left text): a
    // selection made in a right-to-left Design block maps to exactly its characters in the source, so Bold wraps just that word,
    // the Code view shows the same draft, and Undo restores every byte.
    [ AvaloniaFact( DisplayName = "A selection in a right-to-left Design block maps to exactly its characters, so Bold wraps just that word and Undo restores the book" ) ]
    public void RightToLeftDesignSelection()
    {
        var studio = OpenRevisionSource( "<html xmlns='http://www.w3.org/1999/xhtml' lang='ar' dir='rtl'><head><title>RTL</title></head><body><p id='ar'>مرحبا بالعالم الكبير</p></body></html>" );
        var revision = Snapshot( studio.Session.Project.After! );
        Execute( studio, "view-design" );
        Settle( studio );
        var start = "مرحبا ".Length;
        SelectDesignText( studio, "ar", start, start + "بالعالم".Length );
        Execute( studio, "bold" );
        Settle( studio );
        var draft = studio.Session.Open( BookSide.Revision, "book.xhtml" ).Draft;
        Assert.True( Regex.IsMatch( draft, "مرحبا <(b|strong)>بالعالم</(b|strong)> الكبير" ),
            "Bold did not wrap exactly the selected right-to-left word: " + draft );
        Execute( studio, "view-code" );
        Assert.True( studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].Text == draft, "Code view does not show the formatted draft" );
        Execute( studio, "undo" );
        Execute( studio, "apply-selected-drafts" );
        Settle( studio );
        Assert.True( Preserved( studio.Session.Project.After!, revision ), "Undo did not restore every byte" );
    }

    // Issue #618 (page-progression-direction="rtl" orders reading columns from the right; the semantic reading position stays
    // exact across a resize), with the #434 column rules: an Arabic book whose spine progresses from the right starts its columns
    // at the right, reads each band from right to left without overlap or clipping, and a resize keeps the block read at the top.
    [ AvaloniaFact( DisplayName = "Reading columns of a right-to-left book start at the right, read leftwards without overlap and keep the reader's block across a resize" ) ]
    public void RightToLeftColumnPosition()
    {
        var book = Task.Run( () => Book.LoadAsync( Path.Combine( RepositoryRoot, "samples/revision.epub" ) ) ).GetAwaiter().GetResult();
        var paragraphs = string.Concat( Enumerable.Range( 1, 150 ).Select( number => $"<p>الفقرة {number}: يتابع القارئ هذه الجملة عبر أعمدة الصفحة سطرًا بعد سطر.</p>" ) );
        Pump( book.ReplaceDocumentSourceAsync( "book.xhtml", $"<html xmlns='http://www.w3.org/1999/xhtml' lang='ar' dir='rtl'><head><title>أعمدة</title></head><body>{paragraphs}</body></html>" ) );
        EditPackage( book, ( package, ns ) => package.Descendants( ns + "spine" ).Single().SetAttributeValue( "page-progression-direction", "rtl" ) );
        var studio = OpenRevision( book );
        var revision = Snapshot( studio.Session.Project.After! );
        var probe = new ReadingColumnsProbe( studio, rightToLeft: true );
        probe.Open( 3 );
        Assert.True( probe.Columns().Length >= 2 && Math.Round( probe.Placed( probe.Blocks()[ 0 ] ).Left ) == probe.Columns().Max(),
            "The first block does not stand in the rightmost column: " + string.Join( ", ", probe.Columns() ) );
        probe.CheckLayout();
        SaveCapture( studio, "reading-columns-right-to-left.png" );

        var anchor = probe.ReadFromBandStart( 20 );
        ResizeStudio( studio, 640 );
        probe.Settle();
        Assert.True( probe.AtTop( anchor ), $"A resize lost the reader's place: offset {probe.Scroll.Offset.Y}, anchor at {probe.Placed( anchor ).Top}" );
        probe.CheckLayout();
        Assert.True( Preserved( studio.Session.Project.After!, revision ), "Laying out the columns changed the book" );
        CloseFollowingBook( studio );
    }

    // Issue #618 (find, annotations and comparison keep working on right-to-left text; no source bytes change; tests with an
    // Arabic or Hebrew sample): Find in the rendered text selects exactly the Arabic phrase, a highlight on an Arabic word is
    // recorded with that excerpt and drawn in its right-to-left Design block, and comparing two Arabic editions reports the one
    // changed word with its Arabic before and after text.
    [ AvaloniaFact( DisplayName = "Find, annotations and comparison work on right-to-left text and change no source byte" ) ]
    public void RightToLeftFindAnnotateCompare()
    {
        const string before = "<p id='ar'>مرحبا بالعالم الكبير</p><p lang='he'>שלום עולם</p>";
        var studio = OpenRevisionSource( RightToLeftBook( before ) );
        var revision = Snapshot( studio.Session.Project.After! );
        Execute( studio, "view-code" );
        Find<ComboBox>( studio, "StudioFindRepresentation" ).SelectedIndex = 1;
        RunFind( studio, "بالعالم الكبير", 0 );
        Assert.True( Find<ListBox>( studio, "StudioFindResults" ).ItemCount == 1, "Find did not report the Arabic phrase once" );
        Execute( studio, "find-next" );
        Assert.True( studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].SelectedText == "بالعالم الكبير", "Find did not select exactly the Arabic phrase" );

        AnnotateWord( studio, "بالعالم", "annotate-highlight" );
        Assert.True( studio.State.Annotations.Single() is { Kind: AnnotationKind.Highlight, Excerpt: "بالعالم" }, "The highlight did not record the Arabic word" );
        Execute( studio, "view-design" );
        RenderFrame( studio );
        var block = RevisionDesignBlocks( studio )[ 0 ];
        Assert.True( block is { FlowDirection: FlowDirection.RightToLeft, Annotations.Count: 1, AnnotationsDrawn: >= 1 }, "The right-to-left Design block did not draw the highlight" );
        Assert.True( Preserved( studio.Session.Project.After!, revision ) && !studio.Session.HasDrafts, "Finding or annotating right-to-left text changed the book" );
        studio.CloseTestSession();

        var original = Completed( Book.LoadBytesAsync( "ar.xhtml", Encoding.UTF8.GetBytes( RightToLeftBook( before ) ) ) );
        var edition = Sample( "revision.epub" );
        Pump( edition.ReplaceDocumentSourceAsync( "book.xhtml", RightToLeftBook( before.Replace( "الكبير", "الجميل" ) ) ) );
        var comparison = OpenComparison( original, edition );
        var changes = Find<ListBox>( comparison, "StudioChanges" ).Items.OfType<TextChange>().ToArray();
        Assert.True( changes is [ { BeforeText: var removed, AfterText: var added } ] && removed.Contains( "الكبير" ) && added.Contains( "الجميل" ) && !added.Contains( "الكبير" ),
            "The comparison did not report the one changed Arabic word: " + string.Join( " | ", changes.Select( change => change.BeforeText + " -> " + change.AfterText ) ) );
    }

    private static string RightToLeftBook( string body ) => $"<html xmlns='http://www.w3.org/1999/xhtml' lang='ar' dir='rtl'><head><title>RTL</title></head><body>{body}</body></html>";

    /// <summary>The Revision's Design text blocks in reading order, as the Design view shows them.</summary>
    private static DesignTextBlock[] RevisionDesignBlocks( StudioWindow studio ) =>
        [ .. studio.Views[ BookSide.Revision ].DesignBlocks.OrderBy( entry => entry.Key ).Select( entry => EditableDesignParagraph.DisplayOf( entry.Value ) ).OfType<DesignTextBlock>() ];
}
