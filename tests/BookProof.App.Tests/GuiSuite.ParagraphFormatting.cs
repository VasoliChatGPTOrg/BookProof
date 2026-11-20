internal sealed partial class GuiSuite
{
    private void ParagraphFormattingChecks()
    {
        Test( "Paragraph Inspector shows author alignment indents and spacing in Code Design and valid drafts",
            () =>
        {
            var book = ParagraphFormattingBook();
            var baseline = Snapshot( book );
            var studio = OpenStudio( "edit" );
            Pump( studio.LoadBookAsync( BookSide.Revision, book ) );
            Execute( studio, "view-code" );
            var editor = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            editor.CaretOffset = editor.Text.IndexOf( "Alpha", StringComparison.Ordinal ) + 2;
            editor.TextArea.Focus();
            CheckParagraphValues( studio, "12px", "1.75" );
            var offset = editor.Text.IndexOf( "margin-left:12px", StringComparison.Ordinal );
            editor.Document.Replace( offset, "margin-left:12px".Length, "margin-left:36px" );
            editor.CaretOffset = editor.Text.IndexOf( "Alpha", StringComparison.Ordinal ) + 2;
            CheckParagraphValues( studio, "36px", "1.75" );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            Check( buffer.Modified && buffer.Error is null && Preserved( book, baseline ) );
            Execute( studio, "view-design" );
            var paragraph = studio.Views[ BookSide.Revision ].DesignBlocks
                .Single( item => item.Value.Tag is DocumentLocation { ElementId: "a" } );
            var display = EditableDesignParagraph.DisplayOf( paragraph.Value )!;
            display.Focus();
            display.SelectionStart = 1;
            display.SelectionEnd = 3;
            CheckParagraphValues( studio, "36px", "1.75" );
            Check( Preserved( book, baseline ) );
            Execute( studio, "view-code" );
            studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].Text = "<html";
            Check( Find<TextBlock>( studio, "StudioParagraphAlignment" ).Text == "—" );
            Check( Find<TextBlock>( studio, "StudioParagraphLeftIndent" ).Text == "—" );
            studio.CloseTestSession();
        } );

        Test( "Paragraph Inspector reports mixed values in reverse and whole-body Code selections and excludes empty endpoints",
            () =>
        {
            var studio = OpenStudio( "edit" );
            var book = ParagraphFormattingBook();
            var baseline = Snapshot( book );
            Pump( studio.LoadBookAsync( BookSide.Revision, book ) );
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
                CheckParagraphValues( studio, UiText.MixedFormattingValues, UiText.MixedFormattingValues );
                Check( Find<TextBlock>( studio, "StudioParagraphSelection" ).Text == UiText.Format( UiText.SelectedParagraphsSummary, BookSide.Revision, 2 ) );
            }
            new SourceSelection( first, last ).Restore( editor, true );
            CheckParagraphValues( studio, "12px", "1.75" );
            new SourceSelection( editor.Text.IndexOf( "<body>", StringComparison.Ordinal ) + "<body>".Length,
                editor.Text.IndexOf( "</body>", StringComparison.Ordinal ) ).Restore( editor, true );
            CheckParagraphValues( studio, UiText.MixedFormattingValues, UiText.MixedFormattingValues );
            Check( Preserved( book, baseline ) && !studio.Session.HasDrafts );
            studio.CloseTestSession();
        } );

        Test( "Paragraph Inspector reads Original formatting without enabling author edits or changing imported bytes",
            () =>
        {
            var studio = OpenStudio();
            var book = ParagraphFormattingBook();
            var baseline = Snapshot( book );
            Pump( studio.LoadBookAsync( BookSide.Original, book ) );
            Execute( studio, "view-code" );
            var editor = studio.Views[ BookSide.Original ].Editors[ "book.xhtml" ];
            editor.CaretOffset = editor.Text.IndexOf( "Alpha", StringComparison.Ordinal ) + 2;
            editor.TextArea.Focus();
            CheckParagraphValues( studio, "12px", "1.75" );
            Check( editor.IsReadOnly && !Find<ComboBox>( studio, "StudioInspectorStyle" ).IsEnabled );
            Check( Preserved( book, baseline ) && !studio.Session.HasDrafts );
            studio.CloseTestSession();
        } );
    }

    private Book ParagraphFormattingBook()
    {
        var book = Sample( "revision.epub" );
        var source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Layout</title><style>p{text-align:right;margin-right:20px;text-indent:8px;margin-top:4px;margin-bottom:9px;} #a{margin-left:12px;line-height:1.75;} #b{margin-left:24px;line-height:2;} em{line-height:3;}</style></head><body><p id='a'><em>Alpha</em> paragraph</p><p id='b'>Beta paragraph</p></body></html>";
        Pump( book.ReplaceDocumentSourceAsync( "book.xhtml", source ) );
        return book;
    }

    private void CheckParagraphValues( StudioWindow studio, string left, string lineHeight )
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
            Check( Find<TextBlock>( studio, name ).Text == value, "Unexpected value in " + name );
        }
    }
}
