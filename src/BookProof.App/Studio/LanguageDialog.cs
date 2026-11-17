using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using BookProof.Core;

namespace BookProof.App;

internal sealed class LanguageDialog:StudioDialog
{
    internal LanguageDialog( string path, SourceLanguageTarget target, bool canSet )
    {
        Name = "StudioLanguageDialog";
        Title = target.Document ? "Current HTML document language":"Element language";
        Width = 540;
        Height = 460;
        MinWidth = 440;
        MinHeight = 380;
        var current = target.Language ?? target.XmlLanguage;
        var initial = current == null ? LanguageMode.Inherit:current.Length == 0 ? LanguageMode.Unknown:LanguageMode.Tag;
        var setting = Register( "LanguageMode", new ComboBox
        {
            ItemsSource = new[ ]
            {
                "Language tag",
                "Inherit from parent",
                "Unknown language (empty attributes)"
            },
            SelectedIndex = ( int ) initial,
            HorizontalAlignment = HorizontalAlignment.Stretch
        }, "Language setting" );
        var tag = Register( "LanguageTag", new TextBox
        {
            Text = current ?? "",
            PlaceholderText = "sr-Latn, sr-Cyrl, en-GB, …"
        }, "BCP 47 language tag" );
        var summary = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Classes =
            {
                "studio-muted"
            }
        };
        var error = Register( "LanguageError", new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            IsVisible = false,
            Classes =
            {
                "studio-file-error"
            }
        }, "Language validation error" );
        var shortcuts = StudioControls.Row( );
        foreach ( var ( label, value ) in new[ ]
        {
            ( "Serbian (Latin)", "sr-Latn" ),
            ( "Serbian (Cyrillic)", "sr-Cyrl" )
        } )
        {
            var button = new Button
            {
                Content = label
            };
            button.Click += ( _, _ )=>
            {
                setting.SelectedIndex = 0;
                tag.Text = value;
            };
            shortcuts.Children.Add( button );
        }
        void Refresh( )
        {
            var mode = ( LanguageMode ) setting.SelectedIndex;
            tag.IsEnabled = mode == LanguageMode.Tag;
            error.IsVisible = false;
            summary.Text = mode == LanguageMode.Inherit ? "Remove this target's language attributes and use its inherited language.":mode == LanguageMode.Unknown ? "Set both language attributes to empty, explicitly marking this target's language as unknown.":"Set both lang and xml:lang on this target. Language tag casing is normalized.";
        }
        setting.SelectionChanged += ( _, _ )=>Refresh( );
        tag.PropertyChanged += ( _, args )=>
        {
            if ( args.Property == TextBox.TextProperty )
            {
                error.IsVisible = false;
            }
        };
        Refresh( );
        var apply = Register( "LanguageApply", new Button
        {
            Content = "Apply to target",
            IsDefault = true,
            Classes =
            {
                "studio-primary"
            }
        }, "Apply language to target" );
        var cancel = CancelButton( );
        apply.Click += ( _, _ )=>
        {
            try
            {
                var mode = ( LanguageMode ) setting.SelectedIndex;
                if ( ! Enum.IsDefined( mode ) )
                {
                    throw new InvalidDataException( "Choose a language setting." );
                }

                if ( mode != LanguageMode.Inherit && ! canSet )
                {
                    throw new InvalidDataException( "The active profile does not permit language attributes here. Inherit can remove them." );
                }

                Close( new LanguageSetting( mode, mode == LanguageMode.Tag ? BookProof.Core.LanguageTag.Normalize( ( tag.Text ?? "" ).Trim( ) ):null ) );
            }
            catch ( InvalidDataException ex )
            {
                error.Text = ex.Message;
                error.IsVisible = true;
                UpdateLayout( );
                error.BringIntoView( );
                tag.Focus( );
            }
        };
        var targetLabel = new TextBlock
        {
            Text = ( target.Document ? "Current HTML file":"Element <" + target.Name + ">" ) + ( target.Id == null ? "":" #" + target.Id ) + $" · source {target.Line}:{target.Column}",
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        Describe( targetLabel, targetLabel.Text );
        var file = new TextBlock
        {
            Text = path,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Classes =
            {
                "studio-muted"
            }
        };
        Describe( file, path );
        var inherited = new TextBlock
        {
            Text = "Inherited XHTML language: " + ( target.InheritedLanguage == null ? "none declared":target.InheritedLanguage.Length == 0 ? "unknown":target.InheritedLanguage ),
            TextWrapping = TextWrapping.Wrap,
            Classes =
            {
                "studio-muted"
            }
        };
        var fields = new StackPanel
        {
            Margin = new Thickness( 24, 18 ),
            Spacing = 10,
            Children =
            {
                file,
                targetLabel,
                new TextBlock
                {
                    Text = "Applies to this target and its descendants in this file. EPUB package language and other files remain unchanged.",
                    TextWrapping = TextWrapping.Wrap
                },
                inherited,
                setting,
                tag,
                shortcuts,
                summary,
                error
            }
        };
        if ( target.Language != null && target.XmlLanguage != null && ! target.Language.Equals( target.XmlLanguage, StringComparison.OrdinalIgnoreCase ) )
        {
            fields.Children.Insert( 3, new TextBlock
            {
                Text = "Existing lang and xml:lang disagree; applying a tag sets both to the chosen value.",
                TextWrapping = TextWrapping.Wrap,
                Classes =
                {
                    "studio-file-error"
                }
            } );
        }

        var actions = StudioControls.Row( cancel, apply );
        actions.Margin = new Thickness( 24, 8, 24, 20 );
        actions.HorizontalAlignment = HorizontalAlignment.Right;
        Grid.SetRow( actions, 1 );
        Content = new Grid
        {
            RowDefinitions = new( "*,Auto" ),
            Children =
            {
                new ScrollViewer
                {
                    Content = fields
                },
                actions
            }
        };
    }
}
