namespace Vipl.BookProof.App.Shell.Panels;

/// <summary>Owns the inspector's permanent controls before any document or selection handler can use them.</summary>
internal sealed class InspectorPanel
{
    internal const string NoValue = "—";

    internal ComboBox Style { get; }
    internal TextBlock Selection { get; }
    internal TextBlock Tag { get; }
    internal StackPanel StructurePanel { get; }
    internal TextBlock Structure { get; }
    internal WrapPanel Breadcrumb { get; }
    internal TreeView DomTree { get; }
    internal TextBox Css { get; }
    internal StackPanel Cascade { get; }
    internal StackPanel Resource { get; }
    internal SelectableTextBlock ResourceDetails { get; }
    internal Image ResourcePreview { get; }
    internal TextBlock ResourceStatus { get; }
    internal TextBlock ChangeDetails { get; }
    internal TabControl Tabs { get; }
    internal Border Root { get; }

    private static readonly string[] TypographyProperties = [ CssProperties.FontFamily, CssProperties.FontSize, CssProperties.LineHeight ];

    private readonly Dictionary<string, TextBlock> _formatting = [];

    internal IReadOnlyDictionary<string, TextBlock> Formatting => _formatting;

    internal InspectorPanel( INameScope names,
        IEnumerable<( string Property, string Label, string Name )> formatting,
        IEnumerable<( string Label, Control Field )> choices,
        IEnumerable<Control> actions,
        Control replaceResource,
        Control stylesheet,
        Control validation,
        Control pdf,
        Control print )
    {
        Style = RegisterControl( names, "StudioInspectorStyle", new ComboBox
        {
            ItemsSource = BookStyles.Defaults,
            PlaceholderText = UiText.SelectAParagraph,
            IsEnabled = false
        } );
        Selection = RegisterControl( names, "StudioParagraphSelection", new TextBlock
        {
            Text = UiText.SelectAParagraphToInspectOrStyleIt,
            TextWrapping = TextWrapping.Wrap,
            Classes = { StudioClasses.Muted }
        } );
        Tag = RegisterControl( names, "StudioParagraphTag", Text( NoValue ) );
        Structure = RegisterControl( names, "StudioParagraphStructure", WrappedText( UiText.SelectAParagraphToInspectItsStructure ) );
        Breadcrumb = RegisterControl( names, "StudioBreadcrumb", new WrapPanel
        {
        } );
        DomTree = RegisterControl( names, "StudioDomTree", new TreeView
        {
            Classes = { StudioClasses.DomTree }
        } );
        StructurePanel = RegisterControl( names, "StudioParagraphStructurePanel", new StackPanel
        {
            Classes = { StudioClasses.DomStructure },
            Children = { Structure, Breadcrumb, DomTree }
        } );
        ResourceDetails = RegisterControl( names, "StudioResourceDetails", new SelectableTextBlock
        {
            TextWrapping = TextWrapping.Wrap
        } );
        ResourcePreview = RegisterControl( names, "StudioResourcePreview", new Image
        {
            IsVisible = false,
            Stretch = Stretch.Uniform,
            StretchDirection = StretchDirection.DownOnly,
            Classes = { StudioClasses.ResourcePreview }
        } );
        ResourceStatus = RegisterControl( names, "StudioResourcePreviewStatus", WrappedText( "" ) );
        Resource = RegisterControl( names, "StudioResourceInspection", new StackPanel
        {
            IsVisible = false,
            Classes = { StudioClasses.ResourceInspection },
            Children = { ResourceDetails, ResourcePreview, ResourceStatus, replaceResource }
        } );
        Css = RegisterControl( names, "StudioParagraphCss", new TextBox
        {
            IsReadOnly = true,
            AcceptsReturn = true,
            FontFamily = Mono,
            TextWrapping = TextWrapping.Wrap,
            Classes = { StudioClasses.InspectorCssPreview }
        } );
        Cascade = RegisterControl( names, "StudioCssCascade", new StackPanel
        {
            Classes = { StudioClasses.CssCascade }
        } );
        ChangeDetails = RegisterControl( names, "StudioSelectedChangeDetails", new TextBlock
        {
            Text = UiText.NoSelectedChange,
            TextWrapping = TextWrapping.Wrap,
            Classes = { StudioClasses.Muted }
        } );
        Tabs = RegisterControl( names, "StudioInspectorTabs", new TabControl
        {
            Classes = { StudioClasses.ToolTabs }
        } );
        Tabs.Items.Add( Tab( UiText.Text, InspectorTab.Text, TextFields( names, formatting, choices, actions ) ) );
        Tabs.Items.Add( Tab( UiText.InspectorDom, InspectorTab.Structure, new Grid
        {
            Classes = { StudioClasses.InspectorDetail },
            Children = { StructurePanel, Resource }
        } ) );
        Tabs.Items.Add( Tab( UiText.Css,
            InspectorTab.Css,
            new StackPanel
            {
                Classes = { StudioClasses.InspectorDetail, StudioClasses.InspectorCss },
                Children =
                {
                    Text( UiText.ComputedPreview, StudioClasses.Muted ), Css, Text( UiText.CssCascade, StudioClasses.Muted ), Cascade, stylesheet
                }
            } ) );
        Tabs.Items.Add( Tab( UiText.PrintSettingsTab, InspectorTab.Print, print ) );
        Root = Surface( new ScrollViewer
        {
            Content = new StackPanel
            {
                Classes = { StudioClasses.InspectorContent },
                Children = { ChangeDetails, Tabs, validation, pdf }
            }
        } );
    }

    private StackPanel TextFields( INameScope names, IEnumerable<( string Property, string Label, string Name )> formatting,
        IEnumerable<( string Label, Control Field )> choices, IEnumerable<Control> actions )
    {
        var fields = new StackPanel
        {
            Classes = { StudioClasses.InspectorText },
            Children =
            {
                Selection, PropertySection( UiText.Typography ), InspectorField( UiText.Style, Style )
            }
        };
        var paragraph = false;
        foreach ( var ( property, label, name ) in formatting )
        {
            // Typography rows come first; the first other property opens the paragraph group.
            if ( !paragraph && !TypographyProperties.Contains( property ) )
            {
                paragraph = true;
                fields.Children.Add( PropertySection( UiText.Paragraph ) );
            }

            var value = RegisterControl( names, name, Text( NoValue ) );
            value.TextTrimming = TextTrimming.CharacterEllipsis;
            ToolTip.SetTip( value, UiText.ParagraphFormattingValuesHelp );
            _formatting.Add( property, value );
            fields.Children.Add( InspectorField( label, value ) );
        }

        fields.Children.Add( PropertySection( UiText.Semantics ) );
        fields.Children.Add( InspectorField( UiText.Element, Tag ) );
        foreach ( var ( label, control ) in choices )
        {
            fields.Children.Add( InspectorField( label, control ) );
        }

        fields.Children.Add( PropertySection( UiText.Formatting ) );
        fields.Children.AddRange( actions );
        return fields;
    }

    private static TabItem Tab( string label, InspectorTab tab, Control content ) => new()
    {
        Header = label,
        Tag = tab,
        Content = content
    };
}
