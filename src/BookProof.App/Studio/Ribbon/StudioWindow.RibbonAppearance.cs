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
                Classes = { StudioClasses.GalleryCheck }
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
            button.Classes.AddRange( [ StudioClasses.StyleCard, StudioClasses.ThemeTile ] );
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
                tile.Classes.Set( StudioClasses.Selected, chosen );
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
            Classes = { StudioClasses.ThemeMiniature },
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
                Classes = { StudioClasses.Prefixes.ThemeMiniatureKind + kind }
            };
            part.Bind( Border.BackgroundProperty, part.GetResourceObservable( brush ) );
            return part;
        }
    }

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
            Content = Row( ChromeText( label, StudioClasses.Muted ), new Border
            {
                Child = Row( value, Glyph( "chevron-down" ) ),
                Classes = { StudioClasses.ChoiceValue }
            } ),
            Flyout = flyout,
            Classes =
            {
                StudioClasses.Command, StudioClasses.RibbonSmall, StudioClasses.Markers.ChoiceTrigger
            }
        };
        Describe( trigger, label );
        _choiceValueUpdates.Add( () => value.Text = current() );
        flyout.Closed += ( _, _ ) => value.Text = current();
        return trigger;
    }

    private void RegisterRibbonAppearance()
    {
        foreach ( var ( id, scheme ) in ReadingFields.Schemes )
        {
            _commandRouter.Register( id, () => ChooseReadingAsync( _runtime.Reading.Current with
            {
                Scheme = scheme
            } ) );
        }
        _commandRouter.Register( "reading-settings",
            async () =>
        {
            if ( await Dialogs.ReadingAsync( this, _runtime.Reading.Current, State.PresentationFor( State.ActiveSide ) ) is { } choice )
            {
                await ChooseReadingAsync( choice );
            }
        } );
    }

    private async Task ChooseReadingAsync( ReadingPreferences reading )
    {
        _runtime.Reading.Choose( reading );
        await RefreshAfterStructureChangeAsync();
    }

    private void RegisterColorCommands()
    {
        _commandRouter.Register( "color-default", () => ApplyCharacterStyleAsync( "color-default", CssProperties.Color, "inherit" ), InlineFormattingUnavailable );
        _commandRouter.Register( [ "custom-text-color", "custom-highlight" ],
            async id =>
        {
            var target = Selections.Capture();
            if ( await Dialogs.ColorAsync( this ) is { } color && CurrentContentSelection( target ) )
            {
                await ApplyCharacterStyleAsync( id, id == "custom-highlight" ? CssProperties.BackgroundColor : CssProperties.Color, color );
            }
        },
            _ => InlineFormattingUnavailable() );
    }
}
