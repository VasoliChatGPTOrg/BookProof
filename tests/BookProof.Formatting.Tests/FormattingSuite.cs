using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Catalog.TestFixtures;
using Vipl.BookProof.Modules;
using Vipl.BookProof.TestFixtures;
using Xunit;

namespace Vipl.BookProof.Formatting.Tests;

public sealed partial class FormattingSuite : BookFixtureSuite
{
    private static Task<Book> Sample( string name ) => Book.LoadAsync( Path.Combine( AppContext.BaseDirectory, "Samples", name ), ct: TestContext.Current.CancellationToken );

    private const string Chapter = "text.xhtml";
    private const BookSide Revision = BookSide.Revision;
    /// <summary>Control the editor handoff without a dispatcher thread or a timing assumption.</summary>
    private sealed class Schedule : IDraftStyleScheduler
    {
        internal Func<CancellationToken, Task> Delay { get; set; } = _ => Task.CompletedTask;
        internal Action? BeforeApply { get; set; }

        public Task WaitAsync( CancellationToken cancellation ) => Delay( cancellation );

        public Task<bool> DispatchAsync( Func<bool> apply )
        {
            BeforeApply?.Invoke();
            return Task.FromResult( apply() );
        }
    }

    // #233 (1dbdf996). Persist two uses of a generated class. Edit just the first run to trigger local cleanup.
    private static async Task<( EditingSession Session, SourceBuffer Buffer )> Draft()
    {
        var book = await ChapterBook( ( Chapter, "<p id='sample'>before</p>" ) );
        var seed = new EditingSession();
        seed.SetBook( Revision, book );
        var paragraph = seed.Open( Revision, Chapter );
        Dictionary<string, string> properties = new()
        {
            [ CssProperties.FontSize ] = "24pt"
        };
        await seed.ApplyParagraphPropertiesAsync( new( Revision, Chapter, 0, paragraph.Revision ), [ 0 ], properties, ct: TestContext.Current.CancellationToken );
        var styled = seed.Project.After!;
        var xml = XDocument.Parse( styled.GetDocumentSource( Chapter ), LoadOptions.PreserveWhitespace );
        var element = xml.Descendants().Single( node => node.Attribute( "id" )?.Value == "sample" );
        var classes = element.Attribute( "class" )!;
        var span = element.Name.Namespace + "span";
        element.ReplaceNodes( new XElement( span, classes, "before" ), new XElement( span, classes, " two" ) );
        classes.Remove();
        await styled.ReplaceDocumentSourceAsync( Chapter, xml.ToString( SaveOptions.DisableFormatting ), ct: TestContext.Current.CancellationToken );
        var session = new EditingSession();
        session.SetBook( Revision, styled );
        var buffer = session.Open( Revision, Chapter );
        session.UpdateDraft( buffer, buffer.Draft.Replace( "before", "one", StringComparison.Ordinal ) );
        return ( session, buffer );
    }

    // #649 and #477. The module reads its own catalog in the current interface language, so a test switches the
    // language and compares with the entry of that language instead of injecting a lookup.
    private static void Speak( string language ) => CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( language );

    private static string English( string key ) => Entry( key, CultureInfo.InvariantCulture );

    private static string Serbian( string key ) => Entry( key, CultureInfo.GetCultureInfo( "sr-Latn" ) );

    private static string Entry( string key, CultureInfo language ) => FormattingText.Resources.GetString( key, language ) ?? throw new InvalidDataException( key );

    private static Task CheckNewerDraft( Schedule schedule, IServiceScopeFactory factory, Action<Action> scheduleEdit ) => WithDraft( schedule,
        factory,
        async ( session, buffer, worker ) =>
    {
        var draft = buffer.Draft.Replace( "one", "updated", StringComparison.Ordinal );
        scheduleEdit( () => session.UpdateDraft( buffer, draft ) );
        await worker.QueueAsync( _ => throw new InvalidOperationException() );
        Assert.True( buffer.Draft == draft && !session.CanUndo );
        schedule.BeforeApply = null;
        schedule.Delay = _ => Task.CompletedTask;
        await worker.QueueAsync( session.ApplyDraftStyleOptimization );
        Assert.Contains( ">updated two</span>", buffer.Draft, StringComparison.Ordinal );
    } );

    private static async Task WithDraft( Schedule schedule, IServiceScopeFactory factory, Func<EditingSession, SourceBuffer, DraftStyleOptimizer, Task> exercise )
    {
        var ( session, buffer ) = await Draft();
        using var scope = new SessionScope<EditingSession>( factory, session );
        schedule.BeforeApply = null;
        schedule.Delay = _ => Task.CompletedTask;
        await exercise( session, buffer, scope.Find<DraftStyleOptimizer>()! );
    }

    // #646 and #677. Use the latest selection and CSS values, even if the picker opened before a selection change.
    [ Fact( DisplayName = "Font actions share availability and preserve the selected value and command" ) ]
    public async Task FontActions()
    {
        var blocked = true;
        var smallCaps = false;
        var inspected = 0;
        List<( string Id, string Property, string Value )> changes = [];
        CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
        FontCommands commands = new( up => up ? "18px" : "14px",
            () => smallCaps,
            ( id, property, value ) =>
        {
            changes.Add( ( id, property, value ) );
            return Task.CompletedTask;
        },
            () => inspected ++ );
        commands.Register( router, () => blocked ? "selection" : null );
        Assert.True( await router.ExecuteAsync( "font-size-increase" ) == "selection" && inspected == 0 );
        blocked = false;
        Assert.True( await router.ExecuteAsync( "font-family:Example Book" ) is null );
        Assert.True( changes.Single() == ( "font-family:Example Book", "font-family", "\"Example Book\"" ) );
        Assert.True( await router.ExecuteAsync( "font-size-decrease" ) is null && changes.Last().Value == "14px" );
        Assert.True( await router.ExecuteAsync( "small-caps" ) is null && changes.Last().Value == "small-caps" );
        smallCaps = true;
        Assert.True( await router.ExecuteAsync( "small-caps" ) is null && changes.Last().Value == "normal" && inspected == 3 );
    }

    // #649, #521 and #677. Formatting owns its interface text: both Serbian scripts translate every entry with
    // the same placeholders, and the two languages a test switches between really differ.
    [ Fact( DisplayName = "Formatting translates every interface template in both Serbian scripts" ) ]
    public async Task SerbianCatalog()
    {
        await SerbianCatalogChecks.Verify( FormattingText.Resources );
    }

    [ Fact( DisplayName = "Formatting reads its catalog in the current interface language" ) ]
    public void CurrentLanguage()
    {
        const string key = nameof( FormattingText.SelectTextForInlineFormatting );
        Speak( "sr-Latn" );
        Assert.True( FormattingText.SelectTextForInlineFormatting == Serbian( key ) && Serbian( key ) != English( key ) );
        Speak( "sr-Cyrl" );
        Assert.True( FormattingText.SelectTextForInlineFormatting != Serbian( key ) && FormattingText.SelectTextForInlineFormatting != English( key ) );
        Speak( "en" );
        Assert.True( FormattingText.SelectTextForInlineFormatting == English( key ) );
    }

    // #648 (c30f79b4) and #233. A real cleanup stays local and is retried if the editor was busy.
    [ Fact( DisplayName = "A declined cleanup is offered again without modifying the book or history" ) ]
    public async Task DeferredCleanup()
    {
        var schedule = new Schedule();
        var services = new ServiceCollection();
        services.AddSingleton<IDraftStyleScheduler>( schedule );
        await using var host = ModuleComposition.Build( services, [ new FormattingModule() ] );
        var factory = host.GetRequiredService<IServiceScopeFactory>();
        await WithDraft( schedule,
            factory,
            async ( session, buffer, worker ) =>
        {
            var original = session.Project.After!.GetDocumentSource( Chapter );
            var source = buffer.Draft;
            var offered = 0;
            await worker.QueueAsync( _ =>
            {
                offered ++;
                return false;
            } );
            Assert.True( offered == 1 && source == buffer.Draft && worker.TrackedBufferCount == 1 );
            await worker.QueueAsync( session.ApplyDraftStyleOptimization );
            Assert.Contains( ">one two</span>", buffer.Draft, StringComparison.Ordinal );
            await worker.QueueAsync( _ => throw new InvalidOperationException() );
            Assert.True( !session.CanUndo && session.Project.After.GetDocumentSource( Chapter ) == original );
        } );
    }

    // #648 and #233 (1dbdf996). A keystroke arriving during the delay must receive its own quiet period.
    [ Fact( DisplayName = "A newer edit cannot inherit a previous draft's elapsed delay" ) ]
    public async Task NewerEdit()
    {
        var schedule = new Schedule();
        var services = new ServiceCollection();
        services.AddSingleton<IDraftStyleScheduler>( schedule );
        await using var host = ModuleComposition.Build( services, [ new FormattingModule() ] );
        var factory = host.GetRequiredService<IServiceScopeFactory>();
        await CheckNewerDraft( schedule, factory, edit => schedule.Delay = _ =>
        {
            edit();
            return Task.CompletedTask;
        } );
    }

    // #648. Delivery can reach the dispatcher before the host publishes a newer draft's change.
    [ Fact( DisplayName = "A late cleanup never enters the editor callback after a newer draft" ) ]
    public async Task DelayedCleanup()
    {
        var schedule = new Schedule();
        var services = new ServiceCollection();
        services.AddSingleton<IDraftStyleScheduler>( schedule );
        await using var host = ModuleComposition.Build( services, [ new FormattingModule() ] );
        var factory = host.GetRequiredService<IServiceScopeFactory>();
        await CheckNewerDraft( schedule, factory, edit => schedule.BeforeApply = edit );
    }

    // #648 and #233. A dispatcher callback can outlive its own window, even when its successor shares the project.
    [ Fact( DisplayName = "Closing one window during dispatch leaves a second window able to clean the draft" ) ]
    public async Task WindowClosed()
    {
        var schedule = new Schedule();
        var services = new ServiceCollection();
        services.AddSingleton<IDraftStyleScheduler>( schedule );
        await using var host = ModuleComposition.Build( services, [ new FormattingModule() ] );
        var factory = host.GetRequiredService<IServiceScopeFactory>();
        await WithDraft( schedule,
            factory,
            async ( session, buffer, worker ) =>
        {
            using var other = new SessionScope<EditingSession>( factory, session );
            var peer = other.Find<DraftStyleOptimizer>()!;
            schedule.BeforeApply = other.Dispose;
            var source = buffer.Draft;
            await peer.QueueAsync( _ => throw new InvalidOperationException() );
            Assert.True( peer.TrackedBufferCount == 0 && buffer.Draft == source );
            schedule.BeforeApply = null;
            await worker.QueueAsync( session.ApplyDraftStyleOptimization );
            Assert.True( buffer.Draft != source && !session.CanUndo );
        } );
    }

    // #648 and #634. Dropping a buffer retires delayed work even with no UI refresh subscriber.
    [ Fact( DisplayName = "A removed book releases tracked buffers before the next editor request" ) ]
    public async Task RemovedBook()
    {
        var schedule = new Schedule();
        var services = new ServiceCollection();
        services.AddSingleton<IDraftStyleScheduler>( schedule );
        await using var host = ModuleComposition.Build( services, [ new FormattingModule() ] );
        var factory = host.GetRequiredService<IServiceScopeFactory>();
        var ( session, buffer ) = await Draft();
        using var scope = new SessionScope<EditingSession>( factory, session );
        var worker = scope.Find<DraftStyleOptimizer>()!;
        TaskCompletionSource delay = new( TaskCreationOptions.RunContinuationsAsynchronously );
        var token = CancellationToken.None;
        schedule.Delay = cancellation =>
        {
            token = cancellation;
            return delay.Task.WaitAsync( cancellation );
        };
        var pending = worker.QueueAsync( _ => throw new InvalidOperationException() );
        Assert.True( !pending.IsCompleted && worker.TrackedBufferCount == 1 );
        buffer.Discard();
        session.RemoveBook( Revision );
        scope.OnChanged();
        Assert.True( token.IsCancellationRequested && worker.TrackedBufferCount == 0 );
        await pending;
    }
}
