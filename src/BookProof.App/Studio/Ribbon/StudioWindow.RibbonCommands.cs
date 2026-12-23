namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private void RegisterRibbonChoices()
    {
        _proofingScopes.Register( _commandRouter, () => State, UpdateContentCommands, InlineFormattingUnavailable, RevisionUnavailable );
        ReviewActions.RegisterFilters( _commandRouter, ComparisonContentUnavailable );
        foreach ( var choice in _runtime.ChoiceCommands )
        {
            if ( choice.HasValues )
            {
                _commandRouter.RegisterPrefix( choice.Id, id => ChooseAsync( choice, id ) );
            }
            else
            {
                _commandRouter.Register( choice.Id, () => ChooseAsync( choice, choice.Id ) );
            }
        }
    }

    private Task ChooseAsync( IStudioChoiceCommand choice, string id )
    {
        choice.Choose( id );
        UpdateRibbonAvailability();
        return Task.CompletedTask;
    }

    private bool? RibbonChoiceState( string id )
    {
        if ( ProofingScopeCommands.ScopeFor( id ) is { } scope )
            return scope == _proofingScopes.Current( State );
        if ( ReviewActions.FilterState( id ) is { } filtered )
            return filtered;
        if ( id == ComparisonCommands.Granularity )
            return ComparisonCommands.IsChecked( Session.Project.Options, id );
        if ( PrintCommandState( id ) is { } printed )
            return printed;
        if ( ProblemFilterCommands.IsSelected( id, _problems ) is { } listed )
            return listed;
        if ( _runtime.ChoiceCommands.FirstOrDefault( choice => choice.Owns( id ) ) is { } chosen )
            return chosen.IsChosen( id );
        return id switch
        {
            "proof-live" => State.Proofing.Live,
            "small-caps" => FontControls.SmallCapsShown,
            "maximize-editor" => EditorMaximized,
            "swap-text-panes" => State.TextPanesSwapped,
            _ when IndependentChoice( id ) => CurrentReferences().IsChecked( id ),
            "validation-epub2" => Session.Project.Profile.Ruleset == EpubRuleset.Epub2,
            "validation-epub3" => Session.Project.Profile.Ruleset == EpubRuleset.Epub3,
            "validation-profile" => Session.Project.Profile.Ruleset == EpubRuleset.Custom,
            SourceTransformCommands.Chapter or SourceTransformCommands.Book or SourceTransformCommands.Selection => id == SourceDraftActions.CurrentScope,
            _ => null
        };
    }

    private void RegisterRibbonCommands()
    {
        RegisterRibbonChoices();
        RegisterPrintCommands();
        RegisterAutomationCommands();
        RegisterPresentationCommands();
        DesignCommands.Register( _commandRouter );
        RegisterBookmarkCommands();
        Activation.Register( _commandRouter, RevisionUnavailable, PanelUnavailable );
    }

    private string? ContextUnavailable( StudioRibbonTab tab ) => TabHeader.ContextAvailable( tab ) ? null : ControlsText.SelectMatchingDocumentObject;

    private void UpdateRibbonAvailability()
    {
        if ( !_actionsAttached )
            return;
        LayoutPicker.Refresh();
        ShowCommandToggle( "proof-live", State.Proofing.Live );
        ShowCommandToggle( "small-caps", FontControls.SmallCapsShown );
        foreach ( var choice in _runtime.ChoiceCommands.Where( choice => !choice.HasValues ) )
        {
            ShowCommandToggle( choice.Id, choice.IsChosen( choice.Id ) );
        }
        _ribbonChoices.Refresh();
        ReadingControls.ShowReadingToggles();
        var count = Session.Buffers.Count( b => b.Modified );
        _status.ShowDrafts( count );
        foreach ( var button in ( Commands.GetValueOrDefault( "drafts" ) ?? [] ).OfType<Button>() )
        {
            if ( button.Content is StackPanel row && row.Children.OfType<TextBlock>().LastOrDefault() is { } caption )
            {
                caption.Text = UiText.Format( UiText.RibbonDraftCount, count );
            }
        }
    }
}
