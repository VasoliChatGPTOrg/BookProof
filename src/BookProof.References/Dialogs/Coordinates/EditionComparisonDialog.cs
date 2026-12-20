using Avalonia.Controls;

namespace Vipl.BookProof.References;

/// <summary>
/// Compares a canonical reference across the revision, the read-only original and the scan (#609). The reader chooses a scheme or all
/// schemes, the sources to compare (two or three, or one to check its correspondences) and the locator; each equivalent locator is
/// listed per source with its exact, ambiguous, incomplete, unplaced, missing or conflicting match and, for a confirmed correspondence,
/// its basis. The reader confirms a correspondence with a locator of another scheme and its basis, or removes the selected one, each one
/// Undo step. Labels of other schemes that stand where the compared locator stands are offered under the comparison and confirmed with
/// one button (#686); nothing records them without it. A locator of another work's scheme is confirmed as a parallel between the works
/// (#686) by the same button, which then says so; parallels are listed after the equivalents and removed like a correspondence. The
/// dialog closes with the matches to show, each in its own pane, or with nothing.
/// </summary>
public sealed class EditionComparisonDialog : ReferenceSchemeDialog
{
    private readonly EditionComparisonWorkbench _workbench;
    private readonly ComboBox _schemes, _targetSchemes;
    private readonly TextBox _locator, _basis;
    private readonly ListBox _results;
    private readonly ComboBox _colocated;
    private readonly TextBlock _summary, _status;
    private readonly Dictionary<ReferenceWitnessKind, CheckBox> _sources = [];
    private readonly Button _show, _showAll, _confirm, _remove, _confirmColocated;

    public EditionComparisonDialog( string title, EditionComparisonWorkbench workbench )
    {
        _workbench = workbench;
        Title = title;
        Classes.Add( StudioClasses.EditionComparisonDialog );
        _schemes = SchemeField( "EditionComparisonScheme", workbench.Schemes, true, ReferenceUiText.ReferenceLocatorScheme );
        _locator = Forms.TextField( "EditionComparisonLocator", "", ReferenceUiText.ReferenceLocatorText );
        var sources = new WrapPanel();
        foreach ( var kind in workbench.Available )
        {
            var name = EditionComparisonWorkbench.SourceName( kind );
            var source = Forms.Register( "EditionComparisonSource" + kind, new CheckBox
            {
                Content = name,
                IsChecked = true
            }, name );
            source.IsCheckedChanged += ( _, _ ) => Recompare();
            _sources[ kind ] = source;
            sources.Children.Add( source );
        }

        _results = Forms.WrappedList( "EditionComparisonResults", ReferenceUiText.ReferenceLocatorResults );
        _summary = Forms.Register( "EditionComparisonSummary", WrappedText( "" ) );
        _status = Forms.Register( "EditionComparisonStatus", WrappedText( "" ) );
        var compare = Forms.ActionButton( "EditionComparisonCompare", ReferenceUiText.EditionComparisonCompare, Start );
        compare.IsDefault = true;
        _targetSchemes = SchemeField( "EditionComparisonTargetScheme", workbench.Schemes, false, ReferenceUiText.EditionComparisonTargetScheme );
        var target = Forms.TextField( "EditionComparisonTarget", "", ReferenceUiText.EditionComparisonTarget );
        _basis = Forms.TextField( "EditionComparisonBasis", "", ReferenceUiText.EditionComparisonBasis );
        _confirm = Forms.ActionButton( "EditionComparisonConfirm",
            ReferenceUiText.EditionComparisonConfirm,
            () => Change( entry => _workbench.Confirm( entry.Comparison.Query, TargetScheme, target.Text ?? "", _basis.Text ?? "" ) ) );
        _colocated = Forms.Register( "EditionComparisonColocated", new ComboBox
        {
            PlaceholderText = ReferenceUiText.EditionComparisonNoColocated
        }, ReferenceUiText.EditionComparisonColocated );
        _confirmColocated = Forms.ActionButton( "EditionComparisonConfirmColocated", ReferenceUiText.EditionComparisonConfirmColocated, ConfirmColocated );
        _remove = Forms.ActionButton( "EditionComparisonRemove",
            ReferenceUiText.EditionComparisonRemove,
            () => Change( _ => Recorded is { } recorded ? _workbench.Remove( recorded ) : "" ) );
        _show = Forms.ActionButton( "EditionComparisonShow",
            ReferenceUiText.EditionComparisonShow,
            () => Close( Chosen is { Match.Navigable: true } row
                ? new EditionComparisonChoice( [ row.Match ], EditionComparisonWorkbench.Format( _workbench.Library, row.Equivalent.Locator ) )
                : null ) );
        _showAll = Forms.ActionButton( "EditionComparisonShowAll", ReferenceUiText.EditionComparisonShowAll, () => Close( Compared is { } comparison ? EditionComparisonWorkbench.Targets( comparison, _workbench.Library ) : null ) );
        var close = Forms.ActionButton( "EditionComparisonClose", ControlsText.CloseDialog, () => Close() );
        close.IsCancel = true;

        var correspondence = FormFields( WrappedText( ReferenceUiText.EditionComparisonConfirmHelp ),
            Pair( ReferenceUiText.EditionComparisonTargetScheme, _targetSchemes, ReferenceUiText.EditionComparisonTarget, target ),
            new TextBlock
            {
                Text = ReferenceUiText.EditionComparisonBasis
            },
            _basis,
            Row( _confirm, _remove ),
            _show );
        var results = new Grid
        {
            RowDefinitions = new( "*,Auto" ),
            Classes = { StudioClasses.EditionComparison }
        };
        results.Children.Add( _results );
        Place( results, Row( _colocated, _confirmColocated ), 1 );
        var body = HeadedPanes( "EditionComparison.Columns", StudioClasses.EditionComparison, ( ReferenceUiText.ReferenceLocatorResults, results ),
            ( ReferenceUiText.EditionComparisonCorrespondence, correspondence ) );
        Content = ChoiceForm(
            [
                DialogTitle( title ),
                WrappedText( ReferenceUiText.EditionComparisonHelp ),
                Pair( ReferenceUiText.ReferenceLocatorScheme, _schemes, ReferenceUiText.ReferenceLocatorText, _locator ),
                new TextBlock
                {
                    Text = ReferenceUiText.EditionComparisonSources
                },
                sources,
                compare,
                _summary,
                _status
            ],
            body,
            _showAll,
            close );
        _results.SelectionChanged += ( _, _ ) => OfferColocated();
        _colocated.SelectionChanged += ( _, _ ) => UpdateActions();
        _targetSchemes.SelectionChanged += ( _, _ ) => UpdateActions();
        UpdateActions();
    }

    /// <summary>The comparison the Compare button, a source choice or a correspondence change started last, which checks and captures wait for.</summary>
    public Task Comparing { get; private set; } = Task.CompletedTask;

    private string? Scheme => ChosenScheme( _schemes );

    private string? TargetScheme => ChosenScheme( _targetSchemes );

    private EditionComparisonEntry? Selected => _results.SelectedItem as EditionComparisonEntry;

    private EditionComparisonRow? Chosen => Selected as EditionComparisonRow;

    /// <summary>The comparison of the selected line, or of the first line when none is selected.</summary>
    private ReferenceComparison? Compared => ( Selected ?? _results.Items.OfType<EditionComparisonEntry>().FirstOrDefault() )?.Comparison;

    /// <summary>The recorded correspondence or parallel of the selected line, which Remove takes away.</summary>
    private ReferenceCorrespondence? Recorded => Selected switch
    {
        EditionComparisonRow { Equivalent.Correspondence: { } correspondence } => correspondence,
        EditionParallelRow row => row.Parallel,
        _ => null
    };

    private void Start() => Events.Start( () => Comparing = CompareAsync() );

    /// <summary>Compares again after the sources changed, once a locator has been written.</summary>
    private void Recompare()
    {
        if ( !string.IsNullOrWhiteSpace( _locator.Text ) )
        {
            Start();
        }
    }

    private async Task CompareAsync()
    {
        var chosen = _sources
            .Where( entry => entry.Value.IsChecked == true )
            .Select( entry => entry.Key )
            .ToArray();
        var ( rows, summary ) = await _workbench.CompareAsync( _locator.Text ?? "", Scheme, chosen );
        _results.ItemsSource = ( EditionComparisonEntry[] ) [ .. rows, .. _workbench.Parallels( rows ) ];
        _results.SelectedItem = rows.FirstOrDefault( row => row.Match.Navigable );
        Report( _summary, summary );
        OfferColocated();
    }

    /// <summary>
    /// Lists the labels of other schemes that stand where the compared locator stands, the first one chosen. The list is replaced only
    /// when the offer changed, so choosing another row of the same comparison keeps the reader's choice.
    /// </summary>
    private void OfferColocated()
    {
        var offered = Compared is { } comparison ? _workbench.Colocated( comparison.Query ) : [];
        if ( !offered.SequenceEqual( _colocated.Items.OfType<EditionColocatedPair>() ) )
        {
            _colocated.ItemsSource = offered;
            _colocated.SelectedIndex = offered.IsEmpty ? - 1 : 0;
        }

        UpdateActions();
    }

    /// <summary>Confirms the chosen pair with the basis written in the form, or as standing at one place, and compares again.</summary>
    private void ConfirmColocated()
    {
        if ( _colocated.SelectedItem is not EditionColocatedPair pair )
            return;

        Report( _status, _workbench.ConfirmColocated( pair.From, pair.To, _basis.Text ?? "" ) );
        Start();
    }

    /// <summary>Applies a correspondence change for the selected line and compares again, so the list shows at once what it changed.</summary>
    private void Change( Func<EditionComparisonEntry, string> change )
    {
        if ( Selected is not { } entry )
        {
            Report( _status, ReferenceUiText.EditionComparisonChooseRow );
            return;
        }

        Report( _status, change( entry ) );
        Start();
    }

    private void UpdateActions()
    {
        _show.IsEnabled = Chosen?.Match.Navigable == true;
        _showAll.IsEnabled = Compared is { } comparison && comparison.Witnesses.Any( witness => comparison.Target( witness ) is not null );
        _confirm.IsEnabled = Selected is not null;
        _remove.IsEnabled = Recorded is not null;
        Label( _confirm, Compared is { } compared && _workbench.IsParallel( compared.Query, TargetScheme ) ? ReferenceUiText.EditionComparisonConfirmParallel : ReferenceUiText.EditionComparisonConfirm );
        Label( _remove, Selected is EditionParallelRow ? ReferenceUiText.EditionComparisonRemoveParallel : ReferenceUiText.EditionComparisonRemove );
        _confirmColocated.IsEnabled = _colocated.SelectedItem is EditionColocatedPair;
    }

    /// <summary>Names a button after what it does for the current selection, to readers of the screen as well.</summary>
    private static void Label( Button button, string text )
    {
        button.Content = text;
        Describe( button, text );
    }

    private static void Report( TextBlock target, string text )
    {
        target.Text = text;
        Describe( target, text );
    }
}
