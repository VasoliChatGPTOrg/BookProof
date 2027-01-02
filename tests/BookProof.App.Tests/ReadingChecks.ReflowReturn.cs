namespace Vipl.BookProof.App.Tests;

public sealed partial class ReadingChecks
{
    // #750. One uninterrupted reading session must keep the actual passage through reflow, then return to it from a distant note.
    [ Trait( "Category", "WindowsAcceptance" ) ]
    [ AvaloniaFact( DisplayName = "The source page stays in view across text size, columns and sheets and Back from its footnote restores the same line" ) ]
    public void ReflowAndReturnFromNote()
    {
        var studio = OpenRevisionSource( Chapter( Paragraphs( "", 1, 30 )
            + "<div id='p31' role='doc-pagebreak' aria-label='31'></div>"
            + "<p id='passage'>The argument resumes here<a id='ref' epub:type='noteref' href='#note'>1</a>.</p>"
            + Paragraphs( "", 32, 72 )
            + "<aside id='note' epub:type='footnote'><p id='explanation'>A distant explanation.</p></aside>" ) );
        var revision = Snapshot( studio.Session.Project.After! );
        ReadingColumnsProbe probe = new( studio );
        probe.Open( 1 );
        Execute( studio, "show-notes", "source-page-next" );
        probe.Settle();
        Assert.StartsWith( "The argument resumes", FirstLine( probe ).Text, StringComparison.Ordinal );

        Find<NumericUpDown>( studio, "ReadingScaleField" ).Value = 130;
        CheckPassage();
        Assert.Equal( 130m, Find<NumericUpDown>( studio, "ReadingScaleField" ).Value );
        probe.Choose( 2 );
        // The note that ends the chapter is indented in its column, so the body paragraphs alone say where the columns begin.
        Assert.Equal( 2, probe.Blocks().SkipLast( 1 ).Select( block => Math.Round( probe.Placed( block ).Left ) ).Distinct().Count() );
        CheckPassage();
        Execute( studio, "pages" );
        Assert.Equal( DocumentFlow.Pages, studio.State.Flow );
        CheckPassage();
        SaveCapture( studio, "win19-750-two-column-reflow.png" );
        Execute( studio, "continuous" );
        Assert.Equal( DocumentFlow.Continuous, studio.State.Flow );
        CheckPassage();
        probe.Choose( 1 );
        CheckPassage();

        var left = FirstLine( probe );
        Find<ListBox>( studio, "StudioNotesList" ).SelectedIndex = 0;
        ClickNamed( studio, "StudioNoteGoToBody" );
        Pump( studio.WhenIdleAsync() );
        probe.Settle();
        Assert.Equal( ( "book.xhtml", "note" ), ReadingElement( studio ) );
        Assert.True( probe.Placed( DesignParagraphWithId( studio, "passage" ) ).Bottom < probe.Top );
        Execute( studio, "contents-back" );
        CheckPassage();
        Assert.Equal( left, FirstLine( probe ) );
        Assert.True( Preserved( studio.Session.Project.After!, revision ) );
        Assert.False( studio.Session.HasDrafts );
        CloseFollowingBook( studio );
        return;

        void CheckPassage()
        {
            probe.Settle();
            var place = probe.Placed( DesignParagraphWithId( studio, "passage" ) );
            Assert.InRange( place.Top, probe.Top - 1, probe.Bottom - place.Height + 1 );
        }
    }
}
