using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using BookProof.Core;

namespace BookProof.App;

/// <summary>Edits one reusable named style; the owner commits the result as a book transaction.</summary>
internal sealed class StyleEditorDialog:StudioDialog
{
    private readonly NamedStyle _original;
    private readonly Dictionary<string, TextBox> _values = [ ];
    private readonly TextBox _name, _css;
    private readonly ComboBox _tag;
    private readonly TextBlock _preview, _error;
    private readonly Button _apply;
    internal NamedStyle? Candidate
    {
        get; private set;
    }

    internal StyleEditorDialog( NamedStyle style, bool create = false )
    {
        _original = BookStyles.Copy( style );
        Title = create ? "Create style":"Modify style";
        Width = 960;
        Height = 740;
        MinWidth = 800;
        MinHeight = 640;
        CanResize = true;
        var root = new Grid
        {
            RowDefinitions = new( "Auto,*,Auto" ),
            Margin = new Thickness( 24 ),
            RowSpacing = 16
        };
        root.Children.Add( new StackPanel
        {
            Spacing = 6,
            Children =
            {
                new TextBlock
                {
                    Text = Title,
                    FontSize = 22,
                    FontWeight = FontWeight.SemiBold
                },
                new TextBlock
                {
                    Text = "Update every paragraph using this style. Export uses a reusable CSS class.",
                    TextWrapping = TextWrapping.Wrap,
                    Classes =
                    {
                        "studio-muted"
                    }
                }
            }
        } );
        var form = new StackPanel
        {
            Spacing = 14
        };
        _name = Register( "StyleName", new TextBox
        {
            Text = style.Name
        } );
        _tag = Register( "StyleTag",
new ComboBox
{
    ItemsSource = new[ ]
            {
                "Keep existing tag",
        "p",
        "h1",
        "h2",
        "h3",
        "h4",
        "h5",
        "h6",
        "blockquote"
            },
    SelectedItem = style.Tag ?? "Keep existing tag",
    HorizontalAlignment = HorizontalAlignment.Stretch,
    IsEnabled = create
} );
        ToolTip.SetTip( _tag, "Existing styles keep their semantic tag. Create a new style to choose a different tag." );
        form.Children.Add( Pair( "Name", _name, "Paragraph tag", _tag ) );
        form.Children.Add( Pair( "Font family", Value( "font-family", "Georgia, serif" ), "Size (em, pt, px, %)", Value( "font-size", "1em" ) ) );
        form.Children.Add( Pair( "Weight", Options( "font-weight", "normal", "bold", "400", "500", "600", "700" ), "Font style", Options( "font-style", "normal", "italic", "oblique" ) ) );
        form.Children.Add( Pair( "Text color", Value( "color", "#202020" ), "Highlight", Value( "background-color", "transparent" ) ) );
        form.Children.Add( Pair( "Alignment", Options( "text-align", "left", "center", "right", "justify", "start", "end" ), "Line spacing", Value( "line-height", "1.4" ) ) );
        form.Children.Add( Pair( "Space before", Value( "margin-top", "0em" ), "Space after", Value( "margin-bottom", "0.5em" ) ) );
        form.Children.Add( Pair( "First line indent", Value( "text-indent", "1.25em" ), "Decoration", Options( "text-decoration", "none", "underline", "line-through", "underline line-through" ) ) );
        _preview = Register( "StyleVisualPreview", new TextBlock
        {
            Text = "The judgement of taste\nA named style keeps your book consistent.",
            TextWrapping = TextWrapping.Wrap,
            FontFamily = StudioControls.Serif
        } );
        _css = Register( "StyleCssPreview", new TextBox
        {
            IsReadOnly = true,
            AcceptsReturn = true,
            FontFamily = StudioControls.Mono,
            FontSize = 12,
            MinHeight = 150,
            TextWrapping = TextWrapping.NoWrap
        } );
        var details = new StackPanel
        {
            Spacing = 12,
            Children =
            {
                new TextBlock
                {
                    Text = "Style preview",
                    FontWeight = FontWeight.SemiBold
                },
                Register( "StylePreviewPaper",
new Border
                {
                    Classes =
                    {
                        "studio-style-paper"
                    },
    BorderThickness = new Thickness( 1 ),
    CornerRadius = new CornerRadius( 4 ),
    Padding = new Thickness( 18 ),
    MinHeight = 190,
    Child = _preview
                } ),
                new TextBlock
                {
                    Text = "Generated CSS",
                    FontWeight = FontWeight.SemiBold
                },
                _css,
                new TextBlock
                {
                    Text = "Blank fields inherit from the book. Existing inline declarations and !important rules can override a named style.",
                    TextWrapping = TextWrapping.Wrap,
                    Classes =
                    {
                        "studio-muted"
                    }
                }
            }
        };
        _css.Height = 240;
        var content = new Grid
        {
            ColumnDefinitions = new( "*,24,300" )
        };
        content.Children.Add( new ScrollViewer
        {
            Content = form,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled
        } );
        StudioControls.Place( content, new ScrollViewer
        {
            Content = details,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled
        }, 0, 2 );
        StudioControls.Place( root, content, 1 );
        _error = Register( "StyleError", new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Classes =
            {
                "studio-file-error"
            }
        } );
        _apply = Register( "StyleApply", new Button
        {
            Content = create ? "Create style":"Save style",
            Classes =
            {
                "studio-primary"
            },
            IsDefault = true,
            Padding = new Thickness( 16, 8 )
        } );
        var cancel = CancelButton( );
        cancel.Padding = new Thickness( 16, 8 );
        _apply.Click += ( _, _ )=>
        {
            if ( Candidate != null )
            {
                Close( Candidate );
            }
        };
        var footer = new Grid
        {
            ColumnDefinitions = new( "*,Auto" )
        };
        footer.Children.Add( _error );
        StudioControls.Place( footer, StudioControls.Row( cancel, _apply ), 0, 1 );
        StudioControls.Place( root, footer, 2 );
        Content = root;
        _name.TextChanged += ( _, _ )=>Refresh( );
        _tag.SelectionChanged += ( _, _ )=>Refresh( );
        foreach ( var field in _values.Values )
        {
            field.TextChanged += ( _, _ )=>Refresh( );
        }

        Refresh( );
    }

    private TextBox Value( string property, string placeholder )
    {
        var field = Register( "Style-" + property, new TextBox
        {
            Text = _original.Properties.GetValueOrDefault( property ) ?? "",
            PlaceholderText = placeholder
        } );
        _values[ property ] = field;
        return field;
    }

    private Control Options( string property, params string[ ] options )
    {
        var field = Value( property, options[ 0 ] );
        var choices = new ComboBox
        {
            ItemsSource = new[ ]
            {
                "Inherit"
            }.Concat( options ).ToArray( ),
            SelectedItem = options.Contains( field.Text ) ? field.Text:"Inherit",
            MinWidth = 32,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        choices.SelectionChanged += ( _, _ )=>field.Text = choices.SelectedItem is string value && value != "Inherit" ? value:"";
        return choices;
    }



    private void Refresh( )
    {
        try
        {
            var properties = new Dictionary<string, string>( _original.Properties );
            foreach ( var ( key, field ) in _values )
            {
                if ( string.IsNullOrWhiteSpace( field.Text ) )
                {
                    properties.Remove( key );
                }
                else
                {
                    properties[ key ] = field.Text;
                }
            }
            Candidate = BookStyles.Validate( _original with
            {
                Name = _name.Text ?? "",
                Tag = _tag.SelectedItem is string tag && tag != "Keep existing tag" ? tag:null,
                Properties = properties
            } );
            _css.Text = Candidate.Css;
            _apply.IsEnabled = true;
            _error.Text = "";
            var p = Candidate.Properties;
            _preview.FontSize = StylePresentation.Length( p.GetValueOrDefault( "font-size" ), 16 );
            _preview.FontWeight = p.GetValueOrDefault( "font-weight" ) is "bold" or "600" or "700" or "800" or "900" ? FontWeight.Bold:FontWeight.Normal;
            _preview.FontStyle = p.GetValueOrDefault( "font-style" ) is "italic" or "oblique" ? FontStyle.Italic:FontStyle.Normal;
            _preview.Foreground = StylePresentation.Brush( p.GetValueOrDefault( "color" ) ) ?? ( IBrush ) this.FindResource( "Studio.Document.LightInk" ) !;
            _preview.Background = StylePresentation.Brush( p.GetValueOrDefault( "background-color" ) );
            _preview.TextAlignment = StylePresentation.Alignment( p.GetValueOrDefault( "text-align" ) );
            _preview.LineHeight = StylePresentation.LineHeight( p.GetValueOrDefault( "line-height" ), _preview.FontSize );
            _preview.FontFamily = StylePresentation.Font( p.GetValueOrDefault( "font-family" ) );
            _preview.TextDecorations = StylePresentation.Decorations( p.GetValueOrDefault( "text-decoration" ) );
        }
        catch ( InvalidDataException ex )
        {
            Candidate = null;
            _apply.IsEnabled = false;
            _error.Text = ex.Message;
        }
    }
}
