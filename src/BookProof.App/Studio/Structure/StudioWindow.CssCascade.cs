using AngleSharp.Dom;
using Avalonia.Automation;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    /// <summary>The stylesheet navigation a cascade source link started; tests wait for it.</summary>
    internal Task CssSourceTask { get; private set; } = Task.CompletedTask;

    /// <summary>
    /// Lists each property of the inspected element with its computed value, the value the cascade specifies and its
    /// rule, the ancestor an inherited value comes from, and the declarations it overrides. A rule's location opens
    /// that rule in its stylesheet or document.
    /// </summary>
    private void ShowCssCascade( BookSide side, string path, DesignDocument model, IElement inspected )
    {
        _inspector.Cascade.Children.Clear();
        foreach ( var property in CssInspection.Inspect( model, inspected, path ) )
        {
            var row = new StackPanel
            {
                Classes = { "studio-css-property" },
                Children =
                {
                    Text( UiText.Format( UiText.CssPropertyComputed, property.Property, property.Computed ), "strong" ),
                    Text( property.InheritedFrom is { } ancestor
                        ? UiText.Format( UiText.CssPropertyInherited, property.Specified, ancestor )
                        : UiText.Format( UiText.CssPropertySpecified, property.Specified ), "muted" )
                }
            };
            foreach ( var declaration in property.Declarations )
            {
                row.Children.Add( CssDeclarationLink( side, declaration ) );
            }

            AutomationProperties.SetName( row, UiText.Format( UiText.CssPropertyAccessibleName, property.Property, property.Computed, property.Specified, property.InheritedFrom ?? "" ) );
            _inspector.Cascade.Children.Add( row );
        }
    }

    /// <summary>A declaration's selector and value with its location; choosing it opens the rule.</summary>
    private Button CssDeclarationLink( BookSide side, CssDeclaration declaration )
    {
        var text = UiText.Format( declaration.Applied ? UiText.CssDeclarationApplied : UiText.CssDeclarationOverridden,
            declaration.Selector,
            declaration.Property + ": " + declaration.Value + ( declaration.Important ? " !important" : "" ),
            declaration.Origin,
            declaration.Line );
        var link = new Button
        {
            Content = WrappedText( text ),
            Classes =
            {
                "studio-css-source", declaration.Applied ? "studio-css-applied" : "studio-css-overridden"
            }
        };
        Describe( link, UiText.Format( UiText.OpenCssRule, text ) );
        link.Click += ( _, _ ) => CssSourceTask = OpenCssRuleAsync( side, declaration );
        return link;
    }

    private async Task OpenCssRuleAsync( BookSide side, CssDeclaration declaration )
    {
        try
        {
            await OpenExplorerLocationAsync( new DocumentLocation( side, declaration.Origin )
            {
                SourceOffset = declaration.Offset
            } ).ConfigureAwait(false);
        }
        catch ( Exception error ) when ( CommandFailurePolicy.IsExpected( error ) )
        {
            ShowOperationFailure( error, UiText.Stylesheet );
        }
    }
}
