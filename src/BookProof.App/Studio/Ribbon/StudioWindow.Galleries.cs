using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Layout;
using BookProof.App.Shell.Ribbon;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private readonly List<IDisposable> _galleryPreview = [];
    private Button? _previewOwner;
    private readonly ComboBox _homeStyle = new()
    {
        Classes = { "studio-style-gallery-choice" }
    };
    private readonly ComboBox _homeBlock = new()
    {
        ItemsSource = HtmlGrammar.StyleBlocks,
        Classes = { "studio-choice" }
    };
    private readonly ContentControl _designGallery = new();
    private string? _candidateDesign;
    private Book? _designBook;

    private ComboBox RibbonBlockChoice()
    {
        Describe( _homeBlock, UiText.ChangeParagraphTag );
        _homeBlock.SelectionChanged += ( _, _ ) =>
        {
            if ( !_showingParagraphTag && _homeBlock.SelectedItem is string tag )
            {
                _homeBlock.AfterDropDownCloses( async () => await ExecuteAsync( ParagraphTagPrefix + tag ) );
            }
        };
        return _homeBlock;
    }

    private ComboBox RibbonStyleChoice()
    {
        Describe( _homeStyle, UiText.AllParagraphStyles );
        _homeStyle.SelectionChanged += ( _, _ ) =>
        {
            if ( !_rendering && !_updatingStyleControls && _homeStyle.SelectedItem is NamedStyle style )
            {
                _homeStyle.AfterDropDownCloses( async () => await ExecuteAsync( SelectStyleCommand( style.Id ) ) );
            }
        };
        return _homeStyle;
    }

    private void ClearGalleryPreview()
    {
        foreach ( var property in _galleryPreview )
        {
            property.Dispose();
        }
        _galleryPreview.Clear();
        _previewOwner = null;
    }

    private void PreviewOn( Button button, Action show )
    {
        void Begin()
        {
            ClearGalleryPreview();
            _previewOwner = button;
            show();
        }
        void End()
        {
            if ( _previewOwner == button )
            {
                ClearGalleryPreview();
            }
        }
        button.PointerEntered += ( _, _ ) => Begin();
        button.GotFocus += ( _, _ ) => Begin();
        button.PointerExited += ( _, _ ) => End();
        button.LostFocus += ( _, _ ) => End();
        button.DetachedFromVisualTree += ( _, _ ) => End();
    }

    private void PreviewValue<T>( AvaloniaObject target, StyledProperty<T> property, T value )
    {
        if ( target.SetValue( property, value, BindingPriority.Animation ) is { } lease )
        {
            _galleryPreview.Add( lease );
        }
    }

    private void PreviewStyle( NamedStyle style )
    {
        if ( StyleSelection is not { Side: BookSide.Revision } selection || !Views[ selection.Side ].TryGetDesignBlock( ( selection.Path, selection.Index ), out var block ) )
            return;
        if ( EditableDesignParagraph.DisplayOf( block ) is { } display )
        {
            PreviewText( display, style.Properties );
        }
    }

    private void PreviewText( TextBlock display, IReadOnlyDictionary<string, string> css )
    {
        PreviewValue( display, TextBlock.FontFamilyProperty, StylePresentation.Font( css.GetValueOrDefault( CssProperties.FontFamily ) ) );
        PreviewValue( display, TextBlock.FontSizeProperty, StylePresentation.Length( css.GetValueOrDefault( CssProperties.FontSize ), display.FontSize ) );
        PreviewValue( display, TextBlock.FontWeightProperty, StylePresentation.Weight( css.GetValueOrDefault( CssProperties.FontWeight ) ) );
        PreviewValue( display, TextBlock.FontStyleProperty, StylePresentation.Slant( css.GetValueOrDefault( CssProperties.FontStyle ) ) );
        if ( StylePresentation.Brush( css.GetValueOrDefault( CssProperties.Color ) ) is { } brush )
        {
            PreviewValue( display, TextBlock.ForegroundProperty, brush );
        }
    }

    private Button GalleryAction( string id, string title, Control? sample, Flyout? flyout = null )
    {
        var button = new Button
        {
            Tag = id,
            Content = sample ?? Text( title ),
            IsEnabled = Mockup || CommandUnavailable( id ) is null,
            Classes = { "studio-style-card" }
        };
        Describe( button, title );
        button.Click += async ( _, _ ) =>
        {
            ClearGalleryPreview();
            flyout?.Hide();
            await ExecuteAsync( id );
        };
        return button;
    }

    private Control ExpandedStyles( IReadOnlyList<NamedStyle> styles, Flyout flyout )
    {
        var panel = new StackPanel();
        foreach ( var group in styles.GroupBy( style => style.Tag is null || HtmlGrammar.StyleBlocks.Contains( style.Tag ) ? UiText.Paragraph : UiText.Font ) )
        {
            panel.Children.Add( Text( group.Key, "brand" ) );
            var grid = new WrapPanel
            {
                MaxWidth = StudioLayout.Number( "Ribbon.GalleryWidth" )
            };
            foreach ( var style in group )
            {
                var name = BookStyles.DisplayName( style );
                var button = GalleryAction( SelectStyleCommand( style.Id ), name, Column( StyleSpecimenText( style ), Text( name ) ), flyout );
                var menu = new ContextMenu();
                foreach ( var definition in NamedStyleCommands( style ).Skip( 1 ) )
                {
                    var item = new MenuItem
                    {
                        Header = definition.Title,
                        IsEnabled = CommandUnavailable( definition.Id ) is null
                    };
                    item.Click += async ( _, _ ) =>
                    {
                        flyout.Hide();
                        await ExecuteAsync( definition.Id );
                    };
                    menu.Items.Add( item );
                }
                button.ContextMenu = menu;
                PreviewOn( button, () => PreviewStyle( style ) );
                grid.Children.Add( button );
            }
            panel.Children.Add( grid );
        }
        panel.Children.Add( Row( GalleryAction( NewStyleCommand, UiText.NewStyle, null, flyout ), GalleryAction( ModifyStyleCommand, UiText.ManageStyles, null, flyout ),
            GalleryAction( "clear-formatting", UiText.RibbonClearFormatting, null, flyout ) ) );
        return new ScrollViewer
        {
            Content = panel,
            MaxHeight = StudioLayout.Number( "Ribbon.GalleryWidth" )
        };
    }

    private Control BuildDesignGallery()
    {
        RefreshDesignGallery();
        return _designGallery;
    }

    private IReadOnlyList<BookTheme> DesignCatalog() => Session.Project.After is { } book ? BookThemes.Catalog( book ) : BookThemes.Presets;

    private void RefreshDesignGallery()
    {
        var current = Session.Project.After;
        var themes = DesignCatalog();
        // A committed edit replaces the revision object; the selection survives while the new revision still has that design.
        if ( !ReferenceEquals( _designBook, current ) )
        {
            _candidateDesign = themes.Any( theme => theme.Id == _candidateDesign ) ? _candidateDesign : null;
            _designBook = current;
        }

        var cards = Row( [ .. themes.Select( theme => ( Control ) DesignCard( theme ) ) ] );
        _designGallery.Content = RibbonGallery.Create( cards,
            UiText.RibbonMoreThemes,
            flyout =>
        {
            var grid = new WrapPanel
            {
                MaxWidth = StudioLayout.Number( "Ribbon.GalleryWidth" )
            };
            foreach ( var theme in themes )
            {
                grid.Children.Add( DesignCard( theme, flyout ) );
            }
            return Column( grid,
                Row( GalleryAction( "new-book-design", UiText.RibbonNewTheme, null, flyout ),
                    GalleryAction( "import-book-design", UiText.RibbonImportTheme, null, flyout ),
                    GalleryAction( "export-book-design", UiText.RibbonExportTheme, null, flyout ) ) );
        },
            ClearGalleryPreview );
    }

    private Button DesignCard( BookTheme theme, Flyout? flyout = null )
    {
        var name = BookThemes.DisplayName( theme );
        var button = GalleryAction( "apply-design:" + theme.Id, name, Column( DesignDefinitionDialog.PageSample( theme, true ), Text( name ) ), flyout );
        button.IsEnabled = Mockup || RevisionUnavailable() is null;
        button.Classes.Set( "selected", _candidateDesign == theme.Id );
        var menu = new ContextMenu();
        foreach ( var ( id, label ) in new[]
        {
            ( "edit-book-design", UiText.RibbonEditTheme ), ( "duplicate-book-design", UiText.DuplicateStyle ),
            ( "rename-book-design", UiText.RibbonRename ), ( "delete-book-design", UiText.RibbonDelete )
        } )
        {
            var item = new MenuItem
            {
                Header = label,
                IsEnabled = RevisionUnavailable() is null && ( id != "delete-book-design" || !BookThemes.IsPreset( theme ) )
            };
            item.Click += async ( _, _ ) =>
            {
                ClearGalleryPreview();
                _candidateDesign = theme.Id;
                flyout?.Hide();
                await ExecuteAsync( id );
            };
            menu.Items.Add( item );
        }
        button.ContextMenu = menu;
        PreviewOn( button, () => PreviewDesign( theme ) );
        return button;
    }

    private void PreviewDesign( BookTheme theme )
    {
        var body = theme.Styles.FirstOrDefault( style => style.Id == BookStyles.BodyId ) ?? theme.Styles[ 0 ];
        var pane = Views[ BookSide.Revision ];
        if ( pane.DesignFlow is { } flow && StylePresentation.Brush( body.Properties.GetValueOrDefault( CssProperties.BackgroundColor ) ) is { } paper )
        {
            PreviewValue( flow, DocumentFlowPanel.PaperProperty, paper );
        }
        foreach ( var ( element, display ) in pane.VisibleDesignText() )
        {
            var definition = theme.Styles.FirstOrDefault( style => element.ClassList.Contains( style.ClassName ) )
                ?? theme.Styles.FirstOrDefault( style => style.Tag == element.LocalName ) ?? body;
            PreviewText( display, definition.Properties );
        }
    }

    private static readonly ( string Name, string[] Colors )[] BookPalettes =
    [
        ( nameof( UiText.BookPaletteOffice ), [ "#ffffff", "#242a31", "#234e78", "#147c91", "#255da5" ] ),
        ( nameof( UiText.BookPaletteClassicInk ), [ "#faf5e8", "#3c3028", "#654535", "#9a613e", "#81542f" ] ),
        ( nameof( UiText.BookPaletteSlate ), [ "#f3f5f8", "#263340", "#344e69", "#567b98", "#265c92" ] ),
        ( nameof( UiText.BookPaletteForest ), [ "#f7faf5", "#273a2c", "#285e42", "#5a8050", "#216b57" ] ),
        ( nameof( UiText.BookPaletteBurgundy ), [ "#fffaf8", "#38262b", "#78394d", "#a35f70", "#923951" ] ),
        ( nameof( UiText.BookPaletteMonochrome ), [ "#ffffff", "#242424", "#181818", "#626262", "#424242" ] ),
        ( nameof( UiText.BookPaletteOcean ), [ "#f1f8fa", "#173847", "#205e78", "#3b889c", "#176c91" ] ),
        ( nameof( UiText.BookPaletteSandstone ), [ "#f7edda", "#493d2f", "#765329", "#a17040", "#82531c" ] )
    ];

    private Control BookColorsGallery()
    {
        var list = new StackPanel();
        var flyout = new Flyout
        {
            Content = list
        };
        foreach ( var ( key, colors ) in BookPalettes )
        {
            var title = UiText.Resources.GetString( key )!;
            var swatches = Row( [ .. colors.Select( color => ( Control ) new Border
            {
                Background = Brush.Parse( color ), Classes = { "studio-palette-sample" }
            } ) ] );
            var button = GalleryAction( BookColorsPrefix + key, title, Row( Text( title ), swatches ), flyout );
            PreviewOn( button,
                () =>
            {
                if ( Views[ BookSide.Revision ].DesignFlow is { } flow )
                {
                    var brushes = colors.Select( color => ( IBrush ) Brush.Parse( color ) ).ToArray();
                    PreviewValue( flow, DocumentFlowPanel.PaperProperty, brushes[ 0 ] );
                    PreviewValue( flow, DocumentFlowPanel.ChangeAccentProperty, brushes[ 3 ] );
                    foreach ( var ( element, text ) in Views[ BookSide.Revision ].VisibleDesignText() )
                    {
                        var ink = HtmlGrammar.Headings.Contains( element.LocalName ) ? brushes[ 2 ] : brushes[ 1 ];
                        PreviewValue( text, TextBlock.ForegroundProperty, ink );
                        if ( element.QuerySelector( HtmlTags.Anchor ) is not null && text.Inlines is { } inlines )
                        {
                            foreach ( var inline in inlines.OfType<Avalonia.Controls.Documents.Run>().Where( run => run.TextDecorations == TextDecorations.Underline ) )
                            {
                                PreviewValue( inline, Avalonia.Controls.Documents.TextElement.ForegroundProperty, brushes[ 4 ] );
                            }
                        }
                    }
                }
            } );
            list.Children.Add( button );
        }
        list.Children.Add( GalleryAction( "edit-book-palette", UiText.RibbonCustomizeColors, null, flyout ) );
        list.Children.Add( GalleryAction( "use-design-colors", UiText.RibbonUseDesignColors, null, flyout ) );
        flyout.Opening += ( _, _ ) =>
        {
            foreach ( var button in list.Children.OfType<Button>() )
            {
                button.IsEnabled = CommandUnavailable( ( string ) button.Tag! ) is null;
            }
        };
        flyout.Closed += ( _, _ ) => ClearGalleryPreview();
        return GalleryTrigger( UiText.RibbonColors, "text-color", flyout );
    }
}
