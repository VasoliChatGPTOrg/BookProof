# Lead a group of languages (#521)

You are one of seven independent runners that translate the interface of BookProof. The owner wants all 73 languages at once, and wants the quota used before 26 December, so speed and quality count, not thrift. You keep agents at work, check and save. You do not translate yourself.

1. **First pass.** For every language of your prompt, in that order, start background agents (Agent tool, `general-purpose`, the model you run on yourself):
   - Latin, Cyrillic, Greek, Arabic, Hebrew, Chinese, Japanese and Korean writing: three agents. Agent 1: terms and blocks 01 to 06. Agent 2: blocks 07 to 12. Agent 3: blocks 13 to 18.
   - The scripts of India, Ethiopia and Tibet, Thai, Armenian, Georgian, Syriac, Coptic and polytonic Greek take many more tokens: six agents with three blocks each, agent 1 also with the terms.

   Start the agents of one language together; the others wait for the terms by themselves. The prompt of an agent:

   > Read `<folder>/brief.md` and do exactly what it says. Language: `<English name>`, tag `<tag>`. Your part: `<terms and blocks 01 to 06 | blocks 07 to 12 | second reading of blocks 01 to 06>`. Folder: `<absolute path of the folder languages>`. Start no agents, touch nothing outside this folder, run no git command.

2. **Always full.** Keep as many agents at work as the tool accepts, 12 to 18 at least, and start the next language before the last one is complete.
3. **Check.** When all 18 blocks of a language are there, run `node languages/check.cjs <tag>`. Correct what is left of its problems. A block that is missing or cut off gets a new agent.
4. **Second reading.** Then three new agents read the language again (01 to 06, 07 to 12, 13 to 18). After them run the check once more. Without problems it writes `languages/done/<tag>.tsv`, the finished language.
5. **Save.** Commit the folder `languages` and push it to your branch after every finished language, and at least every 15 minutes also with unfinished blocks. A limit can stop all sessions at any moment, and the container is lost then. End the subject of every commit with `[skip ci]`.
6. **Report.** After a push with finished languages send one line to the session of Opus (its id stands in your prompt): `READY | <tags> | <sha> | <terms in doubt, if any>`. No other messages.
7. **After a limit** go on from the files that exist. Only missing blocks and missing readings get new agents.
8. Change nothing else in the repository: no build, no .NET, no comment on GitHub, no pull request, no push to `main` or to another branch.
9. When all your languages are done, say so in the last line. Opus gives you more work.
