using Avalonia.Layout;
using Avalonia.Styling;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private Button AppearanceGallery()
    {
        var tiles = new WrapPanel
        {
            MaxWidth = StudioLayout.Number( "Ribbon.GalleryWidth" )
        };
        var flyout = new Flyout
        {
            Content = tiles
        };
        var marks = new List<( AppearancePreference Preference, Button Tile, Control Mark )>();
        foreach ( var ( command, preference ) in StudioThemes.Choices )
        {
            var label = UiText.Caption( preference );
            var button = Cmd( command, label );
            var mark = new Border
            {
                Child = Glyph( "accept", "selected" ),
                Classes = { "studio-gallery-check" }
            };
            // Each tile is drawn with its own palette: a small window with its title bar, a panel, the page and the accent.
            var scope = new ThemeVariantScope
            {
                RequestedThemeVariant = StudioThemes.Variant( preference, null ),
                Child = new Panel
                {
                    Children = { ThemeMiniature(), mark }
                }
            };
            button.Content = Column( scope, Text( label ) );
            button.Classes.AddRange( [ "studio-style-card", "studio-theme-tile" ] );
            button.Click += ( _, _ ) => flyout.Hide();
            marks.Add( ( preference, button, mark ) );
            tiles.Children.Add( button );
        }

        flyout.Opening += ( _, _ ) => ShowChosen();
        ShowChosen();
        return ChoiceTrigger( UiText.ApplicationTheme, flyout, () => UiText.Caption( StudioAppearance.Current ) );

        void ShowChosen()
        {
            foreach ( var ( preference, tile, mark ) in marks )
            {
                var chosen = preference == StudioAppearance.Current;
                mark.IsVisible = chosen;
                tile.Classes.Set( "selected", chosen );
            }
        }
    }

    /// <summary>A miniature of the workspace in the palette of the theme scope it is placed in.</summary>
    private static Border ThemeMiniature()
    {
        var body = new Grid
        {
            ColumnDefinitions = new( "Auto,*" ),
            Children =
            {
                Part( "Studio.Selection", "panel" ), At( Part( "Studio.Surface", "page" ), 0, 1 )
            }
        };
        var window = new Border
        {
            Classes = { "studio-theme-miniature" },
            Child = new Grid
            {
                RowDefinitions = new( "Auto,Auto,*" ),
                Children =
                {
                    Part( "Studio.Source", "title" ), At( Part( "Studio.Accent", "accent" ), 1 ), At( body, 2 )
                }
            }
        };
        window.Bind( Border.BackgroundProperty, window.GetResourceObservable( "Studio.Canvas" ) );
        window.Bind( Border.BorderBrushProperty, window.GetResourceObservable( "Studio.Border" ) );
        return window;

        static Border Part( string brush, string kind )
        {
            var part = new Border
            {
                Classes = { "studio-theme-miniature-" + kind }
            };
            part.Bind( Border.BackgroundProperty, part.GetResourceObservable( brush ) );
            return part;
        }
    }

    private Button ReadingGallery()
    {
        var panel = new StackPanel();
        var flyout = new Flyout
        {
            Content = panel
        };
        foreach ( var ( id, scheme ) in ReadingSchemes )
        {
            var button = Cmd( id, ReadingCaption( scheme ) );
            button.Click += ( _, _ ) => flyout.Hide();
            panel.Children.Add( button );
        }
        var settings = Cmd( "reading-settings", UiText.ReadingSettings, "settings" );
        settings.Click += ( _, _ ) => flyout.Hide();
        panel.Children.Add( settings );
        return ChoiceTrigger( UiText.RibbonReadingStyle, flyout, () => ReadingCaption( _runtime.Reading.Current.Scheme ) );
    }

    private static readonly ( string Id, ReadingScheme Scheme )[] ReadingSchemes =
    [
        ( "reading-book", ReadingScheme.Book ), ( "reading-light", ReadingScheme.Light ),
        ( "reading-sepia", ReadingScheme.Sepia ), ( "reading-dark", ReadingScheme.Dark )
    ];

    private static string ReadingCaption( ReadingScheme scheme ) => scheme switch
    {
        ReadingScheme.Light => UiText.Light,
        ReadingScheme.Dark => UiText.Dark,
        ReadingScheme.Sepia => UiText.ReadingSepia,
        _ => UiText.FollowBookCss
    };

    private readonly List<Action> _choiceValueUpdates = [];

    /// <summary>Shows the value in use in every labelled choice of the ribbon.</summary>
    private void ShowChoiceValues()
    {
        foreach ( var update in _choiceValueUpdates )
        {
            update();
        }
    }

    /// <summary>
    /// A labelled choice of the ribbon that shows its current value like a drop-down list and opens a gallery of the
    /// alternatives.
    /// </summary>
    private Button ChoiceTrigger( string label, Flyout flyout, Func<string> current )
    {
        var value = ChromeText( current() );
        var trigger = new Button
        {
            Content = Row( ChromeText( label, "muted" ), new Border
            {
                Child = Row( value, Glyph( "chevron-down" ) ),
                Classes = { "studio-choice-value" }
            } ),
            Flyout = flyout,
            Classes = { "studio-command", "studio-ribbon-small", "studio-choice-trigger" }
        };
        Describe( trigger, label );
        _choiceValueUpdates.Add( () => value.Text = current() );
        flyout.Closed += ( _, _ ) => value.Text = current();
        return trigger;
    }

    private static Button GalleryTrigger( string label, string icon, Flyout flyout )
    {
        var trigger = new Button
        {
            Content = Row( Glyph( icon ), ChromeText( label ), Glyph( "chevron-down" ) ),
            Flyout = flyout,
            Classes = { "studio-command", "studio-ribbon-small" }
        };
        Describe( trigger, label );
        return trigger;
    }

    private void RegisterRibbonAppearance()
    {
        _commandRouter.Register( [ "edit-book-palette", "custom-book-colors" ], _ => SaveCustomBookColorsAsync(), _ => RevisionUnavailable() );
        foreach ( var ( id, scheme ) in ReadingSchemes )
        {
            _commandRouter.Register( id, () => ChooseReadingAsync( _runtime.Reading.Current with
            {
                Scheme = scheme
            } ) );
        }
        _commandRouter.Register( "reading-settings",
            async () =>
        {
            if ( await Dialogs.ReadingAsync( this, _runtime.Reading.Current, State.PresentationFor( State.ActiveSide ) ).ConfigureAwait(false) is { } choice )
            {
                await ChooseReadingAsync( choice ).ConfigureAwait(false);
            }
        } );
    }

    private async Task ChooseReadingAsync( ReadingPreferences reading )
    {
        _runtime.Reading.Choose( reading );
        await RefreshLiveAsync().ConfigureAwait(false);
    }

    private void RegisterColorCommands()
    {
        _commandRouter.Register( "color-default", () => ApplyCharacterStyleAsync( "color-default", CssProperties.Color, "inherit" ), InlineFormattingUnavailable );
        _commandRouter.Register( [ "custom-text-color", "custom-highlight" ],
            async id =>
        {
            var target = CaptureContentSelection();
            if ( await Dialogs.ColorAsync( this ).ConfigureAwait(false) is { } color && CurrentContentSelection( target ) )
            {
                await ApplyCharacterStyleAsync( id, id == "custom-highlight" ? CssProperties.BackgroundColor : CssProperties.Color, color ).ConfigureAwait(false);
            }
        },
            _ => InlineFormattingUnavailable() );
    }
}
