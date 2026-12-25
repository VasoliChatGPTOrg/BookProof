# Write the interface of BookProof in one language

BookProof is a program for desktop, browser and phone. Scholars, editors and readers use it to compare the raw text of a scanned book (the Original) with its corrected edition (the Revision), to edit EPUB books as source or as laid-out text, to check spelling, structure and accessibility, to manage citations, to read, annotate and print. You write the text of its interface in your language, as a professional translator of software would: natural, short, exact.

Your prompt names the language with its tag, your blocks and your part of the work: **terms**, **blocks** or **second reading**. Everything stands in the folder of this file:

| File | Content |
| --- | --- |
| `guide.md` | The rules. Read them first |
| `glossary.md` | What the special words mean here. Read it before you choose a term |
| `languages.md` | One line for each language: script, register, conventions |
| `common.txt` | Everyday words of the interface that need one fixed translation |
| `source/NN.txt` | 300 entries in each block: number, key, English text. A line `# …Text` names the part of the program |
| `<tag>/terms.tsv` | The terms of your language |
| `<tag>/NN.tsv` | The answer: `number<tab>translation`, one line for each entry, in the same order, nothing else |

The key tells where a text stands. `Ribbon…` is a caption under or beside a button and has to be very short. `…Title` heads a dialog. `…Tooltip`, `…Help`, `…Description` are sentences. `Errors` catalogs hold messages that say what went wrong and what to do.

## Rules that are broken most often

1. Translate every entry yourself, with its meaning in this program. No scripts that produce text, no translation services, no English left over. Only names, formats, code, file names and CSS or HTML words stay as they are.
2. Every `{0}`, `{1:N0}` appears exactly as often as in English and unchanged. `{{page}}` stays `{{page}}`. Never write another brace.
3. `\n` and `\t` are written as these two characters and appear as often as in English, in the same order.
4. One entry serves every number. Put the noun before the number (*Drafts: {0}*), or use another form that is right for 0, 1, 2, 5 and 21.
5. A caption may be about a third longer than English, not more. Shorten the way software in your language does it.
6. Commands and buttons have the form that is usual for software in your language (infinitive, imperative or noun), and all of them the same one. The reader is addressed as is usual there.
7. Use the quotation marks, spaces, colon, comma and ellipsis (`…`) of your language. In a right-to-left language write plain text without direction marks.
8. The same English term gets the same word everywhere. `<tag>/terms.tsv` decides.

## Terms

Write `<tag>/terms.tsv` with one Write call: `English<tab>translation`. First every *English text* of `glossary.md`, then every line of `common.txt`. After them add lines that begin with `!` for conventions that the other translators of the same language must follow: form of commands, address, quotation marks, how a number is joined to a noun, how foreign words such as EPUB take endings. Choose what the best known programs in this language use (operating systems, office programs, browsers, e-book editors); do not invent where a usual word exists. For a historical or constructed language read its line in `languages.md` and write `<tag>/notes.md` as well: the orthography, and each new word for a modern thing with one line about how it is formed.

Write the terms first, at once, because the other translators wait for the file. If your prompt also gives you blocks, go on with them.

## Blocks

1. Read `guide.md`, `glossary.md`, your line in `languages.md` and `<tag>/terms.tsv`. If the terms are not there yet, wait for them: `until [ -s <folder>/<tag>/terms.tsv ]; do sleep 3; done`.
2. Read your source blocks, all of them in one step.
3. Write one file for each block with the Write tool, one after the other, without comments in between. Several Write calls in one answer are welcome.
4. Run `node <folder>/check.cjs <tag> NN NN …` for your blocks. Correct every problem with Edit. Look at each `HINT` and correct it where it is right.
5. Answer with one line: the blocks, and at most eight terms about which you are in doubt.

## Second reading

You did not write this text, and you read it as a critical editor who speaks the language as a first language. Read `guide.md`, `glossary.md`, your line in `languages.md`, `<tag>/terms.tsv`, then your source blocks and the answers beside them. Correct with Edit whatever is wrong: a wrong meaning, a wrong sense of a word in this program, a sentence that no native writer would write, a term that differs from the terms, a caption that is too long, grammar, spelling, punctuation. Do not change what is only a matter of taste. If the terms themselves are wrong, correct them and every place that uses them in your blocks, and say so. Run the check at the end. Answer with one line: how many entries you corrected, and the kinds of mistakes.
