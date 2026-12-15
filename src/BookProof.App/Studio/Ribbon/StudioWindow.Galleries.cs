using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Input;
using Vipl.BookProof.App.Shell.Ribbon;
using Vipl.BookProof.Formatting;
using Vipl.BookProof.Formatting.Localization;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private readonly List<IDisposable> _galleryPreview = [];
    private Button? _previewOwner;
    // The block choice names each element as a reader knows it; the command still receives the tag.
    private readonly ComboBox _homeBlock = new()
    {
        ItemsSource = HtmlGrammar.StyleBlocks,
        ItemTemplate = new FuncDataTemplate<string>( ( tag, _ ) => ChromeText( BlockCaption( tag ) ) ),
        Classes = { StudioClasses.Choice, StudioClasses.BlockChoice }
    };

    private static string BlockCaption( string? tag )
    {
        if ( tag is null or HtmlTags.Paragraph )
            return UiText.Paragraph;
        var style = BookStyles.Defaults.FirstOrDefault( candidate => candidate.Id == BookStyles.DefaultIdFor( tag ) );
        return style is null ? tag : BookStyles.DisplayName( style );
    }

    private readonly ContentControl _designGallery = new();
    private string? _candidateDesign;
    private Book? _designBook;

    private ComboBox RibbonBlockChoice()
    {
        Describe( _homeBlock, UiText.ChangeParagraphTag );
        _homeBlock.SelectionChanged += ( _, _ ) =>
        {
            if ( !_showingParagraphTag.Suppressed && _homeBlock.SelectedItem is string tag )
            {
                _homeBlock.AfterDropDownCloses( () => StartCommand( ParagraphTagPrefix + tag ) );
            }
        };
        return _homeBlock;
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
        button.PointerEntered += ( _, _ ) => Begin();
        button.GotFocus += ( _, _ ) => Begin();
        button.PointerExited += ( _, _ ) => End();
        button.LostFocus += ( _, _ ) => End();
        // Escape leaves the candidate without choosing it; a flyout still receives the key and closes.
        button.KeyDown += ( _, e ) =>
        {
            if ( e.Key == Key.Escape )
            {
                End();
            }
        };
        button.DetachedFromVisualTree += ( _, _ ) => End();
        return;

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
            IsEnabled = CommandUnavailable( id ) is null,
            Classes = { StudioClasses.StyleCard }
        };
        Describe( button, title );
        button.Click += ( _, _ ) => Events.Start( async () =>
        {
            ClearGalleryPreview();
            flyout?.Hide();
            await ExecuteAsync( id );
        } );
        return button;
    }

    /// <summary>Columns of whole cards in an expanded gallery; character styles are few and take wider cards.</summary>
    private const int GalleryColumns = 5, CharacterStyleColumns = 3;

    /// <summary>
    /// The frame of an expanded gallery: a titled panel over the strip with the preview hint and a collapse button.
    /// Sections of whole cards and a list of actions follow it.
    /// </summary>
    private static StackPanel GalleryPanel( string title, Flyout flyout )
    {
        var collapse = new Button
        {
            Content = Glyph( "chevron-up" ),
            Classes = { StudioClasses.Command, StudioClasses.IconCommand }
        };
        Describe( collapse, FormattingText.CollapseGallery );
        collapse.Click += ( _, _ ) => flyout.Hide();
        return new StackPanel
        {
            Classes = { StudioClasses.GalleryPanel },
            Children =
            {
                new Grid
                {
                    ColumnDefinitions = new( "*,Auto,Auto" ),
                    Classes = { StudioClasses.GalleryHeader },
                    Children =
                    {
                        Text( title, StudioClasses.Strong ), At( Text( FormattingText.GalleryHoverHint, StudioClasses.Muted ), 0, 1 ), At( collapse, 0, 2 )
                    }
                }
            }
        };
    }

    private static void GallerySection( StackPanel panel, string caption, int columns, IEnumerable<Control> cards )
    {
        var grid = new UniformGrid
        {
            Columns = columns,
            Classes = { StudioClasses.GalleryGrid }
        };
        grid.Children.AddRange( cards );
        panel.Children.Add( Text( caption, StudioClasses.GallerySection ) );
        panel.Children.Add( grid );
    }

    private ScrollViewer GalleryWithActions( StackPanel panel, Flyout flyout, params ( string Id, string Title, string Icon )[] actions )
    {
        var list = new StackPanel();
        list.Children.AddRange( actions.Select( action => GalleryListAction( action.Id, action.Title, action.Icon, flyout ) ) );
        panel.Children.Add( new Border
        {
            Classes = { StudioClasses.GalleryFooter },
            Child = list
        } );
        return new ScrollViewer
        {
            Content = panel,
            Classes = { StudioClasses.GalleryScroll }
        };
    }

    /// <summary>
    /// The expanded style gallery: every style as a whole card, grouped as paragraph and character styles, and the style
    /// actions as a list below. Hovering previews, a click applies and closes.
    /// </summary>
    private ScrollViewer ExpandedStyles( IReadOnlyList<NamedStyle> styles, Flyout flyout )
    {
        var panel = GalleryPanel( UiText.Styles, flyout );
        foreach ( var group in styles.GroupBy( style => style.Tag is null || HtmlGrammar.StyleBlocks.Contains( style.Tag ) ) )
        {
            GallerySection( panel,
                group.Key ? FormattingText.ParagraphStyles : FormattingText.CharacterStyles,
                group.Key ? GalleryColumns : CharacterStyleColumns,
                group.Select( style => ExpandedStyleCard( style, flyout ) ) );
        }

        return GalleryWithActions( panel,
            flyout,
            ( StyleCommands.New, FormattingText.CreateAStyle, "plus" ),
            ( "style-from-selection", FormattingText.CreateStyleFromSelection, "new-document" ),
            ( "update-style-from-selection", FormattingText.UpdateStyleFromSelection, "refresh" ),
            ( StyleCommands.Modify, FormattingText.ManageStyles, "layers" ),
            ( "clear-formatting", UiText.RibbonClearFormatting, "clear-formatting" ) );
    }

    private Button ExpandedStyleCard( NamedStyle style, Flyout flyout )
    {
        var button = GalleryAction( SelectStyleCommand( style.Id ), BookStyles.DisplayName( style ), StyleCardContent( style ), flyout );
        button.Classes.Set( StudioClasses.Selected, _selectedStyleId == style.Id );
        var menu = new ContextMenu();
        foreach ( var definition in NamedStyleCommands( style ).Skip( 1 ) )
        {
            var item = new MenuItem
            {
                Header = definition.Title,
                IsEnabled = CommandUnavailable( definition.Id ) is null
            };
            item.Click += ( _, _ ) => Events.Start( async () =>
            {
                flyout.Hide();
                await ExecuteAsync( definition.Id );
            } );
            menu.Items.Add( item );
        }
        button.ContextMenu = menu;
        PreviewOn( button, () => PreviewStyle( style ) );
        return button;
    }

    /// <summary>An action row of an expanded gallery: its glyph and label, enabled by the command's real availability.</summary>
    private Button GalleryListAction( string id, string title, string icon, Flyout flyout ) =>
        GalleryListAction( id, title, flyout, Row( Glyph( icon ), Text( title ) ) );

    private Button GalleryListAction( string id, string title, Flyout flyout, Control content )
    {
        var button = new Button
        {
            Tag = id,
            Content = content,
            IsEnabled = CommandUnavailable( id ) is null,
            Classes = { StudioClasses.Command, StudioClasses.GalleryListAction }
        };
        Describe( button, title );
        button.Click += ( _, _ ) => Events.Start( async () =>
        {
            ClearGalleryPreview();
            flyout.Hide();
            await ExecuteAsync( id );
        } );
        return button;
    }

    private ContentControl BuildDesignGallery()
    {
        RefreshDesignGallery();
        return _designGallery;
    }

    private ImmutableArray<BookTheme> DesignCatalog() => Session.Project.After is { } book ? BookThemes.Catalog( book ) : BookThemes.Presets;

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

        UpdateCommandAvailability( _bookDesignCommands );
        var cards = Row( [ .. themes.Select( Control ( theme ) => DesignCard( theme ) ) ] );
        cards.Classes.Add( StudioClasses.DesignGallery );
        _designGallery.Content = RibbonGallery.Create( cards,
            FormattingText.RibbonMoreThemes,
            flyout =>
        {
            var panel = GalleryPanel( FormattingText.RibbonBookDesign, flyout );
            GallerySection( panel, FormattingText.RibbonBookDesigns, GalleryColumns, themes.Select( theme => DesignCard( theme, flyout ) ) );
            return GalleryWithActions( panel,
                flyout,
                ( "new-book-design", FormattingText.CreateBookDesign, "plus" ),
                ( "import-book-design", FormattingText.BrowseForThemes, "folder" ),
                ( "export-book-design", FormattingText.SaveDesignAsTheme, "save" ) );
        },
            ClearGalleryPreview );
    }

    private Button DesignCard( BookTheme theme, Flyout? flyout = null )
    {
        var name = BookThemes.DisplayName( theme );
        var current = _candidateDesign == theme.Id;
        // The chosen design carries a check mark over its page sample, as well as the selected card frame.
        var sample = new Panel
        {
            Children =
            {
                DesignDefinitionDialog.PageSample( theme, true ),
                new Border
                {
                    Child = Glyph( "accept", "selected" ),
                    IsVisible = current,
                    Classes = { StudioClasses.GalleryCheck }
                }
            }
        };
        var button = GalleryAction( "apply-design:" + theme.Id, name, Column( sample, Text( name ) ), flyout );
        button.IsEnabled = RevisionUnavailable() is null;
        button.Classes.Add( StudioClasses.DesignCard );
        button.Classes.Set( StudioClasses.Selected, current );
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
            item.Click += ( _, _ ) => Events.Start( async () =>
            {
                ClearGalleryPreview();
                _candidateDesign = theme.Id;
                UpdateCommandAvailability( _bookDesignCommands );
                flyout?.Hide();
                await ExecuteAsync( id );
            } );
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
        ( nameof( FormattingText.BookPaletteOffice ), [ "#ffffff", "#242a31", "#234e78", "#147c91", "#255da5" ] ),
        ( nameof( FormattingText.BookPaletteClassicInk ), [ "#faf5e8", "#3c3028", "#654535", "#9a613e", "#81542f" ] ),
        ( nameof( FormattingText.BookPaletteSlate ), [ "#f3f5f8", "#263340", "#344e69", "#567b98", "#265c92" ] ),
        ( nameof( FormattingText.BookPaletteForest ), [ "#f7faf5", "#273a2c", "#285e42", "#5a8050", "#216b57" ] ),
        ( nameof( FormattingText.BookPaletteBurgundy ), [ "#fffaf8", "#38262b", "#78394d", "#a35f70", "#923951" ] ),
        ( nameof( FormattingText.BookPaletteMonochrome ), [ "#ffffff", "#242424", "#181818", "#626262", "#424242" ] ),
        ( nameof( FormattingText.BookPaletteOcean ), [ "#f1f8fa", "#173847", "#205e78", "#3b889c", "#176c91" ] ),
        ( nameof( FormattingText.BookPaletteSandstone ), [ "#f7edda", "#493d2f", "#765329", "#a17040", "#82531c" ] )
    ];

    private Button BookColorsGallery()
    {
        var list = new StackPanel();
        var flyout = new Flyout
        {
            Content = list
        };
        foreach ( var ( key, colors ) in BookPalettes )
        {
            var title = UiText.Lookup( key );
            var swatches = Row( [ .. colors.Select( Control ( color ) => new Border
            {
                Background = Brush.Parse( color ), Classes = { StudioClasses.PaletteSample }
            } ) ] );
            var button = GalleryAction( BookColorsPrefix + key, title, Row( Text( title ), swatches ), flyout );
            PreviewOn( button,
                () =>
            {
                if ( Views[ BookSide.Revision ].DesignFlow is not { } flow )
                    return;
                var brushes = colors.Select( Brush.Parse ).ToArray();
                PreviewValue( flow, DocumentFlowPanel.PaperProperty, brushes[ 0 ] );
                PreviewValue( flow, DocumentFlowPanel.ChangeAccentProperty, brushes[ 3 ] );
                foreach ( var ( element, text ) in Views[ BookSide.Revision ].VisibleDesignText() )
                {
                    var ink = HtmlGrammar.Headings.Contains( element.LocalName ) ? brushes[ 2 ] : brushes[ 1 ];
                    PreviewValue( text, TextBlock.ForegroundProperty, ink );
                    if ( element.QuerySelector( HtmlTags.Anchor ) is null || text.Inlines is not { } inlines )
                        continue;
                    foreach ( var inline in inlines.OfType<Run>().Where( run => run.TextDecorations == TextDecorations.Underline ) )
                    {
                        PreviewValue( inline, TextElement.ForegroundProperty, brushes[ 4 ] );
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
