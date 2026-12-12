namespace Vipl.BookProof.App.Dialogs.Coordinates;

/// <summary>The reference scheme choices shared by the locator (#608) and edition comparison (#609) dialogs.</summary>
internal abstract class ReferenceSchemeDialog : StudioDialog
{
    /// <summary>A choice of each scheme by name, after a choice of all schemes when <paramref name="includeAll"/> is set.</summary>
    protected ComboBox SchemeField( string name, ImmutableArray<ReferenceScheme> schemes, bool includeAll, string label )
    {
        DialogOption<string?>[] each = [ .. schemes.Select( scheme => new DialogOption<string?>( scheme.Id, scheme.Name ) ) ];
        return ChoiceField( name, includeAll ? [ new( null, ReferenceUiText.ReferenceLocatorAllSchemes ), .. each ] : each, null, label );
    }

    /// <summary>The scheme a <see cref="SchemeField"/> holds, or null for all schemes or no choice.</summary>
    protected static string? ChosenScheme( ComboBox field ) => ( field.SelectedItem as DialogOption<string?> )?.Value;
}
