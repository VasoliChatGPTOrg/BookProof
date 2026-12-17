using System.Xml.Linq;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace Vipl.BookProof.Build.Tests;

public sealed partial class MobileVersionTests
{
    private static string Source( string project, string file ) => Path.Combine( Root, "src", "BookProof." + project, file );

    private static CompilationUnitSyntax Parse( string project, string file ) =>
        SyntaxFactory.ParseCompilationUnit( File.ReadAllText( Source( project, file ) ) );

    private static ClassDeclarationSyntax MainActivity => Parse( "Android", "MainActivity.cs" )
        .DescendantNodes().OfType<ClassDeclarationSyntax>().Single( type => type.Identifier.ValueText == "MainActivity" );

    // #575, 0f99df20. Only an explicit emulator intent should request demo startup before Avalonia creates the view.
    [ Fact ]
    public void DemoIntentPrecedesViewCreation()
    {
        var method = MainActivity.Members.OfType<MethodDeclarationSyntax>().Single( member => member.Identifier.ValueText == "OnCreate" );
        var statements = method.Body!.Statements;
        var setup = SyntaxFactory.ParseStatement(
            """BookProofApp.StartupArguments = Intent?.GetBooleanExtra( "org.bookproof.app.demo", false ) == true ? [ "--demo" ] : [];""" );
        var creation = statements.First( statement => statement is ExpressionStatementSyntax
        {
            Expression: InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Expression: BaseExpressionSyntax, Name.Identifier.ValueText: "OnCreate" } }
        } );
        Assert.Contains( statements.TakeWhile( statement => statement != creation ), statement => SyntaxFactory.AreEquivalent( setup, statement ) );
    }

    // #575, mobile run 104. AppCompatActivity crashed under the platform Material theme.
    [ Fact ]
    public void LauncherUsesAppCompatWithoutAnActionBar()
    {
        var activity = MainActivity.AttributeLists.SelectMany( list => list.Attributes ).Single( attribute => attribute.Name.ToString() == "Activity" );
        var theme = activity.ArgumentList!.Arguments.Single( argument => argument.NameEquals?.Name.Identifier.ValueText == "Theme" );
        var value = Assert.IsType<LiteralExpressionSyntax>( theme.Expression ).Token.ValueText;
        Assert.StartsWith( "@style/Theme.AppCompat.", value );
        Assert.EndsWith( "NoActionBar", value );
    }

    private static Version Minimum( string head )
    {
        var project = XDocument.Load( Source( head, $"BookProof.{head}.csproj" ) );
        var value = Assert.Single( project.Descendants( "SupportedOSPlatformVersion" ) ).Value.Trim();
        return Version.Parse( value.Contains( '.' ) ? value : value + ".0" );
    }

    // #518, mobile run 54 required iOS 15 for the SDK. #516, run 59 required iOS 17 for the native PDFium library.
    [ Theory ]
    [ InlineData( 15 ) ]
    [ InlineData( 17 ) ]
    public void IosMeetsNativeAndSdkMinimums( int major ) => Assert.True( Minimum( "iOS" ) >= new Version( major, 0 ) );

    // #518, mobile run 55. UIKit requires a scene manifest and BookProof opens one workspace.
    [ Fact ]
    public void IosUsesOneScene()
    {
        var plist = XDocument.Load( Source( "iOS", "Info.plist" ) );
        var manifest = Value( plist.Root!.Element( "dict" )!, "UIApplicationSceneManifest" );
        Assert.Equal( "dict", manifest.Name.LocalName );
        Assert.Equal( "false", Value( manifest, "UIApplicationSupportsMultipleScenes" ).Name.LocalName );

        static XElement Value( XElement dictionary, string key ) =>
            dictionary.Elements( "key" ).Single( entry => entry.Value == key ).ElementsAfterSelf().First();
    }

    // #518, bb8bc064. Platform analyzers must see exactly the minimum supported by each mobile head.
    [ Theory ]
    [ InlineData( "Android" ) ]
    [ InlineData( "iOS" ) ]
    public void SharedCodeDeclaresTheHeadMinimum( string head )
    {
        var platform = head.ToLowerInvariant();
        var claims = Parse( "SingleView", "AssemblyInfo.cs" ).AttributeLists
            .SelectMany( list => list.Attributes )
            .Where( attribute => attribute.Name.ToString() == "SupportedOSPlatform" )
            .Select( attribute => Assert.IsType<LiteralExpressionSyntax>( Assert.Single( attribute.ArgumentList!.Arguments ).Expression ).Token.ValueText );
        var claim = Assert.Single( claims, value => value.StartsWith( platform, StringComparison.Ordinal ) );
        Assert.Equal( Minimum( head ), Version.Parse( claim[ platform.Length .. ] ) );
    }
}
