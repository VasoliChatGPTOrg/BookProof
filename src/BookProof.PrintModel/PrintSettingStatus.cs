namespace Vipl.BookProof.PrintModel;

/// <summary>Where the settings inspector says one setting's effective value comes from.</summary>
public enum PrintSettingStatusKind
{
    /// <summary>Nothing states the setting, so the application default applies.</summary>
    Default,

    /// <summary>
    /// The book states it: its CSS, in a style rule for the root element, the body or the paragraph or in the <c>@page</c> rule, or its
    /// package, for the binding edge (#618).
    /// </summary>
    BookCss,

    /// <summary>The output device supplies it, for a document sized to the device.</summary>
    Device,

    /// <summary>The profile states a value.</summary>
    Profile,

    /// <summary>The profile states zero or an empty text: an explicit value that replaces what the setting would inherit.</summary>
    ExplicitEmpty
}

/// <summary>
/// One setting as the inspector reports it: the effective value with its origin, what the setting would inherit if the
/// profile stopped stating it, the value the profile states, if any, what the book's CSS states for it, and the value the
/// profile file wrote for it that this version refused, as written. It is derived from <see cref="PrintSettingResolver"/>
/// alone, so the inspector and a print engine never disagree about a value.
/// </summary>
public sealed record PrintSettingStatus( PrintSettingDefinition Definition, ResolvedPrintSetting Effective, ResolvedPrintSetting Inherited, PrintSettingValue? ProfileValue,
    AuthorPrintValue? BookCss, string? RefusedValue = null )
{
    /// <summary>
    /// Issue #443 (contextual dependencies): the toggle this toggle excludes while both are on, so that the print applies
    /// neither; null while they do not conflict.
    /// </summary>
    public PrintSettingDefinition? Conflict { get; init; }

    /// <summary>
    /// Issue #443 (contextual dependencies): the first setting the setting takes effect under that holds it back, a toggle that is
    /// off or a choice with another value (#418), or null while nothing does.
    /// </summary>
    public PrintSettingDefinition? WaitingFor { get; init; }

    /// <summary>The value of the choice <see cref="WaitingFor"/> under which the setting takes effect; null for a toggle, which must be on.</summary>
    public string? WaitingForChoice { get; init; }

    /// <summary>Issue #443 (diagnostics at the field): the parts of the stated value the print takes no part of, each as the print reports it.</summary>
    public ImmutableArray<string> Problems { get; init; } = [];

    /// <summary>
    /// Issue #587 (effective computed preview): the paragraph style the print lays the body text out with, for a setting of
    /// the line height or of the space between paragraphs; null for any other setting.
    /// </summary>
    public PrintParagraphStyle? Paragraph { get; init; }

    /// <summary>
    /// Issue #587 (effective computed preview; review of the <c>sourceCss</c> default): what the profile's style policy does
    /// to the book's own styles, for the settings whose effect on them the inspector shows; null for any other setting.
    /// </summary>
    public PrintStyleReview? BookStyles { get; init; }

    /// <summary>Whether the profile states the setting at all, whatever the value.</summary>
    public bool Stated => ProfileValue is not null;

    /// <summary>Whether a reset would change the profile: it states the setting or holds a refused value for it.</summary>
    public bool Resettable => Stated || RefusedValue is not null;

    public PrintSettingStatusKind Kind => Effective.Origin switch
    {
        PrintSettingOrigin.Document => PrintSettingStatusKind.BookCss,
        PrintSettingOrigin.Device => PrintSettingStatusKind.Device,
        PrintSettingOrigin.Default => PrintSettingStatusKind.Default,
        _ => IsEmpty( Effective.Value ) ? PrintSettingStatusKind.ExplicitEmpty : PrintSettingStatusKind.Profile
    };

    /// <summary>Whether the profile states a value that does not take effect, because a hand-over toggle lets the book's CSS or the device decide.</summary>
    public bool ProfileYields => Stated && Effective.Origin != PrintSettingOrigin.Profile;

    /// <summary>Whether the effective value differs from what the setting would inherit; resetting it would change the print.</summary>
    public bool Overrides => Effective.Value != Inherited.Value;

    /// <summary>An explicit zero or an empty text, which a profile states to stop a value from being inherited.</summary>
    private static bool IsEmpty( PrintSettingValue value ) => value.Kind switch
    {
        PrintValueKind.Number => value.Number == 0,
        PrintValueKind.Text => value.Text.Length == 0,
        _ => false
    };
}

/// <summary>Resolves the inspector's status of each setting from the profile, the book's CSS and the output device.</summary>
public static class PrintSettingStatuses
{
    /// <param name="profile">The profile whose setting is shown.</param>
    /// <param name="definition">The setting.</param>
    /// <param name="author">What the book's CSS states.</param>
    /// <param name="fonts">The font families of this system, for the problems of a stated font family (#592); null to report none.</param>
    public static PrintSettingStatus Of( PrintProfile profile, PrintSettingDefinition definition, PrintAuthorStyle author, PrintFontCatalog? fonts = null )
    {
        var device = PrintPageSizes.DeviceOffer( profile, definition );
        var effective = PrintSettingResolver.Resolve( profile, definition, author, device );
        var inherited = PrintSettingResolver.Resolve( PrintProfiles.Reset( profile, definition.Key ), definition, author, device );
        var bookCss = definition.DocumentCanSupply ? author.Find( definition.Key ) : null;
        PrintSettingValue? stated = profile.Values.TryGetValue( definition.Key, out var value ) ? value : null;
        var ( waitingFor, choice ) = WaitingFor( profile, definition, author );
        return new( definition, effective, inherited, stated, bookCss, profile.RefusedSettings.GetValueOrDefault( definition.Key ) )
        {
            Conflict = definition.Excludes is { } excluded && IsOn( profile, definition, author ) && IsOn( profile, Named( excluded )!, author ) ? Named( excluded ) : null,
            WaitingFor = waitingFor,
            WaitingForChoice = choice,
            Problems = ProblemsOf( profile, definition, fonts ),
            Paragraph = PrintParagraphStyle.LineHeightKeys.Contains( definition.Key ) || PrintParagraphStyle.SpacingKeys.Contains( definition.Key )
                ? PrintParagraphStyle.Read( profile, author )
                : null,
            BookStyles = PrintStylePolicy.ReviewKeys.Contains( definition.Key ) ? PrintStylePolicy.Read( profile ).Review( author ) : null
        };
    }

    /// <summary>The first setting of the chain the setting takes effect under that resolves to off or, for a choice, to another value than the one it needs.</summary>
    private static ( PrintSettingDefinition? Setting, string? Choice ) WaitingFor( PrintProfile profile, PrintSettingDefinition definition, PrintAuthorStyle author )
    {
        while ( Named( definition.AppliesWhen ) is { } condition )
        {
            var value = Resolved( profile, condition, author );
            if ( definition.AppliesWhenChoice is { } choice ? value.Text != choice : !value.Flag )
                return ( condition, definition.AppliesWhenChoice );
            definition = condition;
        }

        return ( null, null );
    }

    /// <summary>
    /// What the print reports about the stated value of a setting whose text it reads in parts: print-only CSS and further
    /// property names; the statements of the page map it leaves out (#590); and, issue #593 (file/type validation), a
    /// replacement cover file it cannot read and an output date or rating it cannot state in the PDF; issue #592 (missing
    /// font warning, license-aware embedding), a stated font family that is not installed or whose license does not permit
    /// the PDF's subset embedding; and issue #418 (print ranges), a page range that names no pages.
    /// </summary>
    private static ImmutableArray<string> ProblemsOf( PrintProfile profile, PrintSettingDefinition definition, PrintFontCatalog? fonts )
    {
        var stated = profile.Values.TryGetValue( definition.Key, out var value ) ? value.Text.Trim() : "";
        return definition.Key switch
        {
            PrintExtraCss.SettingKey => [ .. PrintExtraCss.Read( profile ).Problems.Select( problem => problem.Message ) ],
            PrintStylePolicy.OtherPropertiesKey => [ .. PrintStylePolicy.Read( profile ).UnusablePropertyMessages ],
            PrintRunningSettings.PageMapKey => PrintPageMap.Parse( stated ).Problems,
            PrintFrontMatter.CoverFileKey when stated.Length > 0 && PrintReplacementCover.Inspect( stated ) is { } problem => [ PrintReplacementCover.Message( problem, stated ) ],
            PrintOutputMetadata.DateKey when stated.Length > 0 && PrintPublicationDate.Parse( stated ) is null => [ ErrorText.Format( PrintModelText.PrintPublicationDateNotValid, stated ) ],
            PrintOutputRange.SelectionKey when PrintOutputRange.Read( profile ) is var range && ( range.Unreadable ?? range.Problem ) is { } unknown => [ unknown ],
            PrintOutputMetadata.RatingKey when stated.Length > 0 && !PrintOutputMetadata.IsRating( stated ) =>
                [ ErrorText.Format( PrintModelText.PrintRatingNotValid, stated, PrintOutputMetadata.MaximumRating ) ],
            _ when fonts is not null && stated.Length > 0 && PrintFontStyle.NamesFamily( definition ) => fonts.Problems( stated ),
            _ => []
        };
    }

    private static bool IsOn( PrintProfile profile, PrintSettingDefinition toggle, PrintAuthorStyle author ) => Resolved( profile, toggle, author ).Flag;

    private static PrintSettingValue Resolved( PrintProfile profile, PrintSettingDefinition setting, PrintAuthorStyle author ) =>
        PrintSettingResolver.Resolve( profile, setting, author, PrintPageSizes.DeviceOffer( profile, setting ) ).Value;

    private static PrintSettingDefinition? Named( string? key ) => key is null ? null : PrintSettingRegistry.Find( key );

    /// <summary>The settings whose value the book's CSS supplies or would supply, in registry order; what its package states is not among them (#618).</summary>
    public static IEnumerable<PrintSettingDefinition> StatedByBookCss( PrintAuthorStyle author ) =>
        PrintSettingRegistry.All.Where( definition => definition.DocumentCanSupply && author.Find( definition.Key ) is { Source: not PrintAuthorSource.PageProgression } );
}
