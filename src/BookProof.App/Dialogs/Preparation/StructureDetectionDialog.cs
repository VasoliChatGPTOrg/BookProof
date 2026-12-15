using Avalonia.Automation;

namespace Vipl.BookProof.App.Dialogs.Preparation;

/// <summary>What the structure detection review starts from: the print profile's structure settings, and the preview.</summary>
/// <param name="Preview">Previews the settings over copies of the Revision and changes nothing; it is refused with the reason when it cannot run.</param>
internal sealed record StructureDetectionRequest( StructureReviewOptions Options, Func<StructureReviewOptions, CancellationToken, Task<StructureReviewPreview>> Preview );

/// <summary>
/// The matches of one structure preview. Structure detection stores settings for the print output instead of changing the
/// book, so every match the settings select is kept and none is decided on its own.
/// </summary>
internal sealed class StructureDetectionSelection( StructureReviewPreview preview ) : ITransformSelection<StructureDetectionSelection>
{
    public StructureReviewPreview Preview => preview;

    public ImmutableSortedSet<int> Accepted { get; } = [ .. preview.Entries.Select( entry => entry.Number ) ];

    public int ChangeCount => preview.Entries.Length;

    public StructureDetectionSelection Accept( int number ) => this;

    public StructureDetectionSelection Reject( int number ) => this;

    public StructureDetectionSelection WithAll( bool accepted ) => this;

    public ( int Changes, int Matches )? Found( string ruleId ) => null;
}

/// <summary>
/// Reviews the structure settings of the print output over the whole Revision (#453): the chapter expression and how the
/// output marks each chapter start, the expression of the elements a page break precedes, where reading starts, whether the
/// first image is left out, and the contents level expressions. A preview lists every match in reading order with its
/// source anchor (document, line and column, element and fragment) and shows it in its source; it changes nothing. Apply
/// returns the previewed settings, which the owner stores in the print profile; the book is never changed.
/// </summary>
internal sealed class StructureDetectionDialog : TransformReviewDialog<StructureDetectionSelection>
{
    /// <summary>The characters of source shown on each side of a match's start tag.</summary>
    private const int SourceContextCharacters = 160;

    private readonly Func<StructureReviewOptions, CancellationToken, Task<StructureReviewPreview>> _preview;
    private readonly TextBox _chapterXPath, _breakXPath, _startXPath;
    private readonly ComboBox _chapterMark;
    private readonly CheckBox _removeFirstImage;
    private readonly TextBox[] _levelXPaths;
    private readonly ListBox _unreadable;

    internal StructureDetectionDialog( StructureDetectionRequest request )
    {
        _preview = request.Preview;
        var start = request.Options.Detection;
        Classes.Add( StudioClasses.TransformRulesDialog );

        // Nothing is applied to the book: the button stores the previewed settings in the print profile.
        ApplyButton.Content = UiText.StructureApply;
        AutomationProperties.SetName( ApplyButton, UiText.StructureApply );
        _chapterXPath = XPathField( "StructureChapterXpath", start.ChapterXpath, PrintSetupText.PrintSettingChapterXpath );
        _chapterMark = Forms.ChoiceField( "StructureChapterMark",
            [ .. Enum.GetValues<ChapterMark>().Select( mark => new DialogOption<ChapterMark>( mark, MarkCaption( mark ) ) ) ],
            start.ChapterMark,
            PrintSetupText.PrintSettingChapterMark );
        _chapterMark.SelectionChanged += ( _, _ ) => SettingsChanged();
        _breakXPath = XPathField( "StructureBreakXpath", start.BreakXpath, PrintSetupText.PrintSettingBreakXpath );
        _startXPath = XPathField( "StructureStartXpath", start.StartXpath, PrintSetupText.PrintSettingStartXpath );
        _removeFirstImage = Forms.Register( "StructureRemoveFirstImage", new CheckBox
        {
            Content = PrintSetupText.PrintSettingRemoveFirstImage,
            IsChecked = start.RemoveFirstImage
        }, PrintSetupText.PrintSettingRemoveFirstImage );
        _removeFirstImage.IsCheckedChanged += ( _, _ ) => SettingsChanged();
        string[] levelLabels = [ PrintSetupText.PrintSettingTocLevel1, PrintSetupText.PrintSettingTocLevel2, PrintSetupText.PrintSettingTocLevel3 ];
        _levelXPaths = [ .. request.Options.LevelXPaths.Select( ( expression, index ) => XPathField( "StructureLevelXpath" + ( index + 1 ), expression, levelLabels[ index ] ) ) ];
        _unreadable = Forms.WrappedList( "PreparationNotes", UiText.StructureUnreadable );
        ComposeOptionsReview( UiText.StructureReviewTitle,
            UiText.StructureReviewHelp,
            UiText.StructureUnreadable,
            _unreadable,
            [
                Labeled( PrintSetupText.PrintSettingChapterXpath, _chapterXPath ),
                Labeled( PrintSetupText.PrintSettingChapterMark, _chapterMark ),
                Labeled( PrintSetupText.PrintSettingBreakXpath, _breakXPath ),
                Labeled( PrintSetupText.PrintSettingStartXpath, _startXPath ),
                _removeFirstImage,
                .. _levelXPaths.Select( ( field, index ) => Labeled( levelLabels[ index ], field ) )
            ] );
    }

    protected override bool ReviewsChanges => false;

    /// <summary>The settings as the fields state them, expressions without surrounding whitespace.</summary>
    private StructureReviewOptions Options => new( new( Expression( _chapterXPath ),
        ( _chapterMark.SelectedItem as DialogOption<ChapterMark> )?.Value ?? ChapterMark.None,
        Expression( _breakXPath ),
        Expression( _startXPath ),
        _removeFirstImage.IsChecked == true ),
        [ .. _levelXPaths.Select( Expression ) ] );

    private StructureReviewPreview Preview => Selection!.Preview;

    protected override bool PreviewCurrent => Preview.Options == Options;

    protected override string Summary => UiText.Format( UiText.StructureSummary,
        Preview.Count( StructureReviewRole.Chapter ),
        Preview.Count( StructureReviewRole.PageBreak ),
        string.Join( UiText.StructureLevelCountSeparator, Preview.LevelCounts ),
        Preview.Unreadable.Length );

    protected override string PreviewLabel => UiText.PreparationPreview;

    protected override string PreviewRequired => UiText.StructurePreviewRequired;

    protected override string PreviewRunning => UiText.PreparationPreviewRunning;

    protected override string PreviewStale => UiText.StructurePreviewStale;

    protected override async Task<StructureDetectionSelection> PreviewAsync( CancellationToken ct ) => new( await _preview( Options, ct ) );

    /// <summary>Lists the documents the current preview could not read, or none while it is stale.</summary>
    protected override void PreviewEnded()
    {
        _unreadable.ItemsSource = Selection is not null && PreviewCurrent
            ? Preview.Unreadable.Select( problem => UiText.Format( UiText.PreparationDocumentNoteRow, problem.Path, problem.Message ) ).ToArray()
            : [];
    }

    /// <summary>A match's number, role, document, line and column, element, fragment and text.</summary>
    protected override string ChangeCaption( int number )
    {
        var entry = Preview.Entries[ number - 1 ];
        var match = entry.Match;
        return UiText.Format( UiText.StructureMatchRow, number, RoleCaption( entry ), match.Anchor.Path, match.Line, match.Column, match.Element, match.Anchor.Fragment, match.Excerpt );
    }

    protected override TextTransformComparison Comparison( int number )
    {
        var ( text, startTag ) = Preview.SourceAround( number, SourceContextCharacters );
        return new( Preview.Entries[ number - 1 ].Match.Anchor.Path, true, text, startTag, text, startTag );
    }

    protected override string CompareNote( int number, TextTransformComparison comparison )
    {
        var entry = Preview.Entries[ number - 1 ];
        var match = entry.Match;
        return UiText.Format( UiText.StructureMatchNote, number, RoleCaption( entry ), match.Anchor.Path, match.Line, match.Column, match.Element, match.Anchor.Fragment );
    }

    protected override object Choice() => Preview.Options;

    /// <summary>Marks the kept preview stale, or current again, once a setting changed; the documents it could not read follow it.</summary>
    private void SettingsChanged()
    {
        PreviewEnded();
        ShowReview();
    }

    private TextBox XPathField( string name, string expression, string label )
    {
        var field = Forms.TextField( name, expression, label );
        field.FontFamily = Mono;
        field.TextChanged += ( _, _ ) => SettingsChanged();
        return field;
    }

    private static string Expression( TextBox field ) => field.Text?.Trim() ?? "";

    /// <summary>What a match stands for in the output: a chapter start with its mark, a page break, the reading start, the image left out or a contents level.</summary>
    private string RoleCaption( StructureReviewEntry entry ) => entry.Role switch
    {
        StructureReviewRole.Chapter => UiText.Format( UiText.StructureRoleChapter, OutputCaption( entry.Mark! ) ),
        StructureReviewRole.PageBreak => UiText.Format( UiText.StructureRolePageBreak, OutputCaption( entry.Mark! ) ),
        StructureReviewRole.Start => UiText.StructureRoleStart,
        StructureReviewRole.RemovedImage => UiText.Format( UiText.StructureRoleRemovedImage, Preview.Output.RemovedImage!.Source ),
        _ => UiText.Format( UiText.StructureRoleLevel, entry.Level )
    };

    /// <summary>What the output places before a marked element: a rule above it, then the page it starts, if any.</summary>
    private static string OutputCaption( OutputMark mark )
    {
        var page = mark.Break switch
        {
            OutputBreak.Page => UiText.StructureBreakPage,
            OutputBreak.Recto => UiText.StructureBreakRecto,
            OutputBreak.Verso => UiText.StructureBreakVerso,
            _ => UiText.StructureBreakNone
        };
        return mark.Rule ? UiText.Format( UiText.StructureRuleAbove, page ) : page;
    }

    /// <summary>A chapter separator as the print setting names its choice.</summary>
    private static string MarkCaption( ChapterMark mark ) =>
        PrintSettingText.Choice( PrintSettingRegistry.Find( "chapterMark" )!, StructureReviewOptions.ChapterMarkChoices[ ( int ) mark ] );
}
