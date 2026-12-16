using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Catalog.TestFixtures;
using Vipl.BookProof.Modules;
using Vipl.BookProof.TestFixtures;

namespace Vipl.BookProof.Formatting.Tests;

internal sealed partial class FormattingSuite : BookFixtureSuite
{
    private static Task<Book> Sample( string name ) => Book.LoadAsync( Path.Combine( AppContext.BaseDirectory, "Samples", name ) );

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
        await seed.ApplyParagraphPropertiesAsync( new( Revision, Chapter, 0, paragraph.Revision ), [ 0 ], properties );
        var styled = seed.Project.After!;
        var xml = XDocument.Parse( styled.GetDocumentSource( Chapter ), LoadOptions.PreserveWhitespace );
        var element = xml.Descendants().Single( node => node.Attribute( "id" )?.Value == "sample" );
        var classes = element.Attribute( "class" )!;
        var span = element.Name.Namespace + "span";
        element.ReplaceNodes( new XElement( span, classes, "before" ), new XElement( span, classes, " two" ) );
        classes.Remove();
        await styled.ReplaceDocumentSourceAsync( Chapter, xml.ToString( SaveOptions.DisableFormatting ) );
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

    private static string Entry( string key, CultureInfo language ) =>
        FormattingText.Resources.GetString( key, language ) ?? throw new InvalidDataException( key );

    internal async Task<int> RunAsync()
    {
        // #646 and #677. Use the latest selection and CSS values, even if the picker opened before a selection change.
        await Test( "Font actions share availability and preserve the selected value and command",
            async () =>
        {
            var blocked = true;
            var smallCaps = false;
            var inspected = 0;
            List<( string Id, string Property, string Value )> changes = [];
            CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
            FontCommands commands = new( up => up ? "18px" : "14px", () => smallCaps,
                ( id, property, value ) =>
            {
                changes.Add( ( id, property, value ) );
                return Task.CompletedTask;
            }, () => inspected ++ );
            commands.Register( router, () => blocked ? "selection" : null );
            Check( await router.ExecuteAsync( "font-size-increase" ) == "selection" && inspected == 0 );
            blocked = false;
            Check( await router.ExecuteAsync( "font-family:Example Book" ) is null );
            Check( changes.Single() == ( "font-family:Example Book", "font-family", "\"Example Book\"" ) );
            Check( await router.ExecuteAsync( "font-size-decrease" ) is null && changes.Last().Value == "14px" );
            Check( await router.ExecuteAsync( "small-caps" ) is null && changes.Last().Value == "small-caps" );
            smallCaps = true;
            Check( await router.ExecuteAsync( "small-caps" ) is null && changes.Last().Value == "normal" && inspected == 3 );
        } );

        // #649, #521 and #677. Formatting owns its interface text: both Serbian scripts translate every entry with
        // the same placeholders, and the two languages a test switches between really differ.
        await Test( "Formatting translates every interface template in both Serbian scripts", () => SerbianCatalogChecks.Verify( FormattingText.Resources ) );
        await Test( "Formatting reads its catalog in the current interface language",
            () =>
        {
            const string key = nameof( FormattingText.SelectTextForInlineFormatting );
            Speak( "sr-Latn" );
            Check( FormattingText.SelectTextForInlineFormatting == Serbian( key ) && Serbian( key ) != English( key ) );
            Speak( "sr-Cyrl" );
            Check( FormattingText.SelectTextForInlineFormatting != Serbian( key ) && FormattingText.SelectTextForInlineFormatting != English( key ) );
            Speak( "en" );
            Check( FormattingText.SelectTextForInlineFormatting == English( key ) );
            return Task.CompletedTask;
        } );
        await CharacterStepsAsync();
        await ParagraphFormattingAsync();
        await StyleLibraryAsync();
        await BookDesignsAsync();
        await BookThemeChecks();
        await DesignRenameChecks();
        await BookDesignFileChecks();
        await BookPaletteChecks();
        await DesignOriginChecks();
        await StyleUsageChecks();
        await StyleInventoryChecks();
        await StylePromotionChecks();
        await ParagraphWorkflowChecks();
        await TypographyAsync();
        await InlineFormattingAsync();
        await StyleCommandsAsync();
        await DialogChecks();
        await EditorDialogChecks();
        var schedule = new Schedule();
        var services = new ServiceCollection();
        services.AddSingleton<IDraftStyleScheduler>( schedule );
        await using var host = ModuleComposition.Build( services, [ new FormattingModule() ] );
        var factory = host.GetRequiredService<IServiceScopeFactory>();

        // #648 (c30f79b4) and #233. A real cleanup stays local and is retried if the editor was busy.
        await WithDraft( "A declined cleanup is offered again without modifying the book or history",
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
            Check( offered == 1 && source == buffer.Draft && worker.TrackedBufferCount == 1 );
            await worker.QueueAsync( session.ApplyDraftStyleOptimization );
            Check( buffer.Draft.Contains( ">one two</span>", StringComparison.Ordinal ) );
            await worker.QueueAsync( _ => throw new InvalidOperationException() );
            Check( !session.CanUndo && session.Project.After.GetDocumentSource( Chapter ) == original );
        } );

        // #648 and #233 (1dbdf996). A keystroke arriving during the delay must receive its own quiet period.
        await CheckNewerDraft( "A newer edit cannot inherit a previous draft's elapsed delay",
            edit => schedule.Delay = _ =>
        {
            edit();
            return Task.CompletedTask;
        } );

        // #648. Delivery can reach the dispatcher before the host publishes a newer draft's change.
        await CheckNewerDraft( "A late cleanup never enters the editor callback after a newer draft",
            edit => schedule.BeforeApply = edit );

        // #648 and #233. A dispatcher callback can outlive its own window, even when its successor shares the project.
        await WithDraft( "Closing one window during dispatch leaves a second window able to clean the draft",
            async ( session, buffer, worker ) =>
        {
            using var other = new SessionScope<EditingSession>( factory, session );
            var peer = other.Find<DraftStyleOptimizer>()!;
            schedule.BeforeApply = other.Dispose;
            var source = buffer.Draft;
            await peer.QueueAsync( _ => throw new InvalidOperationException() );
            Check( peer.TrackedBufferCount == 0 && buffer.Draft == source );
            schedule.BeforeApply = null;
            await worker.QueueAsync( session.ApplyDraftStyleOptimization );
            Check( buffer.Draft != source && !session.CanUndo );
        } );

        // #648 and #634. Dropping a buffer retires delayed work even with no UI refresh subscriber.
        await Test( "A removed book releases tracked buffers before the next editor request",
            async () =>
        {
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
            Check( !pending.IsCompleted && worker.TrackedBufferCount == 1 );
            buffer.Discard();
            session.RemoveBook( Revision );
            scope.OnChanged();
            Check( token.IsCancellationRequested && worker.TrackedBufferCount == 0 );
            await pending;
        } );
        return Complete();

        Task CheckNewerDraft( string name, Action<Action> scheduleEdit ) => WithDraft( name,
            async ( session, buffer, worker ) =>
        {
            var draft = buffer.Draft.Replace( "one", "updated", StringComparison.Ordinal );
            scheduleEdit( () => session.UpdateDraft( buffer, draft ) );
            await worker.QueueAsync( _ => throw new InvalidOperationException() );
            Check( buffer.Draft == draft && !session.CanUndo );
            schedule.BeforeApply = null;
            schedule.Delay = _ => Task.CompletedTask;
            await worker.QueueAsync( session.ApplyDraftStyleOptimization );
            Check( buffer.Draft.Contains( ">updated two</span>", StringComparison.Ordinal ) );
        } );

        Task WithDraft( string name, Func<EditingSession, SourceBuffer, DraftStyleOptimizer, Task> exercise ) => Test( name,
            async () =>
        {
            var ( session, buffer ) = await Draft();
            using var scope = new SessionScope<EditingSession>( factory, session );
            schedule.BeforeApply = null;
            schedule.Delay = _ => Task.CompletedTask;
            await exercise( session, buffer, scope.Find<DraftStyleOptimizer>()! );
        } );
    }
}
