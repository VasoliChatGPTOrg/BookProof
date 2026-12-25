using System.Globalization;
using Vipl.BookProof.Lexicon.Localization;
using Vipl.BookProof.Shell.Routing;

namespace Vipl.BookProof.Lexicon;

/// <summary>Turns the look-up of a clicked word on and off.</summary>
public sealed class DictionaryClickChoice( DictionaryReading reading ) : IStudioChoiceCommand
{
    public const string CommandId = "dictionary-on-click";

    public string Id => CommandId;

    public bool IsChosen( string id ) => reading.OnClick;

    public void Choose( string id ) => reading.ChooseOnClick( !reading.OnClick );
}

/// <summary>Chooses the language words are looked up in; the automatic choice takes the language of the text.</summary>
public sealed class DictionaryLanguageChoice( DictionaryReading reading ) : IStudioChoiceCommand
{
    private const string Prefix = "dictionary-language:";

    private const string Automatic = "auto";

    public string Id => Prefix;

    /// <summary>The automatic choice and the languages a dictionary is imported for now.</summary>
    public IEnumerable<( string Label, string Id )> Choices => reading.Languages
        .Select( language => ( Name( language ), Prefix + language ) )
        .Prepend( ( DictionaryUiText.DictionaryLanguageAutomatic, Prefix + Automatic ) );

    public bool IsChosen( string id ) => Language( id ) == reading.Language;

    public void Choose( string id ) => reading.ChooseLanguage( Language( id ) );

    private static string? Language( string id ) => id[ Prefix.Length .. ] is var language and not Automatic ? language : null;

    /// <summary>A language by its name in the interface language, or by its tag where the platform does not know it.</summary>
    private static string Name( string language )
    {
        try
        {
            return CultureInfo.GetCultureInfo( language, predefinedOnly: true ).DisplayName;
        }
        catch ( CultureNotFoundException )
        {
            return language;
        }
    }
}
