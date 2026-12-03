using Avalonia.Layout;
using Vipl.BookProof.App.Documents.Fonts;
using Vipl.BookProof.Core.Editing.Characters;

namespace Vipl.BookProof.App.Dialogs;

/// <summary>What the editor knows about the book: its fonts, and how many elements use the style being edited.</summary>
internal sealed record StyleEditorContext( Book? Book = null, int? Uses = null );

/// <summary>Edits one reusable named style; the owner commits the result as a book transaction.</summary>
internal sealed class StyleEditorDialog : StudioDialog
{
    /// <summary>A combo box entry whose absent value keeps the current markup or inherits from the book.</summary>
    private sealed record OptionalChoice( string? Value, string AbsentLabel )
    {
        public override string ToString() => Value ?? AbsentLabel;
    }

    private readonly NamedStyle _original;
    private readonly Dictionary<string, TextBox> _values = [];
    private readonly TextBox _name, _css;
    private readonly ComboBox _tag;
    private readonly TextBlock _preview, _error, _inheritance;
    private readonly StyleEditorContext _context;
    private readonly List<Action> _swatchUpdates = [];

    // The colors offered beside a color field; any other valid CSS color can still be typed.
    private static readonly string[] Palette = [ "#000000", "#444444", "#777777", "#ffffff", "#8b0000", "#b35c00", "#006400", "#00008b", "#5b2a86", "#fff59d" ];
    private const double MinimumLineHeight = 0.5;
    private readonly Button _apply;

    internal NamedStyle? Candidate { get; private set; }

    internal StyleEditorDialog( NamedStyle style, bool create = false, StyleEditorContext? context = null )
    {
        _context = context ?? new();
        Classes.Add( "studio-style-editor-dialog" );
        _original = BookStyles.Copy( style );
        Title = create ? UiText.CreateStyle : UiText.ModifyStyle2;
        CanResize = true;
        var root = new Grid
        {
            RowDefinitions = new( "Auto,*,Auto" ),
            Classes = { "studio-dialog-panel", "studio-dialog-panel-loose" }
        };
        root.Children.Add( new StackPanel
        {
            Classes = { "studio-style-editor-header" },
            Children =
            {
                new TextBlock
                {
                    Text = Title,
                    Classes = { "studio-dialog-title-large" },
                    FontWeight = FontWeight.SemiBold
                },
                new TextBlock
                {
                    Text = UiText.UpdateEveryParagraphUsingThisStyleExportUsesA,
                    TextWrapping = TextWrapping.Wrap,
                    Classes = { "studio-muted" }
                },
                // Every use changes with the definition, so the editor says how many there are.
                Register( "StyleUsage",
                    new TextBlock
                {
                    Text = _context.Uses is { } uses ? uses == 0 ? UiText.StyleNotUsedYet : UiText.Format( UiText.StyleUsedByElements, uses ) : "",
                    IsVisible = _context.Uses is not null,
                    Classes = { "studio-muted" }
                } )
            }
        } );
        var form = new StackPanel
        {
            Classes = { "studio-style-editor-form" }
        };
        _name = Register( "StyleName", new TextBox
        {
            Text = BookStyles.DisplayName( style )
        } );
        OptionalChoice[] tags = [ new( null, UiText.KeepExistingTag ), .. HtmlGrammar.StyleBlocks.Select( tag => new OptionalChoice( tag, UiText.KeepExistingTag ) ) ];
        _tag = Register( "StyleTag",
            new ComboBox
            {
                ItemsSource = tags,
                SelectedItem = tags.FirstOrDefault( choice => choice.Value == style.Tag ) ?? tags[ 0 ],
                HorizontalAlignment = HorizontalAlignment.Stretch,
                IsEnabled = create
            } );
        ToolTip.SetTip( _tag, UiText.ExistingStylesKeepTheirSemanticTagCreateANew );
        form.Children.Add( Pair( UiText.StyleName, _name, UiText.ParagraphTag, _tag ) );
        form.Children.Add( Pair( UiText.FontFamily,
            FontField( UiText.FontFamily ),
            UiText.FontSizeWithUnits,
            Stepped( CssProperties.FontSize, "1em", UiText.FontSizeWithUnits, ( value, larger ) => FontSizeSteps.Step( value, larger ) ) ) );
        form.Children.Add( Pair( UiText.Weight, Options( CssProperties.FontWeight, "normal", "bold", "400", "500", "600", "700" ), UiText.FontStyle, Options( CssProperties.FontStyle, "normal", "italic", "oblique" ) ) );
        form.Children.Add( Pair( UiText.TextColor, ColorField( CssProperties.Color, "#202020", UiText.TextColor ), UiText.Highlight, ColorField( CssProperties.BackgroundColor, "transparent", UiText.Highlight ) ) );
        form.Children.Add( Pair( UiText.Alignment,
            Options( CssProperties.TextAlign, "left", "center", "right", "justify", "start", "end" ),
            UiText.LineSpacing,
            Stepped( CssProperties.LineHeight, "1.4", UiText.LineSpacing, ( value, larger ) => CssLengthSteps.Step( value, "1.4", larger, MinimumLineHeight ) ) ) );
        form.Children.Add( Pair( UiText.SpaceBefore, Length( CssProperties.MarginTop, "0em", UiText.SpaceBefore ), UiText.SpaceAfter, Length( CssProperties.MarginBottom, "0.5em", UiText.SpaceAfter ) ) );
        form.Children.Add( Pair( UiText.FirstLineIndent, Length( CssProperties.TextIndent, "1.25em", UiText.FirstLineIndent, double.NegativeInfinity ), UiText.Decoration,
            Options( CssProperties.TextDecoration, "none", "underline", "line-through", "underline line-through" ) ) );
        _preview = Register( "StyleVisualPreview", new TextBlock
        {
            Text = UiText.TheJudgementOfTasteANamedStyleKeepsYour,
            TextWrapping = TextWrapping.Wrap,
            FontFamily = StudioControls.Serif
        } );
        _css = Register( "StyleCssPreview", new TextBox
        {
            IsReadOnly = true,
            AcceptsReturn = true,
            FontFamily = StudioControls.Mono,
            Classes = { "studio-style-editor-css-preview" },
            TextWrapping = TextWrapping.NoWrap
        } );
        StudioControls.NameField( _css, UiText.GeneratedCSS );
        _inheritance = Register( "StyleInheritance", new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Classes = { "studio-muted" }
        } );
        var details = new StackPanel
        {
            Classes = { "studio-style-editor-details" },
            Children =
            {
                new TextBlock
                {
                    Text = UiText.StylePreview,
                    FontWeight = FontWeight.SemiBold
                },
                Register( "StylePreviewPaper",
                    new Border
                {
                    Classes = { "studio-style-paper", "studio-style-editor-paper-preview" },
                    Child = _preview
                } ),
                new TextBlock
                {
                    Text = UiText.GeneratedCSS,
                    FontWeight = FontWeight.SemiBold
                },
                _css,
                _inheritance,
                new TextBlock
                {
                    Text = UiText.BlankFieldsInheritFromTheBookExistingInlineDeclarations,
                    TextWrapping = TextWrapping.Wrap,
                    Classes = { "studio-muted" }
                }
            }
        };
        var content = new Grid
        {
            ColumnDefinitions = StudioLayout.Columns( "StyleEditor.Columns" )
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
            Classes = { "studio-file-error" }
        } );
        _apply = Register( "StyleApply", new Button
        {
            Content = create ? UiText.CreateStyle : UiText.SaveStyle,
            Classes = { "studio-primary", "studio-style-editor-action" },
            IsDefault = true
        } );
        var cancel = CancelButton();
        cancel.Classes.Add( "studio-style-editor-action" );
        _apply.Click += ( _, _ ) =>
        {
            if ( Candidate is not null )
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
        _name.TextChanged += ( _, _ ) => Refresh();
        _tag.SelectionChanged += ( _, _ ) => Refresh();
        foreach ( var field in _values.Values )
        {
            field.TextChanged += ( _, _ ) => Refresh();
        }

        Refresh();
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

    /// <summary>A field with its helper buttons at the right edge; the field keeps the label's accessible name.</summary>
    private static Grid WithHelpers( TextBox field, string label, params Control[] helpers )
    {
        StudioControls.NameField( field, label );
        var row = new Grid
        {
            ColumnDefinitions = new( "*,Auto" ),
            Classes = { "studio-style-editor-field" },
            Children = { field }
        };
        var buttons = StudioControls.Row( helpers );
        buttons.Classes.Add( "studio-style-editor-helpers" );
        StudioControls.Place( row, buttons, 0, 1 );
        return row;
    }

    private Button Helper( string name, string label, Control content )
    {
        var button = Register( name, new Button
        {
            Content = content,
            Classes = { "studio-style-editor-helper" }
        }, label );
        ToolTip.SetTip( button, label );
        return button;
    }

    /// <summary>The font family as text, with a list of the book's own, the generic and the installed families beside it.</summary>
    private Control FontField( string label )
    {
        var field = Value( CssProperties.FontFamily, "Georgia, serif" );
        var choices = FontCatalog.Choices( _context.Book );
        var list = Register( "StyleFontChoices", new ListBox
        {
            ItemsSource = choices,
            Classes = { "studio-style-editor-fonts" }
        }, UiText.ChooseFontFamily );
        var flyout = new Flyout
        {
            Content = list,
            Placement = Avalonia.Controls.PlacementMode.BottomEdgeAlignedRight
        };
        var showing = false;
        flyout.Opening += ( _, _ ) =>
        {
            showing = true;
            list.SelectedItem = FontCatalog.Selected( choices, field.Text ) is { Source: not FontSource.Missing } current ? current : null;
            showing = false;
        };
        list.SelectionChanged += ( _, _ ) =>
        {
            if ( !showing && list.SelectedItem is FontChoice choice )
            {
                field.Text = CharacterStyles.FamilyValue( choice.Family );
                flyout.Hide();
            }
        };
        var pick = Helper( "StyleFontPicker", UiText.ChooseFontFamily, StudioControls.Glyph( "chevron-down" ) );
        pick.Flyout = flyout;
        return WithHelpers( field, label, pick );
    }

    /// <summary>A value with a unit, with buttons that step it and keep the unit the author wrote.</summary>
    private Control Stepped( string property, string placeholder, string label, Func<string?, bool, string> step )
    {
        var field = Value( property, placeholder );
        Button Step( bool larger )
        {
            var caption = UiText.Format( larger ? UiText.IncreaseValue : UiText.DecreaseValue, label );
            var button = Helper( $"Style-{property}-{( larger ? "up" : "down" )}", caption, larger ? StudioControls.Glyph( "chevron-up" ) : StudioControls.Glyph( "chevron-down" ) );
            button.Click += ( _, _ ) => field.Text = step( field.Text, larger );
            return button;
        }

        return WithHelpers( field, label, Step( false ), Step( true ) );
    }

    private Control Length( string property, string placeholder, string label, double minimum = 0 ) =>
        Stepped( property, placeholder, label, ( value, larger ) => CssLengthSteps.Step( value, placeholder, larger, minimum ) );

    /// <summary>A color as text, with a swatch of the value in use that opens a palette and the choice to inherit.</summary>
    private Control ColorField( string property, string placeholder, string label )
    {
        var field = Value( property, placeholder );
        var sample = new Border
        {
            Classes = { "studio-style-editor-swatch" }
        };
        var choices = new WrapPanel
        {
            Classes = { "studio-style-editor-palette" }
        };
        var flyout = new Flyout
        {
            Content = choices,
            Placement = Avalonia.Controls.PlacementMode.BottomEdgeAlignedRight
        };
        void Offer( string caption, string value, Control content )
        {
            var choice = new Button
            {
                Content = content,
                Tag = value,
                Classes = { "studio-style-editor-color" }
            };
            StudioControls.Describe( choice, caption );
            ToolTip.SetTip( choice, caption );
            choice.Click += ( _, _ ) =>
            {
                field.Text = value;
                flyout.Hide();
            };
            choices.Children.Add( choice );
        }

        foreach ( var color in Palette )
        {
            Offer( color, color, new Border
            {
                Background = Brush.Parse( color ),
                Classes = { "studio-style-editor-swatch" }
            } );
        }

        // A blank field inherits from the book; a highlight can also be removed outright.
        Offer( UiText.Inherit, "", StudioControls.Text( UiText.Inherit ) );
        if ( property == CssProperties.BackgroundColor )
        {
            Offer( UiText.HighlightNone, "transparent", StudioControls.Text( UiText.HighlightNone ) );
        }

        var pick = Helper( "Style-" + property + "-picker", UiText.Format( UiText.ChooseColorFor, label ), sample );
        pick.Flyout = flyout;
        _swatchUpdates.Add( () => sample.Background = StylePresentation.Brush( field.Text?.Trim() ) );
        return WithHelpers( field, label, pick );
    }

    /// <summary>Marks each field whose own value the style cannot hold, so the error is visible where it was typed.</summary>
    private void ShowFieldErrors()
    {
        foreach ( var ( property, field ) in _values )
        {
            string? error = null;
            if ( !string.IsNullOrWhiteSpace( field.Text ) )
            {
                try
                {
                    BookStyles.Validate( _original with
                    {
                        Properties = new( StringComparer.Ordinal )
                        {
                            [ property ] = field.Text
                        }
                    } );
                }
                catch ( InvalidDataException invalid )
                {
                    error = invalid.Message;
                }
            }

            field.Classes.Set( "studio-field-invalid", error is not null );
            ToolTip.SetTip( field, error );
        }
    }

    private Control Options( string property, params string[] options )
    {
        var field = Value( property, options[ 0 ] );
        OptionalChoice[] choices = [ new( null, UiText.Inherit ), .. options.Select( option => new OptionalChoice( option, UiText.Inherit ) ) ];
        var selector = new ComboBox
        {
            ItemsSource = choices,
            SelectedItem = choices.FirstOrDefault( choice => choice.Value == field.Text ) ?? choices[ 0 ],
            Classes = { "studio-style-editor-option" },
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        selector.SelectionChanged += ( _, _ ) => field.Text = ( selector.SelectedItem as OptionalChoice )?.Value ?? "";
        return selector;
    }

    private void Refresh()
    {
        ShowFieldErrors();
        foreach ( var update in _swatchUpdates )
        {
            update();
        }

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
                Name = _name.Text == BookStyles.DisplayName( _original ) ? _original.Name : _name.Text ?? "",
                Tag = ( _tag.SelectedItem as OptionalChoice )?.Value,
                Properties = properties
            } );
            _css.Text = Candidate.Css;
            var inherited = _values.Keys.Where( key => !Candidate.Properties.ContainsKey( key ) ).ToArray();
            _inheritance.Text = UiText.Format( UiText.StyleDeclaredAndInherited, Candidate.Properties.Count, inherited.Length == 0 ? Vipl.BookProof.App.Shell.Panels.InspectorPanel.NoValue : string.Join( ", ", inherited ) );
            _apply.IsEnabled = true;
            _error.Text = "";
            var p = Candidate.Properties;
            _preview.FontSize = StylePresentation.Length( p.GetValueOrDefault( CssProperties.FontSize ), StylePresentation.DefaultFontSize );
            _preview.FontWeight = StylePresentation.Weight( p.GetValueOrDefault( CssProperties.FontWeight ) );
            _preview.FontStyle = StylePresentation.Slant( p.GetValueOrDefault( CssProperties.FontStyle ) );
            _preview.Foreground = StylePresentation.Brush( p.GetValueOrDefault( CssProperties.Color ) ) ?? ( IBrush ) this.FindResource( "Studio.Document.LightInk" )!;
            _preview.Background = StylePresentation.Brush( p.GetValueOrDefault( CssProperties.BackgroundColor ) );
            _preview.TextAlignment = StylePresentation.Alignment( p.GetValueOrDefault( CssProperties.TextAlign ) );
            _preview.LineHeight = StylePresentation.LineHeight( p.GetValueOrDefault( CssProperties.LineHeight ), _preview.FontSize );
            _preview.FontFamily = StylePresentation.Font( p.GetValueOrDefault( CssProperties.FontFamily ) );
            _preview.TextDecorations = StylePresentation.Decorations( p.GetValueOrDefault( CssProperties.TextDecoration ) );
        }
        catch ( InvalidDataException ex )
        {
            Candidate = null;
            _apply.IsEnabled = false;
            _error.Text = ex.Message;
        }
    }
}
