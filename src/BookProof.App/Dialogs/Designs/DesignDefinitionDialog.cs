using System.Globalization;
using Avalonia.Layout;

namespace Vipl.BookProof.App.Dialogs;

/// <summary>
/// Edits a whole-book design by role: body text, each heading level, quotations and the other styles of the design, and
/// the page. Every role keeps its own values while another is shown, a blank field leaves the property to the book, and
/// nothing reaches the book until the design is saved.
/// </summary>
internal sealed class DesignDefinitionDialog : StudioDialog
{
    /// <summary>The page is not a style of its own: its paper and side margins live in the body style.</summary>
    private const string PageRole = "page";
    private const int RoleFormColumns = 2;

    private static readonly ( string Property, Func<string> Label )[] TextFields =
    [
        ( CssProperties.FontFamily, () => UiText.DesignFont ),
        ( CssProperties.FontSize, () => UiText.FontSize ),
        ( CssProperties.FontWeight, () => UiText.Weight ),
        ( CssProperties.FontStyle, () => UiText.FontStyle ),
        ( CssProperties.Color, () => UiText.TextColor ),
        ( CssProperties.TextAlign, () => UiText.Alignment ),
        ( CssProperties.LineHeight, () => UiText.LineSpacing ),
        ( CssProperties.TextIndent, () => UiText.FirstLineIndent ),
        ( CssProperties.MarginTop, () => UiText.BookDesignBefore ),
        ( CssProperties.MarginBottom, () => UiText.BookDesignAfter )
    ];

    private static readonly ( string Property, Func<string> Label )[] PageFields =
    [
        ( CssProperties.BackgroundColor, () => UiText.DesignPaper ), ( CssProperties.MarginLeft, () => UiText.LeftMargin ), ( CssProperties.MarginRight, () => UiText.RightMargin )
    ];

    private sealed record Role( string Id, string StyleId, string Caption, ( string Property, Func<string> Label )[] Fields )
    {
        public override string ToString() => Caption;
    }

    private readonly BookTheme _initial;
    private readonly Dictionary<string, Dictionary<string, string>> _values;
    private readonly Dictionary<string, TextBox> _fields = [];
    private readonly TextBox _name, _css;
    private readonly ListBox _roles;
    private readonly Avalonia.Controls.Primitives.UniformGrid _form;
    private readonly TextBlock _error;
    private readonly ContentControl _preview = new();
    private readonly Button _save;
    private bool _showing;

    internal DesignDefinitionDialog( BookTheme initial, bool create )
    {
        _initial = initial;
        Title = create ? UiText.RibbonNewTheme : UiText.RibbonEditTheme;
        Classes.Add( "studio-book-themes-dialog" );
        Classes.Add( "studio-design-definition-dialog" );
        _values = initial.Styles.ToDictionary( style => style.Id, style => style.Properties.ToDictionary( StringComparer.Ordinal ), StringComparer.Ordinal );
        _name = TextField( "DesignName", initial.Name, UiText.BookThemeName );
        _name.IsReadOnly = !create;
        _name.MaxLength = BookThemes.MaximumNameLength;
        _roles = Register( "DesignRoles", new ListBox
        {
            ItemsSource = Roles( initial ),
            SelectedIndex = 0,
            Classes = { "studio-design-roles" }
        }, UiText.DesignRoles );
        _form = new Avalonia.Controls.Primitives.UniformGrid
        {
            Columns = RoleFormColumns,
            Classes = { "studio-design-role-form" }
        };
        _css = Register( "DesignRoleCss", new TextBox
        {
            IsReadOnly = true,
            AcceptsReturn = true,
            FontFamily = StudioControls.Mono,
            Classes = { "studio-design-role-css" }
        }, UiText.GeneratedCSS );
        _error = Register( "DesignError", new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Classes = { "studio-file-error" }
        } );
        _save = PrimaryButton( UiText.Save, () => Candidate() );
        var editor = new Grid
        {
            ColumnDefinitions = StudioLayout.Columns( "DesignDefinition.Columns" ),
            Classes = { "studio-design-definition" },
            Children = { _roles }
        };
        StudioControls.Place( editor, _form, 0, 1 );
        var fields = new StackPanel
        {
            Classes = { "studio-dialog-form" },
            Children =
            {
                StudioControls.Text( UiText.BookThemeName ), _name, StudioControls.WrappedText( UiText.DesignRolesHelp ), editor, _error, _preview, StudioControls.Text( UiText.GeneratedCSS ), _css
            }
        };
        Content = ScrollingForm( [ DialogTitle( Title ) ], _save, fields );
        _name.TextChanged += ( _, _ ) => Update();
        _roles.SelectionChanged += ( _, _ ) => ShowRole();
        CreateFields();
        ShowRole();
    }

    /// <summary>Body text first, then the headings by level and the design's other styles, and the page last.</summary>
    private static Role[] Roles( BookTheme theme )
    {
        int Order( NamedStyleSnapshot style ) => style.Id == BookStyles.BodyId ? 0 : style.Tag is { } tag && HtmlGrammar.Headings.Contains( tag ) ? 1 : 2;
        var styles = theme.Styles
            .OrderBy( Order )
            .ThenBy( style => Order( style ) == 1 ? style.Tag : style.ToString(), StringComparer.CurrentCulture )
            .Select( style => new Role( style.Id, style.Id, style.ToString(), TextFields ) );
        return [ .. styles, new Role( PageRole, BookStyles.BodyId, UiText.DesignPageLayout, PageFields ) ];
    }

    private Role Current => ( Role ) _roles.SelectedItem!;

    /// <summary>Creates every field once; a role shows the ones it owns.</summary>
    private void CreateFields()
    {
        foreach ( var ( property, label ) in TextFields.Concat( PageFields ) )
        {
            var field = TextField( "Design-" + property, "", label() );
            // The property change is immediate, so the value always reaches the role that was shown when it was typed.
            field.PropertyChanged += ( _, change ) =>
            {
                if ( _showing || change.Property != TextBox.TextProperty )
                    return;
                var own = _values[ Current.StyleId ];
                if ( string.IsNullOrWhiteSpace( field.Text ) )
                {
                    own.Remove( property );
                }
                else
                {
                    own[ property ] = field.Text.Trim();
                }

                Update();
            };
            _fields[ property ] = field;
            _form.Children.Add( StudioControls.Labeled( label(), field ) );
        }
    }

    /// <summary>Shows the selected role's own values; a property the role leaves to the body shows the body's value as its hint.</summary>
    private void ShowRole()
    {
        if ( _roles.SelectedItem is not Role role )
            return;
        _showing = true;
        var own = _values[ role.StyleId ];
        var body = _values[ BookStyles.BodyId ];
        foreach ( var ( property, field ) in _fields )
        {
            ( ( Control ) field.Parent! ).IsVisible = role.Fields.Any( entry => entry.Property == property );
            field.Text = own.GetValueOrDefault( property ) ?? "";
            field.PlaceholderText = role.StyleId != BookStyles.BodyId && body.GetValueOrDefault( property ) is { } inherited ? UiText.Format( UiText.DesignInheritedValue, inherited ) : UiText.Inherit;
        }

        _showing = false;
        Update();
    }

    private BookTheme Candidate() => _initial with
    {
        Name = _name.Text?.Trim() ?? "",
        Styles = [ .. _initial.Styles.Select( style => style with
        {
            Properties = _values[ style.Id ].ToImmutableSortedDictionary( StringComparer.Ordinal )
        } ) ]
    };

    /// <summary>
    /// Validates the whole design, names the role and marks the field that holds an invalid value, and previews the
    /// page with the design as it would be saved.
    /// </summary>
    private void Update()
    {
        var candidate = Candidate();
        foreach ( var ( property, field ) in _fields.Where( entry => Current.Fields.Any( owned => owned.Property == entry.Key ) ) )
        {
            field.Classes.Set( "studio-field-invalid", _values[ Current.StyleId ].TryGetValue( property, out var value ) && !Holds( candidate, Current.StyleId, property, value ) );
        }

        try
        {
            if ( string.IsNullOrWhiteSpace( candidate.Name ) )
            {
                throw new InvalidDataException( UiText.BookThemeName );
            }

            foreach ( var style in candidate.Styles )
            {
                try
                {
                    BookStyles.Validate( new NamedStyle( style.Id, style.Name, style.Tag, style.ClassName, style.Properties.ToDictionary( StringComparer.Ordinal ) ) );
                }
                catch ( InvalidDataException invalid )
                {
                    throw new InvalidDataException( UiText.Format( UiText.SettingsChoice, style, invalid.Message ) );
                }
            }

            var valid = BookThemes.Validate( candidate );
            _preview.Content = PageSample( valid, false );
            _css.Text = valid.Styles.Single( style => style.Id == Current.StyleId ).Css;
            _error.Text = "";
            _save.IsEnabled = true;
        }
        catch ( Exception error ) when ( CommandFailurePolicy.IsExpected( error ) )
        {
            _save.IsEnabled = false;
            _error.Text = error.Message;
        }
    }

    private static bool Holds( BookTheme theme, string styleId, string property, string value )
    {
        var style = theme.Styles.Single( candidate => candidate.Id == styleId );
        try
        {
            BookStyles.Validate( new NamedStyle( style.Id, style.Name, style.Tag, style.ClassName, new( StringComparer.Ordinal )
            {
                [ property ] = value
            } ) );
            return true;
        }
        catch ( InvalidDataException )
        {
            return false;
        }
    }

    internal static Control PageSample( BookTheme theme, bool small )
    {
        var page = new StackPanel
        {
            Classes = { "studio-design-page" }
        };
        var body = theme.Styles.FirstOrDefault( style => style.Id == BookStyles.BodyId ) ?? theme.Styles[ 0 ];
        foreach ( var ( tag, text ) in new[]
        {
            ( HtmlTags.Heading1, UiText.GalleryChapterSample ), ( HtmlTags.Paragraph, UiText.GalleryBodySample ),
            ( HtmlTags.Blockquote, UiText.GalleryQuoteSample ), ( HtmlTags.Aside, UiText.GalleryNoteSample )
        } )
        {
            var style = theme.Styles.FirstOrDefault( style => style.Tag == tag ) ?? body;
            var properties = style.Properties;
            var line = StudioControls.Text( text );
            line.FontFamily = StylePresentation.Font( properties.GetValueOrDefault( CssProperties.FontFamily ) );
            line.FontSize = StylePresentation.Length( properties.GetValueOrDefault( CssProperties.FontSize ), 14 );
            line.FontWeight = StylePresentation.Weight( properties.GetValueOrDefault( CssProperties.FontWeight ) );
            line.FontStyle = tag == HtmlTags.Blockquote ? FontStyle.Italic : StylePresentation.Slant( properties.GetValueOrDefault( CssProperties.FontStyle ) );
            line.Foreground = StylePresentation.Brush( properties.GetValueOrDefault( CssProperties.Color ) ) ?? Brushes.Black;
            line.LineHeight = StylePresentation.LineHeight( properties.GetValueOrDefault( CssProperties.LineHeight ), line.FontSize );
            line.Margin = new Thickness( 0, StylePresentation.Length( properties.GetValueOrDefault( CssProperties.MarginTop ), 0 ),
                0, StylePresentation.Length( properties.GetValueOrDefault( CssProperties.MarginBottom ), 0 ) );
            page.Children.Add( line );
        }
        var paper = new Border
        {
            Child = page,
            Background = StylePresentation.Brush( body.Properties.GetValueOrDefault( CssProperties.BackgroundColor ) ) ?? Brushes.White,
            Classes = { "studio-design-paper" }
        };
        return small ? new Viewbox
        {
            Child = paper,
            Classes = { "studio-design-sample" }
        } : paper;
    }
}
