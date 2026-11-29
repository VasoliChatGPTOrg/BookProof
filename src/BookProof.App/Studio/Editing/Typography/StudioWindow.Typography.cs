namespace BookProof.App;

public sealed partial class StudioWindow
{
    private static readonly ImmutableArray<string> TypographyCommandIds = [ "typography", "insert-nbsp", "insert-soft-hyphen", "insert-dash", "insert-symbol" ];

    private Task EditTypographyAsync() => RunContentDialogAsync( "typography",
        async ( context, work ) =>
    {
        var input = context.Selection;
        var resumeEditing = !ContentUsesCode && _activeText?.IsKeyboardFocusWithin == true;
        var language = await DescribeContentAsync( input, work, SourceTypography.LanguageAt );
        if ( !Current() )
            return;
        var preview = await Dialogs.TypographyAsync( this, new( input.Source.Text, input.Range.Anchor, input.Range.Active, language, State.TypographyCorrections ?? new() ) );
        if ( preview is null )
            return;
        if ( !Current() )
        {
            GlobalStatus.Text = UiText.TypographyContextChanged;
            return;
        }
        if ( preview.Before != input.Source.Text )
        {
            throw new InvalidDataException( UiText.TypographyPreviewDoesNotMatchDraft );
        }
        var applied = await TransformContentAsync( input, ( _, anchor, active, _ ) => preview.Result( anchor, active ),
            UiText.Format( UiText.TypographyApplied, preview.Changes.Length ), Current );
        if ( applied && OwnsSource( input.Source ) )
        {
            State.TypographyCorrections = preview.Options;
            if ( resumeEditing )
            {
                ResumeContentParagraph( input.Source.Buffer );
            }
        }

        bool Current() => work.IsCurrent && CurrentContentDialog( context );
    } );

    private async Task InsertAuthorCharacterAsync( string command )
    {
        if ( CommandRefused( command ) )
            return;
        var character = command == "insert-nbsp" ? AuthorCharacter.NonbreakingSpace : AuthorCharacter.SoftHyphen;
        var input = CaptureContentSelection();
        var resumeEditing = !ContentUsesCode && _activeText?.IsKeyboardFocusWithin == true;
        var applied = await TransformContentAsync( input,
            ( source, _, _, ct ) =>
        {
            var range = ContentTextRange( input );
            return SourceCharacters.Insert( source, range.Anchor, range.Active, character, ct );
        },
            command == "insert-nbsp" ? UiText.NonbreakingSpaceInserted : UiText.SoftHyphenInserted );
        if ( applied && resumeEditing && OwnsSource( input.Source ) )
        {
            ResumeContentParagraph( input.Source.Buffer );
        }
    }

    private Task InsertDashAsync() => InsertCharacterAsync( "insert-dash", () => new CharacterInsertionDialog( UiText.RibbonDash,
        [ new( "–", UiText.EnDashChoice ), new( "—", UiText.EmDashChoice ) ] ) );

    private Task InsertCharacterAsync( string command, Func<StudioDialog> createDialog ) => RunContentDialogAsync( command,
        async ( context, work ) =>
    {
        if ( await createDialog().ShowDialog<string?>( this ) is not { } character )
            return;
        bool Current() => work.IsCurrent && CurrentContentDialog( context );
        if ( !Current() )
        {
            GlobalStatus.Text = UiText.TypographyContextChanged;
            return;
        }
        var input = context.Selection;
        var range = ContentTextRange( input );
        await TransformContentAsync( input,
            ( source, _, _, ct ) => SourcePaste.Apply( source, range.Anchor, range.Active, new( character, null ), PasteMode.MatchTargetStyle, context.Profile, ct ),
            UiText.CharacterInserted,
            Current );
    } );

    private Control TypographyControls() => ContentCommandControls( TypographyCommandIds );

    private void RegisterTypographyCommands()
    {
        _commandRouter.Register( "insert-symbol", () => InsertCharacterAsync( "insert-symbol", () => new UnicodeInsertionDialog() ), ContentEditingUnavailable );
        _commandRouter.Register( "insert-dash", InsertDashAsync, ContentEditingUnavailable );
        _commandRouter.Register( "typography", EditTypographyAsync, ContentEditingUnavailable );
        _commandRouter.Register( [ "insert-nbsp", "insert-soft-hyphen" ], InsertAuthorCharacterAsync, _ => ContentEditingUnavailable() );
    }
}
