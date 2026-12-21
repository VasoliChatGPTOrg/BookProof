using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace Vipl.BookProof.Build.Tests;

// TD-81 (#634, #648). Follow the original 22 operations from dc266caf across the module boundaries.
public sealed class SessionLifecycleTests
{
    private static readonly Owner Window = ReadOwner( "App", "StudioWindow" );

    // #648 and #661 supersede the direct calls of #634: the replacement opens the views that the window features
    // registered, so an operation is reset from the replacement itself, from the retired workspace or from such a view.
    private static readonly string[] Views = Window.RegisteredViews( "SessionViews" );
    private static readonly string[] Roots = [ "ObserveFileSession", "RetireLiveWorkspace", .. Views ];

    // #648 ("explicit change notifications"). What the features registered to do when the shown document changes. These
    // are no roots of the reset checks: a reset reached only from a change would not run when the document is replaced.
    private static readonly string[] Reactions = Window.RegisteredReactions( "SessionViews" );

    [ Fact ]
    public void EveryWindowOperationHasAnExplicitSessionPolicy()
    {
        var replacement = Window.Reachable( Roots );
        Assert.Subset( replacement, new HashSet<string>( Roots ) );
        Assert.Subset( Window.Fields.Keys.ToHashSet(), new HashSet<string>
        {
            "_inputReplacement", "_reviewRefresh", "_liveProofing", "_pdfDisplayOperation", "_sourceCompletion", "_sourceWork"
        } );
        foreach ( var ( field, policy ) in Window.Fields )
        {
            const string kept = "// Session: kept, ";
            const string reset = "// Session: reset by ";
            Assert.True( policy.EndsWith( '.' ), $"{field} needs a session policy." );
            if ( policy.StartsWith( kept, StringComparison.Ordinal ) )
            {
                Assert.NotEmpty( policy[ kept.Length .. ^ 1 ].Trim() );
                continue;
            }

            Assert.StartsWith( reset, policy );
            var method = policy[ reset.Length .. ^ 1 ].Split( ',' )[ 0 ];
            Assert.Contains( method, replacement );
            Window.AssertCall( field, "Cancel", method );
        }
    }

    // #634. Both the window call and the cancellation inside the module must survive extraction.
    [ Theory ]
    [ InlineData( "DocumentSurfaces", "ResourcePreviewPresenter", "_resourcePreviewWork", "_resourcePreview", "Clear" ) ]
    [ InlineData( "EditorSurfaces", "ChangeNavigator", "_changeWork", "_changeNavigator", "Cancel" ) ]
    [ InlineData( "EditorSurfaces", "UniformComparisonLayout", "_uniformMatchWork", "_uniformLayout", "Reset" ) ]
    [ InlineData( "Navigation", "PositionStatusPresenter", "_positionWork", "PositionIndicator", "Cancel" ) ]
    [ InlineData( "PdfEvidence", "ScanTextLayer", "_pdfTextWork", "ScanText", "ForgetPdfText" ) ]
    [ InlineData( "Synchronization", "NavigationMapCache", "_navigationMapWork", "_maps", "Retire" ) ]
    // The replacement resets the coordinator, and its reset cancels the work. The row named Cancel, which the window
    // reached from the replacement only through the change refresh inside ObserveFileSession until #648 moved it out.
    [ InlineData( "Synchronization", "SyncCoordinator", "_syncWork", "_coordinator", "Reset" ) ]
    public void ReplacementCancelsModuleWork( string module, string owner, string field, string receiver, string reset )
    {
        Window.AssertCall( receiver, reset, Roots );
        var feature = ReadOwner( module, owner );
        Assert.Contains( field, feature.Fields.Keys );
        feature.AssertCall( field, "Cancel", reset );
    }

    // #648 and #661 ("no global fan-out list"). The owner of the replacement names no feature: it opens whatever the
    // features registered, and every registration is a window method that the reset checks in this class follow.
    [ Fact ]
    public void ReplacementOpensTheRegisteredViewsAndNamesNone()
    {
        Assert.NotEmpty( Views );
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
    [ Fact ]
    public void ReplacementDisposesThePreviousScope()
    {
        Window.AssertCall( "previous", "Dispose", "ObserveFileSession" );
        ReadOwner( "Shell", "SessionObservation" ).AssertCall( "view", "Dispose", "Dispose" );
        ReadOwner( "Shell", "SessionObservation" ).AssertCall( "Participants", "Dispose", "Dispose" );
        ReadOwner( "Modules", "SessionScope" ).AssertCall( "_scope", "Dispose", "Dispose" );
    }

    [ Theory ]
    [ InlineData( "Findings", "DraftReviewMonitor" ) ]
    [ InlineData( "Navigation", "FindSession" ) ]
    public void SessionParticipantsAreScoped( string module, string owner )
    {
        var calls = Repository.Parse( module, module + "Module.cs" ).DescendantNodes().OfType<InvocationExpressionSyntax>();
        var registration = SyntaxFactory.ParseName( $"AddScoped<ISessionParticipant<EditingSession>, {owner}>" );
        Assert.Contains( calls, call => call.Expression is MemberAccessExpressionSyntax access &&
            access.Name.IsEquivalentTo( registration ) );
    }

    // #648. Scoped operations and work retained for a snapshot or application lifetime all end with their owner.
    [ Theory ]
    [ InlineData( "Findings", "DraftReviewMonitor", "_refresh" ) ]
    [ InlineData( "Navigation", "FindSession", "_work" ) ]
    [ InlineData( "PrintSetup", "PrintWorkspace", "_printPreviewRefresh" ) ]
    [ InlineData( "PrintSetup", "PrintWorkspace", "_printOutput" ) ]
    [ InlineData( "Review", "ChangeTypeAnalysis", "_work" ) ]
    [ InlineData( "Review", "ReviewWorkflow", "_reviewActions" ) ]
    [ InlineData( "Review", "ReviewWorkflow", "_reviewBatches" ) ]
    [ InlineData( "Shell", "WorkspaceRecovery", "_recoveryWork" ) ]
    [ InlineData( "Zotero", "ZoteroConnectionWorkflow", "_zoteroWebWork" ) ]
    public void OwnerDisposesItsOperation( string module, string owner, string field )
    {
        var feature = ReadOwner( module, owner );
        Assert.Contains( field, feature.Fields.Keys );
        feature.AssertCall( field, "Dispose", "Dispose" );
    }

    // #667. A call on another object or text resembling a call cannot establish a reset path.
    [ Fact ]
    public void ReachabilityFollowsOnlyLocalCalls()
    {
        var source = SyntaxFactory.ParseCompilationUnit( """
            class Example
            {
                void Start() { other.Reset(); Log("Reset()"); this.Local(); }
                void Local() => Start();
                void Reset() => work.Cancel();
            }
            """ );
        var owner = new Owner( source.DescendantNodes().OfType<MethodDeclarationSyntax>().ToLookup( method => method.Identifier.Text ), [] );
        Assert.Equal( 2, owner.Reachable( "Start" ).Count );
        Assert.DoesNotContain( "Reset", owner.Reachable( "Start" ) );
    }

    private static Owner ReadOwner( string module, string owner )
    {
        var options = new CSharpParseOptions( LanguageVersion.Preview,
            preprocessorSymbols: [ "BOOKPROOF_PUBLISHING", "BOOKPROOF_REFERENCES", "BOOKPROOF_ZOTERO" ] );
        var members = Directory.EnumerateFiles( Repository.Source( module, "" ), "*.cs", SearchOption.AllDirectories )
            .Where( path => !path.Split( Path.DirectorySeparatorChar ).Any( part => part is "obj" or "bin" ) )
            .Select( File.ReadAllText )
            .Where( text => text.Contains( owner, StringComparison.Ordinal ) )
            .SelectMany( text => SyntaxFactory.ParseCompilationUnit( text, options: options ).DescendantNodes().OfType<ClassDeclarationSyntax>() )
            .Where( type => type.Identifier.ValueText == owner )
            .SelectMany( type => type.Members )
            .ToArray();
        var fields = members.OfType<FieldDeclarationSyntax>()
            .Where( field => field.Declaration.Type.GetLastToken().ValueText == "LatestOperation" )
            .SelectMany( field => field.Declaration.Variables, ( field, variable ) => ( field, variable ) )
            .ToDictionary( item => item.variable.Identifier.ValueText,
                item => item.field.GetLeadingTrivia()
                .LastOrDefault( trivia => trivia.IsKind( SyntaxKind.SingleLineCommentTrivia ) ).ToString().Trim() );
        return new Owner( members.OfType<MethodDeclarationSyntax>().ToLookup( method => method.Identifier.ValueText ), fields );
    }

    private sealed record Owner( ILookup<string, MethodDeclarationSyntax> Methods, Dictionary<string, string> Fields )
    {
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

        internal void AssertCall( string receiver, string action, params string[] roots ) =>
            Assert.True( Reaches( receiver, action, 0, roots ), $"{string.Join( ", ", roots )} must reach {receiver}.{action}()." );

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
