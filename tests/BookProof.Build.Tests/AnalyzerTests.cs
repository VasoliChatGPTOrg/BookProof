using System.Text.Json;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Xunit;
using static Vipl.BookProof.Build.Tests.Repository;

namespace Vipl.BookProof.Build.Tests;

public sealed class AnalyzerTests
{
    private static readonly XElement Targets = XElement.Load( Path.Combine( Root, "Directory.Build.targets" ) );

    public static TheoryData<string> ModulesWithSettings => [ .. Directory.EnumerateDirectories( Path.Combine( Root, "src" ), "BookProof.*" )
        .Where( directory => File.Exists( Path.Combine( directory, Path.GetFileName( directory ) + ".csproj.DotSettings" ) ) )
        .Select( directory => Path.GetFileName( directory )[ "BookProof.".Length .. ] ) ];

    // #670, run 1161. Qodana must read IDE settings without treating them as application XML.
    [ Theory ]
    [ MemberData( nameof( ModulesWithSettings ) ) ]
    public async Task ProjectExcludesRiderSettings( string module )
    {
        var items = await ItemsAsync( module, "None,Compile,Content,EmbeddedResource" );
        Assert.NotEmpty( items.GetProperty( "Compile" ).EnumerateArray() );
        var paths = items.EnumerateObject().SelectMany( group => group.Value.EnumerateArray() );
        Assert.DoesNotContain( paths, item => item.GetProperty( "FullPath" ).GetString()!.EndsWith( ".csproj.DotSettings", StringComparison.OrdinalIgnoreCase ) );
    }

    // #539, #542 and #543. Only tests opt out of performance rules. Blocking async calls fail Core.
    [ Fact ]
    public void RecommendedDiagnosticsBlockPublication()
    {
        var props = XElement.Load( Path.Combine( Root, "Directory.Build.props" ) );
        Assert.Equal( "Recommended", props.Descendants( "AnalysisMode" ).Single().Value );
        Assert.Equal( "true", props.Descendants( "TreatWarningsAsErrors" ).Single().Value );
        var performance = Assert.Single( props.Descendants( "AnalysisModePerformance" ) );
        Assert.Equal( "None", performance.Value );
        Assert.Contains( "/tests/", ( string? ) performance.Parent!.Attribute( "Condition" ) );
        var config = File.ReadAllText( Path.Combine( Root, ".editorconfig" ) ).ReplaceLineEndings( "\n" );
        Assert.DoesNotMatch( @"dotnet_diagnostic\.IL\d+\.severity", config );
        Assert.Contains( config.Split( "\n[" ), section => section.StartsWith( "src/BookProof.Core/**.cs]", StringComparison.Ordinal )
            && section.Contains( "dotnet_diagnostic.CA1849.severity = warning", StringComparison.Ordinal ) );
    }

    // #621, #576. All three analyzers are mandatory for every first-party tree, including tests.
    [ Theory ]
    [ InlineData( "EnableTrimAnalyzer" ) ]
    [ InlineData( "EnableSingleFileAnalyzer" ) ]
    [ InlineData( "EnableAotAnalyzer" ) ]
    public void SharedTargetsEnableAnalysis( string name )
    {
        var property = Assert.Single( Targets.Descendants( name ) );
        Assert.Equal( "true", property.Value );
        var condition = ( string? ) property.Parent!.Attribute( "Condition" );
        foreach ( var target in new[] { "net11.0", "net11.0-browser" } )
        {
            Assert.Contains( $"'$(TargetFramework)' == '{target}'", condition );
        }
        foreach ( var tree in new[] { "src", "tests", "tools" } )
        {
            Assert.Contains( $"StartsWith('{tree}/')", condition );
        }
        Assert.Empty( Targets.Descendants( "NoWarn" ) );
    }

    // #621. The Android and the iOS head have frameworks of their own, which the shared targets do not name. Their platform code gets the same analyzers from the file that only they import, and what
    // these report stops the build there as well.
    [ Theory ]
    [ InlineData( "Android" ) ]
    [ InlineData( "iOS" ) ]
    public async Task MobileHeadsEnableAnalysis( string head )
    {
        string[] importers = [ .. Files( "*.csproj" ).Where( file => XElement.Load( file ).Descendants( "Import" ).Any( IsMobile ) ).Select( file => Path.GetFileNameWithoutExtension( file ) ).Order( StringComparer.Ordinal ) ];
        Assert.Equal( [ "BookProof.Android", "BookProof.iOS" ], importers );
        var output = await RunAsync( Root, 0, "dotnet", "msbuild", "src/BookProof." + head, "-nologo", "-getProperty:EnableTrimAnalyzer,EnableSingleFileAnalyzer,EnableAotAnalyzer,TreatWarningsAsErrors" );
        using var evaluation = JsonDocument.Parse( output );
        Assert.All( evaluation.RootElement.GetProperty( "Properties" ).EnumerateObject(), property => Assert.Equal( "true", property.Value.GetString() ) );
        return;

        static bool IsMobile( XElement import ) => ( ( string? ) import.Attribute( "Project" ) )?.EndsWith( "build/Mobile.props", StringComparison.Ordinal ) == true;
    }

    // #521: "no ... silent English fallback for supported UI text". The SDKs of the trimmed heads replace the messages of .NET by
    // their keys, which no catalog recognizes, so a phone or a browser gave Xml_TagMismatchEx as the reason of a wrong tag.
    [ Theory ]
    [ InlineData( "Android" ) ]
    [ InlineData( "iOS" ) ]
    [ InlineData( "Browser" ) ]
    public async Task TrimmedHeadsKeepTheMessagesOfTheRuntime( string head ) =>
        Assert.Equal( "false", ( await RunAsync( Root, 0, "dotnet", "msbuild", "src/BookProof." + head, "-nologo", "-p:Configuration=Release", "-getProperty:UseSystemResourceKeys" ) ).Trim() );

    // #621. Check project overrides even when an edition isn't built in this job.
    [ Fact ]
    public void NoProjectDisablesAnalysis()
    {
        var projects = Files( "*.csproj" ).Concat( Files( "*.props" ) ).Concat( Files( "*.targets" ) )
            .Concat( Directory.EnumerateFiles( Root, "Directory.Build.*" ) ).ToArray();
        Assert.True( projects.Length > 100 );
        Assert.All( projects,
            file =>
        {
            var project = XElement.Load( file );
            Assert.Empty( project.Descendants( "SuppressTrimAnalysisWarnings" ) );
            foreach ( var property in project.Descendants() )
            {
                switch ( property.Name.LocalName.ToUpperInvariant() )
                {
                    case "ENABLETRIMANALYZER" or "ENABLESINGLEFILEANALYZER" or "ENABLEAOTANALYZER" or "ISTRIMMABLE" or "ISAOTCOMPATIBLE":
                        Assert.False( property.Value.Trim().Equals( "false", StringComparison.OrdinalIgnoreCase ), file );
                        break;
                    case "NOWARN" or "WARNINGSNOTASERRORS" or "WARNINGSASMESSAGES":
                        Assert.DoesNotMatch( @"(?i)\bIL\d{4}", property.Value );
                        break;
                }
            }
            if ( Path.GetExtension( file ) == ".csproj" && Path.GetRelativePath( Root, file ).Split( Path.DirectorySeparatorChar )[ 0 ] == "tests" )
            {
                Assert.DoesNotContain( project.Descendants(), node => node.Name.LocalName is "NoWarn" or "EnableTrimAnalyzer" or "EnableAotAnalyzer" );
            }
        } );
    }

    // #621. Inspect real syntax, including inactive editions, so sample strings cannot masquerade as suppressions.
    [ Fact ]
    public void OnlyNamedHelpersMayJustifyTrimSuppressions()
    {
        foreach ( var path in Files( "*.cs" ) )
        {
            var text = File.ReadAllText( path );
            if ( !text.Contains( "UnconditionalSuppressMessage", StringComparison.Ordinal ) && !text.Contains( "#pragma", StringComparison.Ordinal ) )
                continue;
            var root = SyntaxFactory.ParseCompilationUnit( text );
            var directives = root.DescendantTrivia().Where( item => item.IsDirective ).Select( item => item.GetStructure() ).ToArray();
            var branches = directives.OfType<DirectiveTriviaSyntax>().Where( item => item is ConditionalDirectiveTriviaSyntax or ElseDirectiveTriviaSyntax or EndIfDirectiveTriviaSyntax );
            var source = root.GetText().WithChanges( branches.Select( item => new TextChange( item.Span, "" ) ) );
            var unit = SyntaxFactory.ParseCompilationUnit( source.ToString() );
            foreach ( var pragma in unit.DescendantTrivia().Where( item => item.IsDirective ).Select( item => item.GetStructure() ).OfType<PragmaWarningDirectiveTriviaSyntax>().Where( item => item.DisableOrRestoreKeyword.IsKind( SyntaxKind.DisableKeyword ) ) )
            {
                Assert.NotEmpty( pragma.ErrorCodes );
                Assert.DoesNotContain( pragma.ErrorCodes, code => code.ToString().StartsWith( "IL", StringComparison.Ordinal ) );
            }
            foreach ( var attribute in unit.DescendantNodes().OfType<AttributeSyntax>() )
            {
                if ( attribute.Name.GetLastToken().ValueText is not ( "UnconditionalSuppressMessage" or "UnconditionalSuppressMessageAttribute" ) )
                    continue;
                Assert.True( attribute.Parent?.Parent is MethodDeclarationSyntax or LocalFunctionStatementSyntax, path );
                var arguments = attribute.ArgumentList!.Arguments;
                Assert.Matches( @"^IL\d+:[a-zA-Z]+$", arguments[ 1 ].Expression.GetFirstToken().ValueText );
                var reason = Assert.Single( arguments, arg => arg.NameEquals?.Name.Identifier.ValueText == "Justification" );
                Assert.False( string.IsNullOrWhiteSpace( reason.Expression.GetFirstToken().ValueText ), path );
            }
        }
    }

    // #576. Full browser trimming must work without rooted assemblies or reflection bindings.
    [ Fact ]
    public void BrowserUsesCompiledBindingsAndFullTrimming()
    {
        var browser = XElement.Load( Source( "Browser", "BookProof.Browser.csproj" ) );
        Assert.Equal( "true", browser.Descendants( "PublishTrimmed" ).Single().Value );
        Assert.Equal( "full", browser.Descendants( "TrimMode" ).Single().Value );
        Assert.Empty( browser.Descendants( "TrimmerRootAssembly" ) );
        Assert.Empty( browser.Descendants( "TreatWarningsAsErrors" ) );
        Assert.All( Files( "*.axaml" ), file => Assert.DoesNotMatch( @"\{(?:Binding|ReflectionBinding)[\s}]", File.ReadAllText( file ) ) );
    }
}
