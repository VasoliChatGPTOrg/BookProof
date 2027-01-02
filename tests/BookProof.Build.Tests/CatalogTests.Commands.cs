using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace Vipl.BookProof.Build.Tests;

public sealed partial class CatalogTests
{
    private static readonly JsonElement Contract = JsonElement.Parse( File.ReadAllBytes( Path.Combine( Repository.Root, "tests/BookProof.Build.Tests/CommandKeys.json" ) ) );
    private static readonly JsonElement Groups = Contract.GetProperty( "groups" );
    private static readonly HashSet<string> Interfaces = [ .. Names( Contract, "interfaceCatalogs" ) ];
    private static readonly Lazy<Dictionary<string, string>> Owners = new( DiscoverOwners );

    private static Dictionary<string, string> DiscoverOwners() => Interfaces
        .SelectMany( catalog => Entries( Catalogs[ catalog ] + ".resx" ).Keys.Select( key => ( key, catalog ) ) )
        .ToDictionary( pair => pair.key, pair => pair.catalog );

    private static readonly Lazy<Dictionary<string, HashSet<string>>> Commands = new( () => Groups.EnumerateObject()
        .ToDictionary( group => group.Name, group => Names( group.Value, "sources" ).SelectMany( path => ReadCommands( group.Name, path ) ).ToHashSet() ) );

    private static IEnumerable<string> Names( JsonElement element, string property ) =>
        element.GetProperty( property ).EnumerateArray().Select( value => value.GetString()! );

    public static TheoryData<string> CommandGroups => [ .. Groups.EnumerateObject().Select( group => group.Name ) ];

    // #649. Host lookup must not depend on registration order.
    [ Fact ]
    public void InterfaceKeysHaveExactlyOneOwner()
    {
        Assert.Equal( Names( Contract, "catalogs" ).Order(), Catalogs.Keys.Order() );
        Assert.True( Interfaces.IsProperSubsetOf( Catalogs.Keys ) );
        Assert.NotEmpty( Owners.Value );
    }

    // #646, #647, #651. Keep the original command titles and refusals when moving a table into a module.
    [ Theory, MemberData( nameof( CommandGroups ) ) ]
    public void CommandCaptionsResolveInTheHost( string group )
    {
        var contract = Groups.GetProperty( group );
        var required = Names( contract, "required" ).ToHashSet();
        var actual = Commands.Value[ group ];
        Assert.NotEmpty( required );
        Assert.Empty( required.Except( actual ) );
        if ( !contract.TryGetProperty( "allowAdditional", out var additional ) || !additional.GetBoolean() )
        {
            Assert.Empty( actual.Except( required ) );
        }
        if ( group == "Synchronization" )
        {
            Assert.Equal( 17, actual.Count );
        }
        Assert.Empty( actual.Except( Owners.Value.Keys ) );
        if ( group is not ( "TypographyCommand" or "InlineFormatting" or "StyleCommand" ) )
            return;

        foreach ( var key in actual )
        {
            Assert.Equal( key == "DuplicateStyle" ? "ShellText" : "FormattingText", Owners.Value[ key ] );
        }
    }

    // #646 and #704. Direct command declarations can carry an operation after their title and icon.
    [ Theory ]
    [ InlineData( "SourceTransform", "SourceTagPrompt.Wrap" ) ]
    [ InlineData( "ProofingScan", "ProofingDiagnosticKind.Spelling" ) ]
    public void ReadsCommandTitlesFromTypedOwnerTables( string group, string operation )
    {
        var owner = SyntaxFactory.ParseCompilationUnit( $$"""
            class Owner
            {
                static ImmutableArray<(string Id, string TitleKey, string Icon, object Operation)> Commands { get; } =
                    [ ("actual-id", "CommandCaption", "icon", {{operation}}) ];
                static ImmutableArray<(string Id, string Value, string Icon, object Operation)> Other { get; } =
                    [ ("other-id", "UnrelatedText", "icon", {{operation}}) ];
            }
            """ );
        var keys = owner.DescendantNodes().OfType<TupleExpressionSyntax>().Select( tuple => TupleKey( group, tuple ) ).ToArray();
        Assert.Collection( keys, key => Assert.Equal( "CommandCaption", key ), Assert.Null );
    }

    private static IEnumerable<string> ReadCommands( string group, string path )
    {
        var root = SyntaxFactory.ParseCompilationUnit( File.ReadAllText( Path.Combine( Repository.Root, "src", path ) ) );
        foreach ( var node in root.DescendantNodes() )
        {
            var key = node switch
            {
                InvocationExpressionSyntax call => CallKey( group, call ),
                TupleExpressionSyntax tuple when group != "BookSearch" => TupleKey( group, tuple ),
                ImplicitObjectCreationExpressionSyntax creation when group != "WorkspaceRibbon" || path.EndsWith( "/WorkspaceLayoutChoice.cs", StringComparison.Ordinal ) => CreationKey( group, creation.ArgumentList.Arguments ),
                MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "FormattingText" } } access
                    when group is "TypographyCommand" or "InlineFormatting" or "StyleCommand" => access.Name.Identifier.ValueText,
                SwitchExpressionArmSyntax { Expression: MemberAccessExpressionSyntax tab }
                    when path.EndsWith( "/PrintRibbon.cs", StringComparison.Ordinal ) && tab.Expression.ToString() == "StudioRibbonTab" => "PrintTab" + tab.Name.Identifier.ValueText,
                _ => null
            };
            if ( key != null && SyntaxFacts.IsValidIdentifier( key ) )
            {
                yield return key;
            }
        }
    }

    private static string? CallKey( string group, InvocationExpressionSyntax call )
    {
        var args = call.ArgumentList.Arguments;
        return call.Expression.ToString() switch
        {
            "text" when args.Count == 1 || group == "BookSearch" => KeyAt( args, 0 ),
            "_availability.Require" when group == "ReadingCommand" => KeyAt( args, args.Count - 1 ),
            "tools.Group" when group == "WorkspaceRibbon" => KeyAt( args, 0 ),
            "tools.Small" or "tools.Large" or "tools.Icon" when group == "WorkspaceRibbon" => KeyAt( args, 1 ),
            // #746. A split button or a menu states its caption first; the choices follow as pairs of caption and command.
            "tools.Split" or "tools.Menu" when group == "WorkspaceRibbon" => KeyAt( args, 0 ),
            "Section" when group == "WorkspaceRibbon" && args.FirstOrDefault()?.Expression is MemberAccessExpressionSyntax section
                && section.Expression.ToString() == "PrintRibbonSection" => "PrintGroup" + section.Name.Identifier.ValueText,
            _ => null
        };
    }

    private static string? TupleKey( string group, TupleExpressionSyntax tuple )
    {
        var args = tuple.Arguments;
        return group switch
        {
            "Severity" when args[ 0 ].Expression is LiteralExpressionSyntax => KeyAt( args, 2 ),
            "WorkspaceRibbon" => ( tuple.Parent?.Parent?.Parent as InvocationExpressionSyntax )?.Expression.ToString() switch
            {
                "tools.Pair" or "tools.Icons" => KeyAt( args, 1 ),
                "tools.Split" or "tools.Menu" => KeyAt( args, 0 ),
                _ => null
            },
            // #646. The shell states the title of a single command beside its category, so the ID is a member of the class that owns the command.
            "ShellCatalog" when args[ 0 ].Expression is MemberAccessExpressionSyntax => KeyAt( args, 1 ),
            "SourceTransform" or "ProofingScan" when args is [ { Expression: LiteralExpressionSyntax { Token.Value: string } }, _, _, { Expression: MemberAccessExpressionSyntax } ]
                && IsTypedCommandRow( tuple ) => KeyAt( args, 1 ),
            // #748. A command on a part of an image names the field of its dialog after its title and icon.
            "ObjectCommand" when args is [ { Expression: IdentifierNameSyntax }, _, _, { Expression: MemberAccessExpressionSyntax } ] => KeyAt( args, 1 ),
            _ when args[ 0 ].Expression is IdentifierNameSyntax && args.Count is 2 or 3 => KeyAt( args, 1 ),
            _ => null
        };
    }

    private static bool IsTypedCommandRow( TupleExpressionSyntax tuple ) =>
        tuple.Parent?.Parent?.Parent?.Parent is PropertyDeclarationSyntax
        {
            Type: GenericNameSyntax
            {
                Identifier.ValueText: "ImmutableArray",
                TypeArgumentList.Arguments:
                [
                    TupleTypeSyntax { Elements: [ { Identifier.ValueText: "Id" }, { Identifier.ValueText: "TitleKey" }, { Identifier.ValueText: "Icon" }, _ ] }
                ]
            }
        };

    private static string? CreationKey( string group, SeparatedSyntaxList<ArgumentSyntax> args ) => group switch
    {
        "Synchronization" or "PanelCommand" or "WorkspaceRibbon" => KeyAt( args, 1 ),
        "SourceCommand" or "TableCommand" when args.Count > 2 && args[ 1 ].Expression is MemberAccessExpressionSyntax operation
            && operation.Expression.ToString() is "SourceAction" or "TableOperation" => KeyAt( args, 2 ),
        _ => null
    };

    private static string? KeyAt( SeparatedSyntaxList<ArgumentSyntax> args, int index ) => args.ElementAtOrDefault( index )?.Expression switch
    {
        LiteralExpressionSyntax { Token.Value: string key } => key,
        InvocationExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "nameof" } } name
            when name.ArgumentList.Arguments.Single().Expression is MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText,
        _ => null
    };
}
