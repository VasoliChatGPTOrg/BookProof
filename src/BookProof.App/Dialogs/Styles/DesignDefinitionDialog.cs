using System.Globalization;
using Avalonia.Layout;

namespace BookProof.App.Dialogs;

internal sealed class DesignDefinitionDialog : StudioDialog
{
    internal DesignDefinitionDialog( BookTheme initial, bool create )
    {
        Title = create ? UiText.RibbonNewTheme : UiText.RibbonEditTheme;
        Classes.Add( "studio-book-themes-dialog" );
        var body = initial.Styles.First( style => style.Id == BookStyles.BodyId );
        var name = TextField( "DesignName", initial.Name, UiText.BookThemeName );
        name.IsReadOnly = !create;
        name.MaxLength = BookThemes.MaximumNameLength;
        var family = TextField( "DesignFamily", body.Properties.GetValueOrDefault( CssProperties.FontFamily ) ?? "serif", UiText.DesignFont );
        var size = TextField( "DesignSize", body.Properties.GetValueOrDefault( CssProperties.FontSize ) ?? "12pt", UiText.FontSize );
        var leading = TextField( "DesignLineSpacing", body.Properties.GetValueOrDefault( CssProperties.LineHeight ) ?? "1.5", UiText.LineSpacing );
        var before = TextField( "DesignBefore", body.Properties.GetValueOrDefault( CssProperties.MarginTop ) ?? "0", UiText.BookDesignBefore );
        var after = TextField( "DesignAfter", body.Properties.GetValueOrDefault( CssProperties.MarginBottom ) ?? "0", UiText.BookDesignAfter );
        var preview = new ContentControl();
        var save = PrimaryButton( UiText.Save, () => Candidate() );
        var fields = new StackPanel
        {
            Classes = { "studio-dialog-form" }
        };
        fields.Children.AddRange( [ StudioControls.Text( UiText.BookThemeName ),
            name,
            StudioControls.Text( UiText.DesignFont ),
            family,
            Pair( UiText.FontSize, size, UiText.LineSpacing, leading ),
            Pair( UiText.BookDesignBefore, before, UiText.BookDesignAfter, after ),
            preview ] );
        Content = ScrollingForm( [ DialogTitle( Title ) ], save, fields );
        foreach ( var field in new[]
        {
            name, family, size, leading, before, after
        } )
        {
            field.TextChanged += ( _, _ ) => Update();
        }
        Update();

        BookTheme Candidate()
        {
            var edited = body with
            {
                Properties = body.Properties.SetItem( CssProperties.FontFamily, family.Text!.Trim() )
                .SetItem( CssProperties.FontSize, size.Text!.Trim() ).SetItem( CssProperties.LineHeight, leading.Text!.Trim() )
                    .SetItem( CssProperties.MarginTop, before.Text?.Trim() ?? "" ).SetItem( CssProperties.MarginBottom, after.Text?.Trim() ?? "" )
            };
            return initial with
            {
                Name = name.Text!.Trim(),
                Styles = initial.Styles.Replace( body, edited )
            };
        }

        void Update()
        {
            save.IsEnabled = !string.IsNullOrWhiteSpace( name.Text ) && !string.IsNullOrWhiteSpace( family.Text )
                && !string.IsNullOrWhiteSpace( size.Text ) && !string.IsNullOrWhiteSpace( leading.Text );
            if ( !save.IsEnabled )
                return;
            try
            {
                preview.Content = PageSample( BookThemes.Validate( Candidate() ), false );
            }
            catch ( Exception error ) when ( CommandFailurePolicy.IsExpected( error ) )
            {
                save.IsEnabled = false;
                preview.Content = StudioControls.WrappedText( error.Message );
            }
        }
    }

    internal static Control PageSample( BookTheme theme, bool small )
    {
        var page = new StackPanel
        {
            Classes = { "studio-design-page" }
        };
        var body = theme.Styles.FirstOrDefault( style => style.Id == BookStyles.BodyId ) ?? theme.Styles[ 0 ];
        foreach ( var ( tag, text ) in new[]
        {
            ( HtmlTags.Heading1, UiText.GalleryChapterSample ), ( HtmlTags.Paragraph, UiText.GalleryBodySample ),
            ( HtmlTags.Blockquote, UiText.GalleryQuoteSample ), ( HtmlTags.Aside, UiText.GalleryNoteSample )
        } )
        {
            var style = theme.Styles.FirstOrDefault( style => style.Tag == tag ) ?? body;
            var properties = style.Properties;
            var line = StudioControls.Text( text );
            line.FontFamily = StylePresentation.Font( properties.GetValueOrDefault( CssProperties.FontFamily ) );
            line.FontSize = StylePresentation.Length( properties.GetValueOrDefault( CssProperties.FontSize ), 14 );
            line.FontWeight = StylePresentation.Weight( properties.GetValueOrDefault( CssProperties.FontWeight ) );
            line.FontStyle = tag == HtmlTags.Blockquote ? FontStyle.Italic : StylePresentation.Slant( properties.GetValueOrDefault( CssProperties.FontStyle ) );
            line.Foreground = StylePresentation.Brush( properties.GetValueOrDefault( CssProperties.Color ) ) ?? Brushes.Black;
            line.LineHeight = StylePresentation.LineHeight( properties.GetValueOrDefault( CssProperties.LineHeight ), line.FontSize );
            line.LineHeight = StylePresentation.LineHeight( properties.GetValueOrDefault( CssProperties.LineHeight ), line.FontSize );
            line.Margin = new Thickness( 0, StylePresentation.Length( properties.GetValueOrDefault( CssProperties.MarginTop ), 0 ),
                0, StylePresentation.Length( properties.GetValueOrDefault( CssProperties.MarginBottom ), 0 ) );
            page.Children.Add( line );
        }
        var paper = new Border
        {
            Child = page,
            Background = StylePresentation.Brush( body.Properties.GetValueOrDefault( CssProperties.BackgroundColor ) ) ?? Brushes.White,
            Classes = { "studio-design-paper" }
        };
        return small ? new Viewbox
        {
            Child = paper,
            Height = StudioLayout.Number( "Ribbon.DesignSampleHeight" )
        } : paper;
    }
}
