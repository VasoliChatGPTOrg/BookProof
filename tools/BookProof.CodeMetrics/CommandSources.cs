using System.Text.Json;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Vipl.BookProof.CodeMetrics;

// #471. The running host proves that a handler exists. Roslyn locates its source and the surfaces that mention its ID.
internal sealed class CommandSources
{
    private readonly Dictionary<string, string> _constants = [];
    private readonly HashSet<( string Surface, string Id )> _surfaces = [];
    private readonly Dictionary<string, HashSet<string>> _tables = [];
    private readonly Dictionary<string, HashSet<string>> _handlers = [];
    private readonly Dictionary<string, HashSet<string>> _placements = [];
    private readonly Dictionary<string, CompilationUnitSyntax> _files = [];
    private readonly Dictionary<string, string> _projects = [];
    private static readonly string[] Surfaces = [ "Ribbon", "Menu", "Workspaces", "Toolbar", "HistoryPanel" ];

    // #440: a command that also answers clicks, and a choice that a module keeps, state their ID as every other command of a module does.
    private static readonly string[] CommandTypes = [ "IStudioContentCommand", "ITextClickCommand", "IStudioChoiceCommand" ];

    internal CommandSources( string root )
    {
        var contracts = JsonElement.Parse( File.ReadAllBytes( Path.Combine( root, "tests/BookProof.Build.Tests/CommandBindings.json" ) ) );
        var owners = contracts.EnumerateObject().Select( pair => Path.GetFileName( pair.Name ) ).ToHashSet();
        foreach ( var file in Directory.EnumerateFiles( Path.Combine( root, "src" ), "*.cs", SearchOption.AllDirectories ) )
        {
            var path = Path.GetRelativePath( root, file ).Replace( '\\', '/' );
            if ( path.Split( '/' ).Any( part => part is "bin" or "obj" ) )
                continue;
            var name = Path.GetFileName( path );
            var surface = Surfaces.Any( part => path.Split( '/', 3 )[ 2 ].Contains( part, StringComparison.Ordinal ) );
            var source = File.ReadAllText( file );
            var provider = CommandTypes.Append( "IStudioCommandModule" ).Any( type => source.Contains( type, StringComparison.Ordinal ) );
            if ( !provider && !owners.Contains( name ) && !surface && !name.EndsWith( "Commands.cs", StringComparison.Ordinal )
                && !source.Contains( "Placement", StringComparison.Ordinal )
                && !source.Contains( "RibbonButton", StringComparison.Ordinal ) && !source.Contains( "RibbonChoiceMenu", StringComparison.Ordinal )
                && name is not ( "SourceViewCommands.cs" or "ReferenceSourceCommands.cs" or "ParagraphPropertyWorkflows.cs" or "StudioThemes.cs" or "StudioWindow.SourceEditing.cs" ) )
                continue;
            var unit = EditionSyntax.Parse( SourceText.From( source ) );
            _files[ name ] = unit;
            _projects[ name ] = path.Split( '/' )[ 1 ];
            IndexConstants( unit );
            // #704. The Shell menu section "save" shares its name with a command. Only placements count.
            if ( surface && name != "ShellMenu.cs" )
            {
                _placements[ name ] = Literals( unit ).ToHashSet();
            }
        }
        foreach ( var ( name, unit ) in _files )
        {
            var entries = IndexTables( name, unit );
            if ( owners.Contains( name ) )
            {
                _handlers[ name ] = entries;
            }
        }
        foreach ( var ( name, unit ) in _files )
        {
            if ( _handlers.TryGetValue( name, out var ids ) )
            {
                IndexRegistrations( ids, unit );
            }
            IndexModule( name, unit );
            IndexPlacements( name, unit );
        }
        IndexProjections();
    }

    internal IEnumerable<string> Handlers( string id ) => Matches( _handlers, id );

    /// <summary>The project that holds a handler file.</summary>
    internal string Project( string handler ) => _projects[ handler ];

    internal IEnumerable<string> Placements( string id ) => Matches( _placements, id );

    private static IEnumerable<string> Matches( Dictionary<string, HashSet<string>> index, string id ) =>
        index.Where( pair => pair.Value.Contains( id ) ).Select( pair => pair.Key ).Order( StringComparer.Ordinal );

    private static IEnumerable<string> Literals( Microsoft.CodeAnalysis.SyntaxNode node ) =>
        node.DescendantNodesAndSelf().OfType<LiteralExpressionSyntax>().Select( literal => literal.Token.Value ).OfType<string>();

    private void IndexConstants( CompilationUnitSyntax unit )
    {
        foreach ( var field in unit.DescendantNodes().OfType<FieldDeclarationSyntax>().Where( field => field.Modifiers.Any( token => token.ValueText == "const" ) ) )
        {
            foreach ( var variable in field.Declaration.Variables )
            {
                if ( variable.Initializer?.Value is LiteralExpressionSyntax { Token.Value: string id } && field.Parent is TypeDeclarationSyntax type )
                {
                    _constants[ type.Identifier.ValueText + "." + variable.Identifier.ValueText ] = id;
                }
            }
        }
    }

    private string? Resolve( ExpressionSyntax? expression )
    {
        if ( expression is LiteralExpressionSyntax { Token.Value: string id } )
            return id;
        if ( expression == null )
            return null;
        var type = expression.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault();
        var key = expression is IdentifierNameSyntax ? type?.Identifier.ValueText + "." + expression : expression.ToString();
        return _constants.GetValueOrDefault( key );
    }

    // #646. A module registers the IDs of its command lists, through a local function or in a loop over one of their tables.
    private void IndexRegistrations( HashSet<string> ids, CompilationUnitSyntax unit )
    {
        foreach ( var call in unit.DescendantNodes().OfType<InvocationExpressionSyntax>() )
        {
            var local = call.Expression is IdentifierNameSyntax function && function.Identifier.ValueText.StartsWith( "Register", StringComparison.Ordinal );
            if ( !local && call.Expression.ToString() is not ( "router.Register" or "_commandRouter.Register" or "register" ) )
                continue;
            foreach ( var loop in call.Ancestors().OfType<CommonForEachStatementSyntax>() )
            {
                ids.UnionWith( _tables.GetValueOrDefault( loop.Expression.ToString() ) ?? [] );
            }
            var key = call.ArgumentList.Arguments.FirstOrDefault()?.Expression;
            if ( Resolve( key ) is { } id )
            {
                ids.Add( id );
            }
            if ( key is CollectionExpressionSyntax collection )
            {
                foreach ( var item in collection.Elements.OfType<ExpressionElementSyntax>() )
                {
                    if ( Resolve( item.Expression ) is { } member )
                    {
                        ids.Add( member );
                    }
                }
            }
        }
    }

    private HashSet<string> IndexTables( string name, CompilationUnitSyntax unit )
    {
        var ids = new HashSet<string>();
        foreach ( var table in unit.DescendantNodes().OfType<CollectionExpressionSyntax>() )
        {
            if ( table.Parent is ArgumentSyntax || table.Parent is ArrowExpressionClauseSyntax )
                continue;
            var group = new HashSet<string>();
            foreach ( var item in table.Elements.OfType<ExpressionElementSyntax>() )
            {
                var key = item.Expression switch
                {
                    TupleExpressionSyntax tuple => tuple.Arguments[ name == "WorkspaceRegistry.cs" ? 1 : 0 ].Expression,
                    ImplicitObjectCreationExpressionSyntax creation => creation.ArgumentList.Arguments.FirstOrDefault()?.Expression,
                    _ => item.Expression
                };
                if ( Resolve( key ) is { } value )
                {
                    group.Add( value );
                }
            }
            ids.UnionWith( group );
            if ( table.Parent?.Parent is PropertyDeclarationSyntax property && property.Parent is TypeDeclarationSyntax type )
            {
                _tables[ type.Identifier.ValueText + "." + property.Identifier.ValueText ] = group;
            }
        }
        return ids;
    }

    private void IndexModule( string file, CompilationUnitSyntax unit )
    {
        foreach ( var type in unit.DescendantNodes().OfType<ClassDeclarationSyntax>() )
        {
            if ( type.BaseList?.Types.Any( item => CommandTypes.Contains( item.Type.ToString() ) ) == true )
            {
                var property = type.Members.OfType<PropertyDeclarationSyntax>().Single( item => item.Identifier.ValueText == "Id" );
                if ( Resolve( property.ExpressionBody?.Expression ) is { } command )
                {
                    Add( _handlers, file, command );
                }
            }
            if ( type.BaseList?.Types.Any( item => item.Type.ToString() == "IStudioCommandModule" ) != true )
                continue;
            foreach ( var tuple in type.DescendantNodes().OfType<TupleExpressionSyntax>() )
            {
                if ( tuple.Arguments[ 0 ].Expression is MemberAccessExpressionSyntax surface && surface.Expression.ToString() == "StudioCommandSurface"
                    && Resolve( tuple.Arguments[ 1 ].Expression ) is { } id )
                {
                    _surfaces.Add( ( surface.Name.Identifier.ValueText, id ) );
                }
            }
        }
    }

    // #704. ShellMenu.Section takes a section ID, rank and caption before its command rows.
    internal static IEnumerable<ExpressionSyntax> MenuCommands( CompilationUnitSyntax unit ) =>
        unit.DescendantNodes().OfType<InvocationExpressionSyntax>()
            .Where( call => call.Expression is IdentifierNameSyntax { Identifier.ValueText: "Section" } )
            .SelectMany( call => call.ArgumentList.Arguments.Skip( 3 ) )
            .Select( argument => argument.Expression ).OfType<TupleExpressionSyntax>()
            .Where( row => row.Arguments.Count == 3 )
            .Select( row => row.Arguments[ 0 ].Expression );

    private void IndexPlacements( string name, CompilationUnitSyntax unit )
    {
        if ( name == "ShellMenu.cs" )
        {
            foreach ( var command in MenuCommands( unit ) )
            {
                if ( Resolve( command ) is { } id )
                {
                    Add( _placements, name, id );
                }
            }
        }
        foreach ( var creation in unit.DescendantNodes().OfType<ObjectCreationExpressionSyntax>() )
        {
            if ( creation.ArgumentList is not { } arguments )
                continue;
            var type = creation.Type.ToString();
            if ( type is "MenuPlacement" or "PanelPlacement" or "RibbonButton" or "RibbonCheckBox" )
            {
                if ( Resolve( arguments.Arguments.ElementAtOrDefault( type is "RibbonButton" or "RibbonCheckBox" ? 0 : 1 )?.Expression ) is { } id )
                {
                    Add( _placements, name, id );
                }
            }
            if ( type == "RibbonChoiceMenu" )
            {
                foreach ( var tuple in arguments.Arguments.Select( arg => arg.Expression ).OfType<TupleExpressionSyntax>() )
                {
                    if ( Resolve( tuple.Arguments[ 1 ].Expression ) is { } id )
                    {
                        Add( _placements, name, id );
                    }
                }
            }
        }
    }

    private static void Add( Dictionary<string, HashSet<string>> index, string name, string id )
    {
        if ( !index.TryGetValue( name, out var ids ) )
        {
            index.Add( name, ids = [] );
        }
        ids.Add( id );
    }

    private void IndexProjections()
    {
        foreach ( var ( file, unit ) in _files )
        {
            foreach ( var access in unit.DescendantNodes().OfType<MemberAccessExpressionSyntax>() )
            {
                if ( access.Expression.ToString() == "StudioCommandSurface" && _placements.ContainsKey( file ) )
                {
                    foreach ( var ( surface, id ) in _surfaces )
                    {
                        if ( surface == access.Name.Identifier.ValueText )
                        {
                            Add( _placements, file, id );
                        }
                    }
                }
                if ( file == "AppearanceCommands.cs" && access.ToString() == "Languages.Select" &&
                    _tables.TryGetValue( "AppearanceCommands.Languages", out var languages ) )
                {
                    foreach ( var language in languages )
                    {
                        Add( _placements, file, language );
                    }
                }
                if ( access.ToString() == "StudioThemes.Choices" && file == "AppearanceCommands.cs" &&
                    access.Parent is ForEachStatementSyntax loop && loop.Statement.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>()
                        .Any( call => call.Expression.ToString() == "router.Register" && call.ArgumentList.Arguments.First().Expression.ToString() == loop.Identifier.ValueText + ".Command" ) )
                {
                    _handlers[ file ].UnionWith( Literals( _files[ "StudioThemes.cs" ] ).Where( value => value.StartsWith( "theme-", StringComparison.Ordinal ) ) );
                }
                if ( access.ToString() == "ValidationCategoryMenu.Choices" )
                {
                    _placements[ file ].UnionWith( _handlers[ "ProblemFilterCommands.cs" ].Where( key => key.StartsWith( "problem-category-", StringComparison.Ordinal ) ) );
                }
                if ( access.ToString() == "host.BuiltIn" && file == "WorkspaceLayoutPicker.cs" &&
                    _files[ "StudioWindow.WorkspaceRibbon.cs" ].DescendantNodes().OfType<MemberAccessExpressionSyntax>()
                        .Any( member => member.ToString() == "window.Workspaces.Choices" ) )
                {
                    _placements[ file ].UnionWith( _handlers[ "WorkspaceRegistry.cs" ] );
                }
            }
        }
        if ( _files[ "StudioWindow.SourceEditing.cs" ].DescendantNodes().OfType<InvocationExpressionSyntax>().Any( call => call.Expression.ToString() == "SourceFormattingMenu.Entries" ) )
        {
            foreach ( var spread in _files[ "SourceFormattingMenu.cs" ].DescendantNodes().OfType<SpreadElementSyntax>() )
            {
                if ( _tables.TryGetValue( spread.Expression.ToString(), out var group ) )
                {
                    _placements[ "SourceFormattingMenu.cs" ].UnionWith( group );
                }
            }
        }
    }
}
