using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Styling;

namespace BookProof.App;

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
        foreach ( var ( command, preference ) in StudioThemes.Choices )
        {
            var label = UiText.Caption( preference );
            var button = Cmd( command, label );
            var sample = new Border
            {
                Classes = { "studio-palette-sample" },
                Child = Text( label )
            };
            sample.Bind( Border.BackgroundProperty, sample.GetResourceObservable( "Studio.Selection" ) );
            var scope = new ThemeVariantScope
            {
                RequestedThemeVariant = StudioThemes.Variant( preference, null ),
                Child = sample
            };
            button.Content = scope;
            button.Click += ( _, _ ) => flyout.Hide();
            tiles.Children.Add( button );
        }
        return ChoiceTrigger( UiText.ApplicationTheme, flyout, () => UiText.Caption( StudioAppearance.Current ) );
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
        _commandRouter.Register( "reading-settings", async () =>
        {
            if ( await Dialogs.ReadingAsync( this, _runtime.Reading.Current ) is { } choice )
            {
                await ChooseReadingAsync( choice );
            }
        } );
    }

    private async Task ChooseReadingAsync( ReadingPreferences reading )
    {
        _runtime.Reading.Choose( reading );
        await RefreshLiveAsync();
    }

    private void RegisterColorCommands()
    {
        _commandRouter.Register( "color-default", () => ApplyCharacterStyleAsync( "color-default", CssProperties.Color, "inherit" ), InlineFormattingUnavailable );
        _commandRouter.Register( [ "custom-text-color", "custom-highlight" ],
            async id =>
        {
            var target = CaptureContentSelection();
            if ( await Dialogs.ColorAsync( this ) is { } color && CurrentContentSelection( target ) )
            {
                await ApplyCharacterStyleAsync( id, id == "custom-highlight" ? CssProperties.BackgroundColor : CssProperties.Color, color );
            }
        },
            _ => InlineFormattingUnavailable() );
    }
}
