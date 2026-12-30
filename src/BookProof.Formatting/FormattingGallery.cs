using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Layout;
using Vipl.BookProof.UI.Diagnostics;

namespace Vipl.BookProof.Formatting;

/// <summary>Routes gallery actions through the shared command system and supplies the active document views.</summary>
public interface IFormattingGalleryHost
{
    EditingSession Session { get; }
    ParagraphSelection? StyleSelection { get; }
    string SelectedStyleId { get; }
    DocumentViews Views { get; }
    bool CanChangeDesign { get; }

    bool Available( string command );

    Task RunAsync( string command );

    void RefreshDesignCommands();

    bool CanApplyStyle { get; }

    Button StyleButton( string id, string title );

    void TrackStyleItem( string id, MenuItem item );

    void UntrackStyleControl( string id, Control control );

    IEnumerable<( string Id, string Title )> DesignActions { get; }

    Button ListAction( string id, string title, string icon, Flyout flyout );

    Control Strip( Control cards, double cardWidth, string title, Func<Flyout, Control> expand, Action cancel, bool quick = false );
}

/// <summary>Shows styles, themes and palettes and reverts transient formatting on focus or pointer departure.</summary>
public sealed partial class FormattingGallery( IFormattingGalleryHost host, BookDesignWorkflows designs, EventWork events )
{
    private const string StyleSpecimen = "AaBbCc";
    private const string HeadingStyleSpecimen = "AaBb";
    private const double StyleSpecimenBasisSize = 14;
    private const double StyleSpecimenMinimumSize = 12;
    private const double StyleSpecimenMaximumSize = 21;

    private readonly List<IDisposable> _galleryPreview = [];
    private Button? _previewOwner;
    private readonly ContentControl _designGallery = new();
    // The window is built anew for another interface language, and this gallery with it.
    private readonly Lazy<double> _styleCardWidth = new( () => GalleryCards.Width( BookStyles.Defaults.Select( BookStyles.DisplayName ), StudioLayout.Number( "StyleGallery.Card.NameFontSize" ) ) );
    private readonly Lazy<double> _designCardWidth = new( () => GalleryCards.Width( BookThemes.Presets.Select( BookThemes.DisplayName ) ) );

    public string? CandidateDesign { get; set; }

    private Book? _designBook;

    public void ClearPreview()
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
            ClearPreview();
            _previewOwner = button;
            show();
        }

        void End()
        {
            if ( _previewOwner == button )
            {
                ClearPreview();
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

    private void AttachStylePreview( Button button, NamedStyle style ) => PreviewOn( button, () => PreviewStyle( style ) );

    private void PreviewStyle( NamedStyle style )
    {
        if ( host.StyleSelection is not { Side: BookSide.Revision } selection || !host.Views[ selection.Side ].TryGetDesignBlock( ( selection.Path, selection.Index ), out var block ) )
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
            IsEnabled = host.Available( id ),
            Classes = { StudioClasses.StyleCard }
        };
        Describe( button, title );
        button.Click += ( _, _ ) => events.Start( async () =>
        {
            ClearPreview();
            flyout?.Hide();
            await host.RunAsync( id );
        } );
        return button;
    }

    /// <summary>The most columns of whole cards in an expanded gallery; character styles are few and take wider cards.</summary>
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
        // In a narrow window the hint takes more lines instead of pushing the button out of the panel.
        var hint = WrappedText( FormattingText.GalleryHoverHint );
        hint.Classes.Add( StudioClasses.Muted );
        hint.HorizontalAlignment = HorizontalAlignment.Right;
        hint.VerticalAlignment = VerticalAlignment.Center;
        return new StackPanel
        {
            Width = StudioLayout.GalleryWidth( StudioLayout.Number( "StyleGallery.Expanded.Width" ), StudioLayout.Number( "StyleGallery.Expanded.WindowInset" ), flyout.Target ),
            Classes = { StudioClasses.GalleryPanel },
            Children =
            {
                new Grid
                {
                    ColumnDefinitions = new( "Auto,*,Auto" ),
                    Classes = { StudioClasses.GalleryHeader },
                    Children =
                    {
                        Text( title, StudioClasses.Strong ), At( hint, 0, 1 ), At( collapse, 0, 2 )
                    }
                }
            }
        };
    }

    private static void GallerySection( StackPanel panel, string caption, int columns, double cardWidth, IEnumerable<Control> cards )
    {
        var grid = new UniformGrid
        {
            Columns = GalleryCards.Columns( columns, panel.Width, cardWidth ),
            Classes = { StudioClasses.GalleryGrid }
        };
        grid.Children.AddRange( cards );
        panel.Children.Add( Text( caption, StudioClasses.GallerySection ) );
        panel.Children.Add( grid );
    }

    private ScrollViewer GalleryWithActions( StackPanel panel, Flyout flyout, params ( string Id, string Title, string Icon )[] actions )
    {
        var list = new StackPanel();
        list.Children.AddRange( actions.Select( action => host.ListAction( action.Id, action.Title, action.Icon, flyout ) ) );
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
        var panel = GalleryPanel( FormattingText.Styles, flyout );
        foreach ( var group in styles.GroupBy( style => style.Tag is null || HtmlGrammar.StyleBlocks.Contains( style.Tag ) ) )
        {
            GallerySection( panel,
                group.Key ? FormattingText.ParagraphStyles : FormattingText.CharacterStyles,
                group.Key ? GalleryColumns : CharacterStyleColumns,
                _styleCardWidth.Value,
                group.Select( style => ExpandedStyleCard( style, flyout ) ) );
        }

        return GalleryWithActions( panel,
            flyout,
            ( StyleCommands.New, FormattingText.CreateAStyle, "plus" ),
            ( "style-from-selection", FormattingText.CreateStyleFromSelection, "new-document" ),
            ( "update-style-from-selection", FormattingText.UpdateStyleFromSelection, "refresh" ),
            ( StyleCommands.Modify, FormattingText.ManageStyles, "layers" ),
            ( "clear-formatting", FormattingText.RibbonClearFormatting, "clear-formatting" ) );
    }

    private Button ExpandedStyleCard( NamedStyle style, Flyout flyout )
    {
        var button = GalleryAction( StyleCommands.SelectPrefix + style.Id, BookStyles.DisplayName( style ), StyleCardContent( style ), flyout );
        button.Classes.Set( StudioClasses.Selected, host.SelectedStyleId == style.Id );
        var menu = new ContextMenu();
        foreach ( var definition in StyleActions( style ).Skip( 1 ) )
        {
            var item = new MenuItem
            {
                Header = definition.Title,
                IsEnabled = host.Available( definition.Id )
            };
            item.Click += ( _, _ ) => events.Start( async () =>
            {
                flyout.Hide();
                await host.RunAsync( definition.Id );
            } );
            menu.Items.Add( item );
        }
        button.ContextMenu = menu;
        AttachStylePreview( button, style );
        return button;
    }

    public ContentControl BuildDesignGallery()
    {
        RefreshDesignGallery();
        return _designGallery;
    }

    public void RefreshDesignGallery()
    {
        var current = host.Session.Project.After;
        var themes = designs.Catalog();
        // A committed edit replaces the revision object; the selection survives while the new revision still has that design.
        if ( !ReferenceEquals( _designBook, current ) )
        {
            CandidateDesign = themes.Any( theme => theme.Id == CandidateDesign ) ? CandidateDesign : null;
            _designBook = current;
        }

        host.RefreshDesignCommands();
        var cards = Row( [ .. themes.Select( Control ( theme ) => DesignCard( theme ) ) ] );
        cards.Classes.Add( StudioClasses.DesignGallery );
        GalleryCards.Resize( cards, _designCardWidth.Value );
        _designGallery.Content = host.Strip( cards,
            _designCardWidth.Value,
            FormattingText.RibbonMoreThemes,
            flyout =>
        {
            var panel = GalleryPanel( FormattingText.RibbonBookDesign, flyout );
            GallerySection( panel, FormattingText.RibbonBookDesigns, GalleryColumns, _designCardWidth.Value, themes.Select( theme => DesignCard( theme, flyout ) ) );
            return GalleryWithActions( panel,
                flyout,
                ( BookDesignCommands.New, FormattingText.CreateBookDesign, "plus" ),
                ( BookDesignCommands.Import, FormattingText.BrowseForThemes, "folder" ),
                ( BookDesignCommands.Export, FormattingText.SaveDesignAsTheme, "save" ) );
        },
            ClearPreview );
    }

    private Button DesignCard( BookTheme theme, Flyout? flyout = null )
    {
        var name = BookThemes.DisplayName( theme );
        var current = CandidateDesign == theme.Id;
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
        var button = GalleryAction( BookDesignCommands.ApplyPrefix + theme.Id, name, Column( sample, Text( name ) ), flyout );
        button.IsEnabled = host.CanChangeDesign;
        button.Classes.Add( StudioClasses.DesignCard );
        button.Classes.Set( StudioClasses.Selected, current );
        var menu = new ContextMenu();
        foreach ( var ( id, label ) in host.DesignActions )
        {
            var item = new MenuItem
            {
                Header = label,
                IsEnabled = host.CanChangeDesign && ( id != BookDesignCommands.Delete || !BookThemes.IsPreset( theme ) )
            };
            item.Click += ( _, _ ) => events.Start( async () =>
            {
                ClearPreview();
                CandidateDesign = theme.Id;
                host.RefreshDesignCommands();
                flyout?.Hide();
                await host.RunAsync( id );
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
        var pane = host.Views[ BookSide.Revision ];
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

    public Button BookColorsGallery()
    {
        var list = new StackPanel();
        var flyout = new Flyout
        {
            Content = list
        };
        foreach ( var preset in BookColorPresets.All )
        {
            var title = preset.Name;
            var colors = preset.Colors;
            var swatches = Row( [ .. colors.Select( Control ( color ) => new Border
            {
                Background = Brush.Parse( color ), Classes = { StudioClasses.PaletteSample }
            } ) ] );
            var button = GalleryAction( BookDesignCommands.ColorsPrefix + preset.Key, title, Row( Text( title ), swatches ), flyout );
            PreviewOn( button,
                () =>
            {
                if ( host.Views[ BookSide.Revision ].DesignFlow is not { } flow )
                    return;
                var brushes = colors.Select( Brush.Parse ).ToArray();
                PreviewValue( flow, DocumentFlowPanel.PaperProperty, brushes[ 0 ] );
                PreviewValue( flow, DocumentFlowPanel.ChangeAccentProperty, brushes[ 3 ] );
                foreach ( var ( element, text ) in host.Views[ BookSide.Revision ].VisibleDesignText() )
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
        list.Children.Add( GalleryAction( BookDesignCommands.Palette, FormattingText.RibbonCustomizeColors, null, flyout ) );
        list.Children.Add( GalleryAction( BookDesignCommands.DesignColors, FormattingText.RibbonUseDesignColors, null, flyout ) );
        flyout.Opening += ( _, _ ) =>
        {
            foreach ( var button in list.Children.OfType<Button>() )
            {
                button.IsEnabled = host.Available( ( string ) button.Tag! );
            }
        };
        flyout.Closed += ( _, _ ) => ClearPreview();
        return GalleryTrigger( FormattingText.RibbonColors, "text-color", flyout );
    }

    /// <summary>The specimen above the style's name, as every gallery card shows it.</summary>
    public static StackPanel StyleCardContent( NamedStyle style ) => new()
    {
        Classes = { StudioClasses.StyleCardContent },
        Children =
        {
            StyleSpecimenText( style ),
            new TextBlock
            {
                Text = BookStyles.DisplayName( style ),
                Classes = { StudioClasses.StyleCardName }
            }
        }
    };

    public static TextBlock StyleSpecimenText( NamedStyle style )
    {
        var properties = style.Properties;
        var size = StylePresentation.Length( properties.GetValueOrDefault( CssProperties.FontSize ), StyleSpecimenBasisSize );
        return new TextBlock
        {
            Text = style.Tag is { } tag && HtmlGrammar.Headings.Contains( tag ) ? HeadingStyleSpecimen : StyleSpecimen,
            FontFamily = StylePresentation.Font( properties.GetValueOrDefault( CssProperties.FontFamily ) ),
            FontSize = Math.Clamp( size, StyleSpecimenMinimumSize, StyleSpecimenMaximumSize ),
            FontWeight = StylePresentation.Weight( properties.GetValueOrDefault( CssProperties.FontWeight ) ),
            FontStyle = StylePresentation.Slant( properties.GetValueOrDefault( CssProperties.FontStyle ) )
        };
    }

    private static Button GalleryTrigger( string label, string icon, Flyout flyout )
    {
        var trigger = new Button
        {
            Content = Row( Glyph( icon ), ChromeText( label ), Glyph( "chevron-down" ) ),
            Flyout = flyout,
            Classes = { StudioClasses.Command, StudioClasses.RibbonSmall }
        };
        Describe( trigger, label );
        return trigger;
    }
}
