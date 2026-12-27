using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;
using static Vipl.BookProof.Build.Tests.Repository;

namespace Vipl.BookProof.Build.Tests;

// #649 (module styles belong to the owning module, no shared dumping ground) and #677 (IStyledModule). The shared theme serves the
// shared controls, the dialogs of the application and what several modules use.
public sealed partial class StudioPolicyTests
{
    private const string MetricPrefix = "Studio.Layout.";

    private static readonly XName KeyAttribute = XName.Get( "Key", "http://schemas.microsoft.com/winfx/2006/xaml" );

    // Every class constant and every text that the source of a project names, with these projects.
    private static readonly Lazy<ILookup<string, string>> UsedNames = new( () => Sources( "*.cs" )
        .Where( file => Path.GetFileName( file ) != "StudioClasses.cs" )
        .SelectMany( file => NamesIn( file ).Select( name => ( Name: name, Project: ProjectOf( file ) ) ) )
        .Distinct()
        .ToLookup( use => use.Name, use => use.Project, StringComparer.Ordinal ) );

    private static readonly Lazy<List<Theme>> Themes = new( () => [ .. Sources( "*.axaml" ).Select( file => new Theme( ProjectOf( file ), XElement.Load( file ) ) ) ] );

    [ GeneratedRegex( @":not\([^)]*\)" ) ]
    private static partial Regex ExcludedClasses();

    [ GeneratedRegex( @"\{(?:Dynamic|Static)Resource ([\w.]+)\}" ) ]
    private static partial Regex ReadResources();

    [ GeneratedRegex( @"^Window\.studio (?!/template/)[^/(]*\.[a-z]" ) ]
    private static partial Regex WindowAndClass();

    [ GeneratedRegex( @"(?:^|[ >])(?:Button|ToggleButton|TextBox|ComboBox)(?:\.[a-z0-9-]+)+$" ) ]
    private static partial Regex InputsOfAClass();

    // #518, run 52107945868. Every class of the application stands in one of its windows. A rule that asks for the window as well keeps a second
    // observer for each control it may apply to. The 399 rules that did held 31 of the 179 MB of objects of the demo.
    [ Fact ]
    public void ClassedRulesDoNotAskForTheWindow() => Assert.Empty( Themes.Value.SelectMany( theme => theme.Root.Descendants().Attributes( "Selector" )
        .SelectMany( attribute => attribute.Value.Split( ',', StringSplitOptions.TrimEntries ) )
        .Where( selector => WindowAndClass().IsMatch( selector ) )
        .Select( selector => theme.Project + ": " + selector ) ) );

    // A class that only one module applies names a control of that module.
    [ Fact ]
    public void SharedStylesServeSeveralOwners()
    {
        var users = Parse( "UI", "Themes/StudioClasses.cs" ).DescendantNodes().OfType<VariableDeclaratorSyntax>()
            .ToLookup( constant => constant.Initializer!.Value.GetFirstToken().ValueText,
                constant => UsedNames.Value[ "StudioClasses." + constant.Identifier.ValueText ].ToList(), StringComparer.Ordinal );
        var misplaced = Themes.Value
            .Where( theme => theme.Project == "UI" )
            .SelectMany( theme => theme.Root.Elements().Attributes( "Selector" ) )
            .Select( attribute => ( Selector: attribute.Value, Owners: ExcludedClasses().Replace( attribute.Value, "" ).Split( ',' ).Select( Owner ).Distinct().ToList() ) )
            .Where( style => style.Owners is [ not null ] )
            .Select( style => style.Owners[ 0 ] + ": " + style.Selector );
        Assert.Empty( misplaced );
        return;

        // The window classes studio and studio-touch only say where a style applies.
        string? Owner( string part )
        {
            var owners = SelectorNames().Matches( part )
                .Select( match => match.Groups[ 1 ].Value )
                .Where( name => name is not ( "studio" or "studio-touch" ) )
                .SelectMany( name => users[ name ] )
                .Where( projects => projects is [ var project ] && IsModule( project ) )
                .Select( projects => projects[ 0 ] )
                .Distinct()
                .ToList();
            return owners is [ var owner ] ? owner : null;
        }
    }

    [ Fact ]
    public void SharedMetricsServeSeveralOwners()
    {
        var styles = Themes.Value
            .SelectMany( theme => theme.Reads.Select( key => ( Key: key, theme.Project ) ) )
            .ToLookup( use => use.Key, use => use.Project, StringComparer.Ordinal );
        var metrics = Themes.Value.SelectMany( theme => theme.Metrics.Keys.Select( key => ( theme.Project, Key: key, Readers: ReadersOf( key ) ) ) ).ToList();
        Assert.Empty( metrics.Where( metric => metric.Readers.Count == 0 ).Select( metric => metric.Key ) );
        Assert.Empty( metrics.Where( metric => metric is { Project: "UI", Readers: [ var reader ] } && IsModule( reader ) )
            .Select( metric => metric.Readers[ 0 ] + ": " + metric.Key ) );
        return;

        // Code names a metric without the prefix, or composes the name of a window size from its part before the last dot.
        List<string> ReadersOf( string key )
        {
            var name = key[ MetricPrefix.Length .. ];
            string[] texts = [ key, name, name[ .. ( name.LastIndexOf( '.' ) + 1 ) ] ];
            return [ .. styles[ key ].Concat( texts.Where( text => text is not "" ).SelectMany( text => UsedNames.Value[ text ] ) ).Distinct() ];
        }
    }

    // #414. The bar of the clean screen (#439) named two brushes that no theme has. A style with a missing resource has no effect and reports nothing, so the text of the book showed through the bar.
    [ Fact ]
    public void EveryNamedResourceExists()
    {
        var defined = Themes.Value
            .SelectMany( theme => theme.Root.DescendantsAndSelf().Attributes( KeyAttribute ) )
            .Select( key => key.Value )
            .ToHashSet( StringComparer.Ordinal );
        Assert.Empty( Themes.Value.SelectMany( theme => theme.Reads.Where( key => !defined.Contains( key ) ).Select( key => theme.Project + ": " + key ) ) );
        // Code names a resource whole, or its beginning up to a dot.
        Assert.DoesNotContain( UsedNames.Value, use => use.Key.StartsWith( "Studio.", StringComparison.Ordinal ) && !use.Key.EndsWith( '.' ) && !defined.Contains( use.Key ) );
    }

    // #573. A touch or phone value stands with the metric that it replaces, so neither outlives the other.
    [ Fact ]
    public void FormFactorsReplaceOwnMetrics() => Assert.Empty( Themes.Value.SelectMany( theme => theme.Replaced.Values
        .SelectMany( values => values.Keys )
        .Where( key => Themes.Value.Exists( owner => owner.Metrics.ContainsKey( key ) ) && !theme.Metrics.ContainsKey( key ) )
        .Select( key => theme.Project + ": " + key ) ) );

    // #573 and #649. The host adds the styles of a module after the shared ones, so a minimum size that a module gives to a button or a
    // field takes the place of the touch target, unless the module states a value for the touch layouts too.
    [ Fact ]
    public void ModulesKeepTheTouchTarget()
    {
        // The paging arrows of a gallery stay small beside its expand button, and a paragraph in Design is as high as its text.
        string[] exceptions = [ "studio-gallery-arrow", "studio-design-paragraph" ];
        var shared = Themes.Value.Single( theme => theme is { Project: "UI", Replaced.Count: > 0 } );
        var target = TouchSize( shared, "{DynamicResource Studio.Layout.Target.Minimum}" );
        Assert.Equal( 40, target );
        var modules = Themes.Value
            .Where( theme => IsModule( theme.Project ) )
            .Select( theme => ( Theme: theme, Sizes: MinimumSizes( theme ).ToList() ) )
            .ToList();
        Assert.Empty( modules.SelectMany( module => module.Sizes
            .Where( size => TouchSize( module.Theme, size.Value ) < target )
            .Where( size => !exceptions.Any( name => size.Selector.Contains( name, StringComparison.Ordinal ) ) )
            .Where( size => !module.Sizes.Exists( touch => touch.Property == size.Property
                && touch.Selector == "Window.studio.studio-touch " + size.Selector ) )
            .Select( size => $"{module.Theme.Project}: {size.Selector} {size.Property} {size.Value}" ) ) );
        return;

        // The shared touch rules raise the height of every input and the width of every button.
        static IEnumerable<( string Selector, string Property, string Value )> MinimumSizes( Theme theme ) =>
            from style in theme.Root.Elements()
            from selector in style.Attribute( "Selector" )?.Value.Split( ',', StringSplitOptions.TrimEntries ) ?? []
            where InputsOfAClass().IsMatch( selector )
            from setter in style.Elements()
            let property = setter.Attribute( "Property" )?.Value
            where property == "MinHeight" || property == "MinWidth" && !selector.Contains( "TextBox", StringComparison.Ordinal ) && !selector.Contains( "ComboBox", StringComparison.Ordinal )
            select ( selector, property, setter.Attribute( "Value" )!.Value );

        double TouchSize( Theme theme, string value )
        {
            var key = ReadResources().Match( value ).Groups[ 1 ].Value;
            var text = key is ""
                ? value
                : new[] { theme, shared }.Select( owner => owner.Replaced.GetValueOrDefault( "TouchMetrics" )?.GetValueOrDefault( key ) )
                    .Concat( [ theme.Metrics.GetValueOrDefault( key ), shared.Metrics.GetValueOrDefault( key ) ] )
                    .First( found => found is not null )!;
            return double.Parse( text, CultureInfo.InvariantCulture );
        }
    }

    private static string ProjectOf( string file ) => Path.GetRelativePath( Root, file ).Split( Path.DirectorySeparatorChar )[ 1 ][ "BookProof.".Length .. ];

    private static bool IsModule( string project ) => project is not ( "UI" or "App" or "SingleView" or "Browser" or "Android" or "iOS" );

    private static IEnumerable<string> NamesIn( string file )
    {
        var tokens = SyntaxFactory.ParseTokens( File.ReadAllText( file ) ).ToList();
        for ( var index = 0; index < tokens.Count; index ++ )
        {
            if ( tokens[ index ].IsKind( SyntaxKind.StringLiteralToken ) )
            {
                yield return tokens[ index ].ValueText;
            }
            else if ( tokens[ index ].ValueText == "StudioClasses" )
            {
                yield return string.Concat( tokens.Skip( index ).Take( 3 ).Select( token => token.ValueText ) );
            }
        }
    }

    /// <summary>The styles of one project, with its metrics and the values that a form factor puts in their place.</summary>
    private sealed record Theme( string Project, XElement Root )
    {
        /// <summary>The resources that the styles name.</summary>
        internal List<string> Reads { get; } = [ .. Root.DescendantsAndSelf().Attributes()
            .SelectMany( attribute => ReadResources().Matches( attribute.Value ) )
            .Select( match => match.Groups[ 1 ].Value ) ];

        internal Dictionary<string, string> Metrics { get; } = MetricsIn( Root.Descendants()
            .Where( item => item.Name.LocalName != "ResourceDictionary" && item.Ancestors().All( parent => parent.Attribute( KeyAttribute ) is null ) ) );

        internal Dictionary<string, Dictionary<string, string>> Replaced { get; } = Root.Descendants()
            .Where( item => item.Name.LocalName == "ResourceDictionary" && item.Attribute( KeyAttribute )?.Value.StartsWith( MetricPrefix, StringComparison.Ordinal ) == true )
            .ToDictionary( item => item.Attribute( KeyAttribute )!.Value[ MetricPrefix.Length .. ], item => MetricsIn( item.Elements() ) );

        private static Dictionary<string, string> MetricsIn( IEnumerable<XElement> items ) => items
            .Where( item => item.Attribute( KeyAttribute )?.Value.StartsWith( MetricPrefix, StringComparison.Ordinal ) == true )
            .ToDictionary( item => item.Attribute( KeyAttribute )!.Value, item => item.Value );
    }
}
