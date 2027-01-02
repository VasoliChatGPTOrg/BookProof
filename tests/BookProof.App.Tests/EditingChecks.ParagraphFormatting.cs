using Avalonia.Automation;
using Vipl.BookProof.Formatting.Localization;
using TextEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App.Tests;

public sealed partial class EditingChecks
{
    /// <summary>
    /// Shows a side's book source in Code with the caret inside the Alpha paragraph and checks the author values read there.
    /// A step of the paragraph inspector checks (#675 test duplication), which state their own provenance.
    /// </summary>
    private static TextEditor ReadAlphaParagraphInCode( StudioWindow studio, BookSide side )
    {
        Execute( studio, "view-code" );
        var editor = studio.Views[ side ].Editors[ "book.xhtml" ];
        editor.CaretOffset = editor.Text.IndexOf( "Alpha", StringComparison.Ordinal ) + 2;
        editor.TextArea.Focus();
        CheckParagraphValues( studio, "12px", "1.75" );
        return editor;
    }

    [ AvaloniaFact( DisplayName = "Paragraph Inspector shows author alignment indents and spacing in Code Design and valid drafts" ) ]
    public void ParagraphInspectorShowsAuthorAlignmentIndents()
    {
        var book = ParagraphFormattingBook();
        var baseline = Snapshot( book );
        var studio = OpenRevision( book );
        var editor = ReadAlphaParagraphInCode( studio, BookSide.Revision );
        var offset = editor.Text.IndexOf( "margin-left:12px", StringComparison.Ordinal );
        editor.Document.Replace( offset, "margin-left:12px".Length, "margin-left:36px" );
        editor.CaretOffset = editor.Text.IndexOf( "Alpha", StringComparison.Ordinal ) + 2;
        CheckParagraphValues( studio, "36px", "1.75" );
        ModifiedValidDraft( studio, "book.xhtml", () => Preserved( book, baseline ) );
        Execute( studio, "view-design" );
        var paragraph = studio.Views[ BookSide.Revision ].DesignBlocks
            .Single( item => item.Value.Tag is DocumentLocation { ElementId: "a" } );
        var display = EditableDesignParagraph.DisplayOf( paragraph.Value )!;
        display.Focus();
        display.SelectionStart = 1;
        display.SelectionEnd = 3;
        CheckParagraphValues( studio, "36px", "1.75" );
        Assert.True( Preserved( book, baseline ) );
        Execute( studio, "view-code" );
        studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].Text = "<html";
        Assert.Equal( "—", ParagraphValue( studio, "Alignment" ) );
        Assert.Equal( "—", ParagraphValue( studio, "LeftIndent" ) );
    }

    [ AvaloniaFact( DisplayName = "Paragraph Inspector reports mixed values in reverse and whole-body Code selections and excludes empty endpoints" ) ]
    public void ParagraphInspectorReportsMixedValuesInReverse()
    {
        var studio = OpenStudio( "edit" );
        var ( book, baseline ) = LoadSnapshot( studio, BookSide.Revision, ParagraphFormattingBook() );
        Execute( studio, "view-split" );
        var editor = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        var first = editor.Text.IndexOf( "Alpha", StringComparison.Ordinal );
        var last = editor.Text.IndexOf( "Beta", StringComparison.Ordinal );
        foreach ( var selection in new[]
        {
            new SourceSelection( first, last + 4 ), new SourceSelection( last + 4, first )
        } )
        {
            selection.Restore( editor, true );
            CheckParagraphValues( studio, FormattingText.MixedFormattingValues, FormattingText.MixedFormattingValues );
            Assert.True( ParagraphValue( studio, "Selection" ) == UiText.Format( FormattingText.SelectedParagraphsSummary, BookSide.Revision, 2 ) );
        }
        new SourceSelection( first, last ).Restore( editor, true );
        CheckParagraphValues( studio, "12px", "1.75" );
        new SourceSelection( editor.Text.IndexOf( "<body>", StringComparison.Ordinal ) + "<body>".Length,
            editor.Text.IndexOf( "</body>", StringComparison.Ordinal ) ).Restore( editor, true );
        CheckParagraphValues( studio, FormattingText.MixedFormattingValues, FormattingText.MixedFormattingValues );
        Assert.True( Preserved( book, baseline ) && !studio.Session.HasDrafts );
    }

    // #752. Equal computed values can come from different places. A reverse selection describes the same sources.
    [ Trait( "Category", "WindowsAcceptance" ) ]
    [ AvaloniaTheory( DisplayName = "Paragraph Inspector distinguishes local overrides from inherited values across a selection" ) ]
    [ InlineData( "center", true ), InlineData( "right", false ) ]
    public void InspectMixedParagraphSources( string local, bool mixed )
    {
        var studio = OpenRevisionSource( $$"""
            <html xmlns="http://www.w3.org/1999/xhtml"><head><title>Selection</title>
            <style>body { text-align: right; font-family: serif; }</style></head>
            <body><p>First</p><p style="text-align: {{local}}">Second</p></body></html>
            """ );
        var code = FocusRevisionCode( studio );
        var start = code.Text.IndexOf( "First", StringComparison.Ordinal );
        var end = code.Text.IndexOf( "Second", StringComparison.Ordinal ) + "Second".Length;
        var alignment = Find<TextBlock>( studio, "StudioParagraphAlignment" );
        var font = Find<TextBlock>( studio, "StudioParagraphFont" );
        foreach ( var range in new[]
        {
            new SourceSelection( start, end ), new SourceSelection( end, start )
        } )
        {
            range.Restore( code, true );
            Assert.Equal( mixed ? FormattingText.MixedFormattingValues : "right", alignment.Text );
            Assert.Contains( "studio-property-mixed", alignment.Classes );
            Assert.DoesNotContain( "studio-property-local", alignment.Classes );
            Assert.Contains( "studio-property-inherited", font.Classes );
            var help = Assert.IsType<string>( ToolTip.GetTip( alignment ) );
            Assert.Contains( UiText.Format( FormattingText.PropertySourceInherited, "body", "right" ), help, StringComparison.Ordinal );
            Assert.Contains( UiText.Format( FormattingText.PropertySourceLocal, local ), help, StringComparison.Ordinal );
            Assert.Equal( help, AutomationProperties.GetHelpText( alignment ) );
        }
        SaveCapture( studio, $"win19-752-paragraph-sources-{local}.png" );
        new SourceSelection( start, start + 2 ).Restore( code, true );
        Assert.Contains( "studio-property-inherited", alignment.Classes );
        Assert.DoesNotContain( "studio-property-mixed", alignment.Classes );
        Assert.False( studio.Session.HasDrafts );
    }

    [ AvaloniaFact( DisplayName = "Paragraph Inspector reads Original formatting without enabling author edits or changing imported bytes" ) ]
    public void ParagraphInspectorReadsOriginalReadOnly()
    {
        var studio = OpenStudio();
        var ( book, baseline ) = LoadSnapshot( studio, BookSide.Original, ParagraphFormattingBook() );
        var editor = ReadAlphaParagraphInCode( studio, BookSide.Original );
        Assert.True( editor.IsReadOnly && !Find<ComboBox>( studio, "StudioInspectorStyle" ).IsEnabled );
        Assert.True( Preserved( book, baseline ) && !studio.Session.HasDrafts );
    }

    // Issue #213: viewport, font-relative and percentage lengths terminated Design and the Style inspector; this
    // protects Design and the Paragraph Inspector following Design and Code selections in a book that uses them.
    [ AvaloniaFact( DisplayName = "Design renders and the Paragraph Inspector follows Design and Code selections in a book whose CSS uses viewport, font-relative and percentage lengths" ) ]
    public void DesignRendersAndParagraphInspectorFollowsDesign()
    {
        var studio = OpenRevisionSource( "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Units</title><style>h1 { min-height: 90vh; font-size: 2em; width: 50vw; margin-left: 1rem } p { margin-left: 5vw; text-indent: 2em; width: 50% }</style></head><body><h1 id='h'>Title</h1><p id='a'>Alpha paragraph</p></body></html>" );
        Execute( studio, "view-design" );
        Assert.True( studio.Views[ BookSide.Revision ].DesignBlocks.Any( item => item.Value.Tag is DocumentLocation { ElementId: "h" } ), "Design did not render the heading with viewport-relative lengths" );
        SelectDesignText( studio, "a", 1, 3 );
        Assert.True( ParagraphValue( studio, "LeftIndent" ) == "64px" && ParagraphValue( studio, "FirstLineIndent" ) == "32px",
            "The Paragraph Inspector did not compute viewport and font-relative indents for a Design selection" );

        var editor = FocusRevisionCode( studio );
        editor.CaretOffset = editor.Text.IndexOf( "Title", StringComparison.Ordinal ) + 2;
        Dispatcher.UIThread.RunJobs();
        var css = Find<TextBox>( studio, "StudioParagraphCss" ).Text ?? "";
        Assert.True( ParagraphValue( studio, "LeftIndent" ) == "16px" && css.Contains( "min-height: 921.6px;", StringComparison.Ordinal ),
            "The inspector did not follow the Code caret into the heading: " + css );
    }

    private static Book ParagraphFormattingBook()
    {
        var book = Sample( "revision.epub" );
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Layout</title><style>p{text-align:right;margin-right:20px;text-indent:8px;margin-top:4px;margin-bottom:9px;} #a{margin-left:12px;line-height:1.75;} #b{margin-left:24px;line-height:2;} em{line-height:3;}</style></head><body><p id='a'><em>Alpha</em> paragraph</p><p id='b'>Beta paragraph</p></body></html>";
        Pump( book.ReplaceDocumentSourceAsync( "book.xhtml", source ) );
        return book;
    }

    private static void CheckParagraphValues( StudioWindow studio, string left, string lineHeight )
    {
        var expected = new Dictionary<string, string>
        {
            [ "StudioParagraphAlignment" ] = "right",
            [ "StudioParagraphLeftIndent" ] = left,
            [ "StudioParagraphRightIndent" ] = "20px",
            [ "StudioParagraphFirstLineIndent" ] = "8px",
            [ "StudioParagraphSpaceBefore" ] = "4px",
            [ "StudioParagraphSpaceAfter" ] = "9px",
            [ "StudioParagraphSpacing" ] = lineHeight
        };
        foreach ( var ( name, value ) in expected )
        {
            Assert.True( Find<TextBlock>( studio, name ).Text == value, "Unexpected value in " + name );
        }
    }
}
