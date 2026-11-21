internal sealed partial class GuiSuite
{
    private void FontCatalogChecks()
    {
        Test( "The ribbon font choice offers the book's, the generic and every installed family, shows the selected paragraph's family, lists an unavailable one as not installed, and Design renders installed families",
            () =>
        {
            var installed = Avalonia.Media.FontManager.Current.SystemFonts
                .Select( family => family.Name )
                .FirstOrDefault( name => name.Length > 0 && !CssFontFamilies.IsGeneric( name ) && !name.Contains( '\'' ) );
            var book = Sample( "revision.epub" );
            var source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Fonts</title><style>@font-face { font-family: 'Proof Face'; src: url(proof.woff2) } #a { font-family: 'Proof Face', serif } #b { font-family: 'No Such Family', monospace } #c { font-family: '"
                + ( installed ?? CssFontFamilies.Serif ) + "', serif }</style></head><body><p id='a'>Alpha</p><p id='b'>Beta</p><p id='c'>Gamma</p></body></html>";
            Pump( book.ReplaceDocumentSourceAsync( "book.xhtml", source ) );
            var baseline = Snapshot( book );
            var studio = OpenStudio( "edit" );
            Pump( studio.LoadBookAsync( BookSide.Revision, book ) );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            var fonts = Find<ComboBox>( studio, "StudioFontFamily" );
            studio.SelectParagraph( buffer, 0 );
            Dispatcher.UIThread.RunJobs();
            var choices = fonts.Items.OfType<FontChoice>().ToArray();
            Check( choices.Contains( new FontChoice( "Proof Face", FontSource.Book ) ) && CssFontFamilies.Generic.All( family => choices.Contains( new FontChoice( family, FontSource.Generic ) ) )
                && FontCatalog.Installed.All( family => choices.Any( choice => string.Equals( choice.Family, family, StringComparison.OrdinalIgnoreCase ) ) ),
                "The font choice did not offer the book, generic and installed families" );
            Check( fonts.SelectedItem is FontChoice { Family: "Proof Face", Source: FontSource.Book }, "The selected paragraph's book font was not shown: " + fonts.SelectedItem );

            studio.SelectParagraph( buffer, 1 );
            Dispatcher.UIThread.RunJobs();
            Check( fonts.SelectedItem is FontChoice { Family: "No Such Family", Source: FontSource.Missing } && fonts.Items[ 0 ] is FontChoice { Source: FontSource.Missing },
                "An unavailable authored family was not listed as not installed: " + fonts.SelectedItem );
            Check( Preserved( book, baseline ) && !buffer.Modified, "Showing the selection's font changed the book" );

            Execute( studio, "view-design" );
            var blocks = studio.Views[ BookSide.Revision ].DesignBlocks;
            Avalonia.Media.FontFamily Rendered( string id ) => EditableDesignParagraph.DisplayOf( blocks.Single( item => item.Value.Tag is DocumentLocation location && location.ElementId == id ).Value )!.FontFamily;
            Check( Rendered( "a" ) == StudioControls.Serif && Rendered( "b" ) == StudioControls.Mono,
                "A family missing on this system did not fall back to the next family in its list" );
            Check( installed is null || Rendered( "c" ).Name == installed, "An installed family was not used to render its paragraph: " + Rendered( "c" ).Name );
            studio.CloseTestSession();
        } );
    }
}
