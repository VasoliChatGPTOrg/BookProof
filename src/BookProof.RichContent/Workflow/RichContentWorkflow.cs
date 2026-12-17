namespace Vipl.BookProof.RichContent;

/// <summary>The immutable source and selection captured when a rich content command starts.</summary>
public sealed record RichContentTarget( EditingSession Session, Book Book, SourceBuffer Buffer, string Text, int Anchor, int Active, ValidationProfile Profile );

/// <summary>Previews rich content against a snapshot and rechecks its owner before applying a draft or project change.</summary>
public sealed class RichContentWorkflow<TOwner>( RichContentTarget input,
    TOwner owner,
    IRichContentDialogs<TOwner> dialogs,
    Func<bool> current,
    Action<string> report,
    Func<SourceStructureResult, string, Task> present,
    Func<Func<string, int, int, CancellationToken, SourceStructureResult>, string, Task> transform,
    CancellationToken cancellation )
{
    public ApparatusEdits Apparatus => new( input.Session, input.Buffer, input.Anchor, input.Active, current, report, present, cancellation );

    private bool CanApply( string stale )
    {
        if ( current() )
            return true;
        report( stale );
        return false;
    }

    private Task<T> DescribeAsync<T>( Func<string, int, int, CancellationToken, T> describe ) =>
        Task.Run( () => describe( input.Text, input.Anchor, input.Active, cancellation ), cancellation );

    public async Task EditLinkAsync()
    {
        var profile = input.Profile;
        var targets = LinkTargets.Capture( input.Session );
        var path = input.Buffer.Path;
        var request = await Task.Run( () => new LinkDialogRequest(
            SourceLinks.Describe( input.Text, input.Anchor, input.Active, cancellation ),
            targets.Suggestions( path, cancellation ),
            profile.AllowedElements.Contains( HtmlTags.Anchor ) && profile.AllowedAttributes.Contains( MarkupAttributes.Href ) ),
            cancellation );
        if ( !current() )
            return;
        var choice = await dialogs.LinkAsync( owner, request );
        if ( choice is null )
            return;
        await ApplyLinkAsync( choice, profile, targets, RichContentText.LinkUpdatedDraft );
    }

    /// <summary>
    /// Links the selected text to a chosen heading, figure, table or anchor of the book with a relative internal reference. The visible
    /// text stays as it is; cancelling or a changed selection leaves the source unchanged.
    /// </summary>
    public async Task InsertCrossReferenceAsync()
    {
        if ( input.Anchor == input.Active )
        {
            report( RichContentText.SelectLinkTextOrExistingAnchor );
            return;
        }

        var targets = LinkTargets.Capture( input.Session );
        var path = input.Buffer.Path;
        var choices = await Task.Run( () => targets.CrossReferences( path, cancellation ), cancellation );
        if ( !current() || await dialogs.CrossReferenceAsync( owner, choices ) is not { } href )
            return;
        await ApplyLinkAsync( new( href ), input.Profile, targets, ControlsText.Format( RichContentText.CrossReferenceInserted, href ) );
    }

    /// <summary>Applies a confirmed link edit to the selection, or reports that the selection changed while the dialog was open.</summary>
    private async Task ApplyLinkAsync( LinkEdit edit, ValidationProfile profile, LinkTargets targets, string status )
    {
        if ( !CanApply( RichContentText.LinkContextChanged ) )
            return;

        var path = input.Buffer.Path;
        await transform( ( source, anchor, active, ct ) => SourceLinks.Apply( source, anchor, active, edit, profile, targets, path, ct ), status );
    }

    public async Task EditImageAsync()
    {
        var profile = input.Profile;
        var resources = input.Book.GetResourceCatalog().Where( resource => resource.Group == ResourceGroup.Images ).ToImmutableArray();
        var target = await DescribeAsync( SourceImages.Describe );
        if ( !current() )
            return;
        var path = CurrentImagePath( input.Buffer.Path, target.Reference, resources );
        var canSet = profile.AllowedElements.Contains( HtmlTags.Image ) && new[] { MarkupAttributes.Src, MarkupAttributes.Alt }.All( profile.AllowedAttributes.Contains );
        var choice = await dialogs.ImageAsync( owner, new( target, path, resources, canSet ) );
        if ( choice is null )
            return;
        if ( !CanApply( RichContentText.ImageEditContextChanged ) )
            return;
        if ( choice.Asset is not null || !BookImages.IsRegistered( input.Book, choice.Image.Path ) )
        {
            var result = await input.Session.ImportImageAsync( input.Buffer, input.Anchor, input.Active, choice.Image, choice.Asset, cancellation );
            await present( result, RichContentText.ImageImportedWithManifest );
            return;
        }
        var resource = resources.SingleOrDefault( item => item.Path == choice.Image.Path ) ?? throw new InvalidDataException( RichContentText.ChooseBookImage );
        await transform(
            ( source, anchor, active, ct ) => SourceImages.Apply( source, anchor, active, choice.Image, resource, input.Buffer.Path, profile, ct ),
            RichContentText.ImageUpdatedDraft );
    }

    private static string? CurrentImagePath( string path, string reference, ImmutableArray<BookResource> resources )
    {
        if ( reference.Length == 0 || Book.IsRemote( reference ) )
            return null;
        try
        {
            var target = Book.ResolvePath( path, reference );
            return resources.Any( resource => resource.Path == target ) ? target : null;
        }
        catch ( InvalidDataException )
        {
            return null;
        }
    }

    public async Task AlignImageAsync()
    {
        if ( !await DescribeAsync( SourceImages.CanAlign ) || !current() )
            return;
        var alignment = await dialogs.ShowAsync<string?>( owner, new ImageAlignmentDialog() );
        if ( alignment is null )
            return;
        if ( !CanApply( RichContentText.ImageEditContextChanged ) )
            return;
        var change = await input.Session.AlignImageAsync( input.Buffer, input.Anchor, input.Active, alignment, cancellation );
        await present( change, RichContentText.ImageAlignmentApplied );
    }

    public async Task EditTableDialogAsync( TableCommand command )
    {
        var target = await DescribeAsync( SourceTables.Describe );
        if ( !current() )
            return;
        if ( command.Operation == TableOperation.Caption && !target.Existing )
        {
            throw new InvalidDataException( RichContentText.SelectTableCellFirst );
        }
        var choice = await dialogs.TableAsync( owner, target, command.Operation );
        if ( choice is null )
            return;
        if ( !CanApply( RichContentText.TableEditContextChanged ) )
            return;
        await transform( ( source, anchor, active, ct ) => SourceTables.Apply( source, anchor, active, choice, input.Profile, ct ),
            RichContentText.TableUpdatedDraft );
    }

    public async Task EditCaptionAsync()
    {
        var target = await DescribeAsync( SourceCaptions.Describe );
        if ( target is null || !current() )
            return;
        var text = await dialogs.ShowAsync<string?>( owner, new CaptionDialog( target ) );
        if ( text is null || text == target.Text )
            return;
        if ( !CanApply( RichContentText.TableEditContextChanged ) )
            return;
        var result = await input.Session.ApplyCaptionAsync( input.Buffer, input.Anchor, input.Active, text, cancellation );
        await present( result, RichContentText.CaptionApplied );
    }

    /// <summary>
    /// Generates the list of figures from the book's captions after a preview. Figures without a unique identifier are
    /// listed without a link and counted in the result, so nothing is linked to a guessed target.
    /// </summary>
    public async Task GenerateFigureListAsync( string title )
    {
        var figures = await Task.Run( () => FigureList.Discover( input.Book, cancellation ), cancellation );
        if ( !current() )
            return;
        if ( figures.Length == 0 )
        {
            await dialogs.ShowAsync<object?>( owner, new RibbonNoticeDialog( title, RichContentText.NoCaptionedFigures ) );
            return;
        }
        var unlinked = figures.Count( figure => figure.Id is null );
        string[] lines = [ .. figures.Select( ( figure, index ) => ControlsText.Format( RichContentText.FigureListPreviewLine, index + 1, figure.Label, figure.Path ) ) ];
        var message = unlinked == 0 ? ControlsText.Format( RichContentText.FigureListPreview, figures.Length ) : ControlsText.Format( RichContentText.FigureListPreviewUnlinked, figures.Length, unlinked );
        if ( !await dialogs.ShowAsync<bool>( owner, new GeneratedListDialog( title, message, lines ) ) )
            return;
        if ( !CanApply( RichContentText.TableEditContextChanged ) )
            return;
        var result = await input.Session.ApplyFigureListAsync( input.Buffer, input.Anchor, input.Active, title, figures, cancellation );
        await present( result, ControlsText.Format( RichContentText.FigureListGenerated, figures.Length ) );
    }

    private string NextPageLabel()
    {
        var book = input.Book;
        var preceding = book.Documents.TakeWhile( document => document.Path != input.Buffer.Path )
            .Select( document => input.Session.FindBuffer( BookSide.Revision, document.Path )?.ValidPreview ?? book.GetDocumentSource( document.Path ) );
        return PageLabels.Suggest( preceding, input.Text, Math.Max( input.Anchor, input.Active ), cancellation ).Next ?? "";
    }

    public Task InsertNextPageMarkerAsync() => EditMarkerAsync( NextPageLabel );

    public Task EditPageMarkerAsync( string? label = null ) => EditMarkerAsync( label is null ? null : () => label );

    private async Task EditMarkerAsync( Func<string>? suggested )
    {
        var target = await DescribeAsync( SourcePageMarkers.Describe );
        if ( !current() )
            return;
        if ( !target.Existing && suggested is not null )
        {
            target = target with
            {
                Label = suggested()
            };
        }
        var choice = await dialogs.PageMarkerAsync( owner, target, SourcePageMarkers.Allows( input.Profile, target ) );
        if ( choice is null || !CanApply( RichContentText.PageMarkerEditContextChanged ) )
            return;
        var result = await input.Session.EditPageMarkerAsync( input.Buffer, input.Anchor, input.Active, choice, cancellation );
        await present( result, RichContentText.PageMarkerUpdated );
    }

    public async Task InsertAnchorAsync()
    {
        var used = SourceAnchors.UsedIds( input.Text, cancellation );
        var suggested = Enumerable.Range( 1, used.Count + 1 ).Select( number => "anchor-" + number ).First( id => !used.Contains( id ) );
        var id = await dialogs.AnchorAsync( owner, input.Buffer.Path, used, suggested );
        if ( string.IsNullOrWhiteSpace( id ) || !CanApply( RichContentText.AnchorTargetChanged ) )
            return;
        await transform( ( source, anchor, active, ct ) => SourceAnchors.Insert( source, anchor, active, id, ct ),
            ControlsText.Format( RichContentText.AnchorInserted, id ) );
    }
}
