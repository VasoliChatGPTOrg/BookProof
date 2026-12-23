# Translating the interface (#521)

This page is for the person or agent who writes a language. [Interface localization](localization.md) describes the design.

## The way of a language

1. **Row.** `InterfaceLocales` (src/BookProof.Preferences) has the 73 languages of #521. A further language needs a row there and
   in `InterfaceLocaleTests.RegistryHoldsTheRequiredLanguages`, and the agreement of the owner.
2. **List.** `dotnet run --project tools/BookProof.Catalogs -c Release -- export <tag> <file>` writes every entry the language
   lacks: number, key and English text, separated by tabs. The first line identifies the list.
3. **Answer.** A file with the same first line and then `number<tab>translation` in each line. It may hold a part of the numbers.
4. **Back.** `import <tag> <file>` checks the answer and writes the catalogs, or names every problem and writes nothing. After a
   partial answer export again, because the numbers change.
5. **Check.** `missing <tag>` and `problems <tag>` must print nothing. A partial language must not be committed: the build tests
   refuse it, and a reader would see English between the translations.
6. **Package.** Add the satellite `lib/net11.0/<culture>/<assembly>.resources.dll` to the `assets` of each module in
   `build/modules.json` that lists the Serbian ones. For the cultures MSBuild does not know, see *First step for a language that
   MSBuild does not know*.
7. **Look.** `dotnet run --project tests/BookProof.App.Tests -c Release -- --language <tag> --capture-gui <folder>` renders the
   pictures. Look at them for cut or overlapping text.

Serbian Cyrillic is generated. Edit `*.sr-Latn.resx` and run the catalog program without arguments.

## Rules for the text

- **Arguments.** Keep every `{0}`, with its format such as `{1:N0}`, as often as English has it. The order is free. Do not write
  isolates for a right-to-left language; `import` adds them.
- **Literal braces** are doubled: `{{page}}` stays `{{page}}`, untranslated.
- **Line breaks** appear as `\n`, tabs as `\t` and a backslash as `\\`. Keep the paragraphs of the English text.
- **Untranslated:** file names and extensions, element, attribute and property names, code, addresses, product names, and terms
  that English shows in quotation marks because a file or another program writes them so.
- **Shortcuts.** Never write Ctrl, Cmd or Alt with a key. The interface adds the shortcut of the system.
- **Plural.** The catalogs have no plural forms, because one entry serves every number. Write a form that is right for 0, 1, 2, 5
  and 21, such as a noun before the number (*Drafts: {0}*). The Serbian catalog does this.
- **Length.** A caption of a button, tab or ribbon group should stay within about a third more than the English length, which the layout was looked at with; the interface
  shortens longer ones with an ellipsis. Help texts and messages wrap and have no limit.
- **Capitals.** The interface makes headings upper case by the rules of the language. Write them in normal case.
- **Same term, same word.** Take a term of the interface (draft, revision, comparison, finding, note) from the entry that names its
  command, and use it everywhere.
- **Names of languages** come from the registry and are not translated.
- **macOS launcher.** `MacLaunchPermissionPrompt` asks for an answer. The launcher accepts `y`, `yes`, `d` and `da`, so end the
  question with `[y/N]` unless one of these is the natural answer.

## What a review records

State on #521 who or what wrote the text, which terms were doubtful, and that no native speaker has reviewed it, unless one has.
For historical and constructed languages also record the orthography and every new word for a modern thing.
