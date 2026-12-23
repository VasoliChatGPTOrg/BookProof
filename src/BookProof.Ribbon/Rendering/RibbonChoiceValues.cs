using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Vipl.BookProof.UI.Controls;
using Vipl.BookProof.UI.Themes;
using static Vipl.BookProof.UI.Controls.StudioControls;

namespace Vipl.BookProof.Ribbon.Rendering;

/// <summary>One window's gallery triggers and the current choice displayed in each of them.</summary>
public sealed class RibbonChoiceValues
{
    public Button Appearance( string title, Func<AppearancePreference, string> caption, Func<AppearancePreference> current,
        Func<string, string, Button> commandButton )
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
            var label = caption( preference );
            var button = commandButton( command, label );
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
        return Trigger( title, flyout, () => caption( current() ) );

        void ShowChosen()
        {
            foreach ( var ( preference, tile, mark ) in marks )
            {
                var chosen = preference == current();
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

    public void OnRefresh( Action update ) => _choiceValueUpdates.Add( update );

    /// <summary>Shows the value in use in every labelled choice of the ribbon.</summary>
    public void Refresh()
    {
        foreach ( var update in _choiceValueUpdates )
        {
            update();
        }
    }

    /// <summary>
    /// A choice of the ribbon that shows its current value like a drop-down list and opens the alternatives. A label that is not shown still names it.
    /// </summary>
    public Button Trigger( string label, FlyoutBase flyout, Func<string> current, bool showLabel = true )
    {
        var value = ChromeText( current() );
        var list = new Border
        {
            Child = Row( value, Glyph( "chevron-down" ) ),
            Classes = { StudioClasses.ChoiceValue }
        };
        var trigger = new Button
        {
            Content = showLabel ? Row( ChromeText( label, StudioClasses.Muted ), list ) : list,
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
}
