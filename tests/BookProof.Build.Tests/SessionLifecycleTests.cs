using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace Vipl.BookProof.Build.Tests;

// TD-81 (#634, #648). Follow the original 22 operations from dc266caf across the module boundaries, and every later one.
public sealed class SessionLifecycleTests
{
    private const string Kept = "// Session: kept, ";
    private const string Reset = "// Session: reset by ";
    private const string Participant = "ISessionParticipant<EditingSession>";

    private static readonly CSharpParseOptions Options = new( LanguageVersion.Preview,
        preprocessorSymbols: [ "BOOKPROOF_PUBLISHING", "BOOKPROOF_REFERENCES", "BOOKPROOF_ZOTERO" ] );

    /// <summary>The classes of the application by module and name, each with all its parts.</summary>
    private static readonly Dictionary<( string Module, string Name ), Owner> Owners = Repository.Files( "*.cs" )
        .Select( path => ( Path: path, Folders: Path.GetRelativePath( Repository.Root, path ).Split( Path.DirectorySeparatorChar ) ) )
        .Where( file => file.Folders[ 0 ] == "src" )
        .SelectMany( file => Classes( File.ReadAllText( file.Path ) ), ( file, type ) => ( Module: file.Folders[ 1 ][ "BookProof.".Length .. ], Type: type ) )
        .GroupBy( part => ( part.Module, part.Type.Identifier.ValueText ), part => part.Type )
        .ToDictionary( parts => parts.Key, parts => new Owner( [ .. parts ] ) );

    private static readonly Owner Window = Owners[ ( "App", "StudioWindow" ) ];

    // #648 and #661 supersede the direct calls of #634: the replacement opens the views that the window features
    // registered, so an operation is reset from the replacement itself, from the retired workspace or from such a view.
    private static readonly string[] Views = Window.RegisteredViews( "SessionViews" );
    private static readonly string[] Roots = [ "ObserveFileSession", "RetireLiveWorkspace", .. Views ];

    // #648 ("explicit change notifications"). What the features registered to do when the shown document changes. These
    // are no roots of the reset checks: a reset reached only from a change would not run when the document is replaced.
    private static readonly string[] Reactions = Window.RegisteredReactions( "SessionViews" );

    public static TheoryData<string, string, string> OperationRows =>
        [ .. Owners.SelectMany( owner => owner.Value.Operations.Keys, ( owner, operation ) => ( owner.Key.Module, owner.Key.Name, operation ) ) ];

    // #634 ("The new check fails when a LatestOperation is added without a classification"). Since #643 most operations
    // belong to a module, so the source tree supplies the rows. An operation ends with its owner (#648). The comment beside
    // it says what a replacement of the session does to it, unless the owner itself ends with the session.
    [ Theory ]
    [ MemberData( nameof( OperationRows ) ) ]
    public void EveryOperationHasAnExplicitSessionPolicy( string module, string name, string field )
    {
        var problem = PolicyProblem( module, name, Owners[ ( module, name ) ], field );
        Assert.True( problem is null, problem );
    }

    // #634. A policy that is missing, gives no reason or names a reset that does not happen is refused.
    [ Theory ]
    [ InlineData( "", "needs a session policy" ) ]
    [ InlineData( "// Session: kept, .", "needs a session policy" ) ]
    [ InlineData( "// Session: reset by Stop", "needs a session policy" ) ]
    [ InlineData( "// Session: reset by Show.", "Show must reach _work.Cancel()" ) ]
    [ InlineData( "// Session: reset by Stop.", "must reach Example.Stop()" ) ]
    public void AnIncompletePolicyIsRefused( string policy, string problem )
    {
        var owner = new Owner( [ .. Classes( $$"""
            class Example
            {
                {{policy}}
                LatestOperation _work = new();
                void Show() { }
                void Stop() => _work.Cancel();
                void Dispose() => _work.Dispose();
            }
            """ ) ] );
        Assert.Contains( problem, PolicyProblem( "Example", "Example", owner, "_work" ) );
    }

    // #634 and #581. The window reaches the operations of the scan's text through the scan it holds. Such a reset counts only when the
    // method that the replacement calls performs it.
    [ Theory ]
    [ InlineData( "Clear", true ) ]
    [ InlineData( "Detach", false ) ]
    public void AResetThroughTheHolderOfAnObjectCounts( string called, bool expected )
    {
        Owner window = new( [ .. Classes( $$"""class Window { Scan Pages; void Retire() => Pages.{{called}}(); }""" ) ] ),
            scan = new( [ .. Classes( "class Scan { Layer Text; void Clear() => Text.Stop(); void Detach() { } }" ) ] );
        Assert.Equal( expected, window.ResetsThrough( scan, "Scan", "Layer", "Stop", "Retire" ) );
    }

    // dc266caf. A replacement resets these. Keeping one of them needs a changed requirement, not only another comment.
    [ Fact ]
    public void TheOriginalResetsRemain()
    {
        var resets = Owners.Values
            .SelectMany( owner => owner.Operations )
            .Where( operation => operation.Value.StartsWith( Reset, StringComparison.Ordinal ) )
            .Select( operation => operation.Key );
        Assert.Subset( resets.ToHashSet(), new HashSet<string>
        {
            "_changeWork", "_liveProofing", "_navigationMapWork", "_pdfDisplayOperation", "_pdfTextWork", "_positionWork",
            "_resourcePreviewWork", "_sourceCompletion", "_sourceWork", "_syncWork", "_uniformMatchWork"
        } );
    }

    // #648 and #661 ("no global fan-out list"). The owner of the replacement names no feature: it opens whatever the
    // features registered, and every registration is a window method that the reset checks in this class follow.
    [ Fact ]
    public void ReplacementOpensTheRegisteredViewsAndNamesNone()
    {
        Assert.NotEmpty( Views );
        Assert.Subset( Window.Reachable( Roots ), Roots.ToHashSet() );
        Assert.Equal( Views.Length, Views.Distinct().Count() );
        Assert.True( Window.Reaches( "SessionViews", "OpenIn", 1, "ObserveFileSession" ), "ObserveFileSession must open the registered views." );
        Assert.Empty( Window.Reachable( "ObserveFileSession" ).Intersect( Views ) );
    }

    // #648 ("explicit change notifications"; "avoid bus as RPC or implicit ordering"). The owner of the change delivery
    // names no feature: each feature follows a change through the view it registered, as a window method registered once.
    [ Fact ]
    public void ChangeDeliveryNamesNoRegisteredReaction()
    {
        Assert.NotEmpty( Reactions );
        Assert.Equal( Reactions.Length, Reactions.Distinct().Count() );
        Assert.Empty( Window.Reachable( "RefreshSession" ).Intersect( Reactions ) );
    }

    // #648. The retiring session releases its participants through the scope, and the window views with them.
    [ Theory ]
    [ InlineData( "App", "StudioWindow", "ObserveFileSession", "previous" ) ]
    [ InlineData( "Shell", "SessionObservation", "Dispose", "view" ) ]
    [ InlineData( "Shell", "SessionObservation", "Dispose", "Participants" ) ]
    [ InlineData( "Modules", "SessionScope", "Dispose", "_scope" ) ]
    public void ReplacementDisposesThePreviousScope( string module, string name, string method, string receiver ) =>
        Assert.True( Owners[ ( module, name ) ].Reaches( receiver, "Dispose", 0, method ), $"{method} must reach {receiver}.Dispose()." );

    // #667. A call on another object or text resembling a call cannot establish a reset path.
    [ Fact ]
    public void ReachabilityFollowsOnlyLocalCalls()
    {
        var owner = new Owner( [ .. Classes( """
            class Example
            {
                void Start() { other.Reset(); Log("Reset()"); this.Local(); }
                void Local() => Start();
                void Reset() => work.Cancel();
            }
            """ ) ] );
        Assert.Equal( 2, owner.Reachable( "Start" ).Count );
        Assert.DoesNotContain( "Reset", owner.Reachable( "Start" ) );
    }

    // #484 (CA2213, "every disposable field is released") and #581. CA2213 does not see what a property creates for itself on
    // first use, so the window hands each such owner to its owned resources, which end with the window.
    [ Fact ]
    public void TheWindowOwnsWhatItCreatesOnFirstUse()
    {
        var released = Owners.Where( owner => owner.Value.IsReleased ).Select( owner => owner.Key.Name ).ToHashSet( StringComparer.Ordinal );
        var created = Window.CreatedOnFirstUse.Where( item => released.Contains( item.Type ) ).ToArray();
        Assert.NotEmpty( created );
        Assert.Empty( created.Where( item => !item.Owned ).Select( item => item.Type ) );
    }

    private static IEnumerable<ClassDeclarationSyntax> Classes( string source ) =>
        SyntaxFactory.ParseCompilationUnit( source, options: Options ).DescendantNodes().OfType<ClassDeclarationSyntax>();

    /// <summary>Why the session policy of an operation is missing or does not hold, or null.</summary>
    private static string? PolicyProblem( string module, string name, Owner owner, string field )
    {
        if ( !owner.Reaches( field, "Dispose", 0, "Dispose" ) )
            return $"{name}.Dispose must reach {field}.Dispose().";
        if ( owner.EndsWithSession )
            return Registers( module, $"AddScoped<{Participant}, {name}>" ) ? null : $"{module}Module must register {name} in the session scope.";
        var policy = owner.Operations[ field ] is [ .. var stated, '.' ] ? stated : "";
        if ( policy.StartsWith( Kept, StringComparison.Ordinal ) && policy.Length > Kept.Length )
            return null;
        if ( !policy.StartsWith( Reset, StringComparison.Ordinal ) )
            return $"{name}.{field} needs a session policy: \"{Reset}Method.\" or \"{Kept}reason.\"";
        var method = policy[ Reset.Length .. ].Split( ',' )[ 0 ];
        if ( !owner.Reaches( field, "Cancel", 0, method ) )
            return $"{name}.{method} must reach {field}.Cancel().";
        var replaced = ReferenceEquals( owner, Window ) ? Window.Reachable( Roots ).Contains( method )
            : Window.Resets( name, method, Roots ) || Owners.Any( holder => holder.Key.Module == module && Window.ResetsThrough( holder.Value, holder.Key.Name, name, method, Roots ) );
        return replaced ? null : $"The replacement of a session must reach {name}.{method}().";
    }

    private static bool Registers( string module, string registration )
    {
        var expected = SyntaxFactory.ParseName( registration );
        return Repository.Parse( module, module + "Module.cs" )
            .DescendantNodes()
            .OfType<InvocationExpressionSyntax>()
            .Any( call => call.Expression is MemberAccessExpressionSyntax access && access.Name.IsEquivalentTo( expected ) );
    }

    private sealed class Owner( ClassDeclarationSyntax[] parts )
    {
        private readonly MemberDeclarationSyntax[] _members = [ .. parts.SelectMany( part => part.Members ) ];

        private ILookup<string, MethodDeclarationSyntax> Methods => field ??= _members.OfType<MethodDeclarationSyntax>()
            .ToLookup( method => method.Identifier.ValueText );

        internal bool EndsWithSession => parts.Any( part => part.BaseList?.Types.Any( type => type.Type.ToString() == Participant ) == true );

        /// <summary>The operations this class holds in a field, each with the comment beside it.</summary>
        internal Dictionary<string, string> Operations => field ??= _members.OfType<FieldDeclarationSyntax>()
            .Where( held => Declares( held.Declaration.Type, "LatestOperation" ) )
            .SelectMany( held => held.Declaration.Variables, ( held, variable ) => ( held, variable ) )
            .ToDictionary( item => item.variable.Identifier.ValueText,
                item => item.held.GetLeadingTrivia()
                .LastOrDefault( trivia => trivia.IsKind( SyntaxKind.SingleLineCommentTrivia ) ).ToString().Trim() );

        internal bool IsReleased => Methods[ "Dispose" ].Any( method => method.ParameterList.Parameters.Count == 0 );

        /// <summary>The types that properties of this class create in their own storage, and whether the owned resources take them over.</summary>
        internal IEnumerable<( string Type, bool Owned )> CreatedOnFirstUse =>
            from property in _members.OfType<PropertyDeclarationSyntax>()
            let created = property.ExpressionBody?.Expression as AssignmentExpressionSyntax
            where created?.Left is FieldExpressionSyntax
            select ( property.Type.GetFirstToken().ValueText, created.Right is InvocationExpressionSyntax { Expression: var method } && method.ToString() == "_owned.Add" );

        /// <summary>Whether the roots call the method on an object of the given type that this class holds.</summary>
        internal bool Resets( string type, string method, params string[] roots ) => Holders( type ).Any( holder => Reaches( holder, method, 0, roots ) );

        /// <summary>Whether the roots call a method of an object they hold that in turn resets what that object holds.</summary>
        internal bool ResetsThrough( Owner holder, string holderType, string type, string method, params string[] roots ) =>
            holder.Methods.Any( reset => holder.Resets( type, method, reset.Key ) && Resets( holderType, reset.Key, roots ) );

        /// <summary>The fields and properties of this class that hold an object of the given type.</summary>
        private IEnumerable<string> Holders( string type ) => _members.SelectMany( member => member switch
        {
            FieldDeclarationSyntax held when Declares( held.Declaration.Type, type ) => held.Declaration.Variables.Select( variable => variable.Identifier.ValueText ),
            PropertyDeclarationSyntax held when Declares( held.Type, type ) => [ held.Identifier.ValueText ],
            _ => []
        } );

        private static bool Declares( TypeSyntax declared, string type ) => declared.ToString().TrimEnd( '?' ) == type;

        internal HashSet<string> Reachable( params string[] roots )
        {
            var seen = new HashSet<string>();
            var pending = new Stack<string>( roots );
            while ( pending.TryPop( out var name ) )
            {
                if ( !Methods.Contains( name ) || !seen.Add( name ) )
                {
                    continue;
                }

                foreach ( var call in Calls( name ) )
                {
                    switch ( call.Expression )
                    {
                        case SimpleNameSyntax local:
                            pending.Push( local.Identifier.ValueText );
                            break;
                        case MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax } member:
                            pending.Push( member.Name.Identifier.ValueText );
                            break;
                    }
                }
            }

            return seen;
        }

        internal bool Reaches( string receiver, string action, int arguments, params string[] roots ) => Reachable( roots )
            .SelectMany( Calls )
            .Any( call => call.ArgumentList.Arguments.Count == arguments && call.Expression switch
            {
                MemberAccessExpressionSyntax access => access.Expression.ToString() == receiver && access.Name.Identifier.ValueText == action,
                MemberBindingExpressionSyntax binding => binding.Name.Identifier.ValueText == action &&
                    binding.FirstAncestorOrSelf<ConditionalAccessExpressionSyntax>()?.Expression.ToString() == receiver,
                _ => false
            } );

        /// <summary>
        /// The methods this owner registered to start its session views. A registration that is not a method of the
        /// owner would escape the reset checks, so anything else fails here.
        /// </summary>
        internal string[] RegisteredViews( string registry ) => Registered( registry, "Add", 0 );

        /// <summary>The methods this owner registered to follow a change of the document, beside a start or alone.</summary>
        internal string[] RegisteredReactions( string registry ) => [ .. Registered( registry, "Add", 1 ), .. Registered( registry, "OnChange", 0 ) ];

        private string[] Registered( string registry, string registration, int position ) =>
        [
            .. Methods
                .SelectMany( overloads => overloads )
                .SelectMany( method => method.DescendantNodes().OfType<InvocationExpressionSyntax>() )
                .Where( call => call.Expression is MemberAccessExpressionSyntax access && access.Name.Identifier.ValueText == registration &&
                    access.Expression.ToString() == registry && call.ArgumentList.Arguments.Count > position )
                .Select( call => call.ArgumentList.Arguments[ position ].Expression is IdentifierNameSyntax view && Methods.Contains( view.Identifier.ValueText )
                    ? view.Identifier.ValueText
                    : throw new InvalidOperationException( $"{call} must register a method of the owner." ) )
        ];

        private IEnumerable<InvocationExpressionSyntax> Calls( string name ) =>
            Methods[ name ].SelectMany( method => method.DescendantNodes().OfType<InvocationExpressionSyntax>() );
    }
}
