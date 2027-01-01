# Coding style skills

The folders in `.agents/skills/` are the shared source for ChatGPT, Codex, Claude, and Claude Code. Each contains one `SKILL.md` with the same instructions for both platforms.

| Skill | Use for | Download |
| --- | --- | --- |
| `general-coding-style` | Programming, reviewing, and refactoring in any language | [ZIP](downloads/coding-skills/general-coding-style.zip?raw=true) |
| `csharp-coding-style` | C# and .NET code or build settings | [ZIP](downloads/coding-skills/csharp-coding-style.zip?raw=true) |
| `avalonia-coding-style` | Avalonia desktop UI, AXAML, and controls | [ZIP](downloads/coding-skills/avalonia-coding-style.zip?raw=true) |
| `bookproof-coding-style` | Work in the BookProof repository | [ZIP](downloads/coding-skills/bookproof-coding-style.zip?raw=true) |
| `bookproof-gui-workflow` | The build–render–inspect–correct loop for BookProof GUI changes | [ZIP](downloads/coding-skills/bookproof-gui-workflow.zip?raw=true) |
| `repetition-measurement` | Reading syntax-token counts as a signal for repetition, and reporting structural change | [ZIP](downloads/coding-skills/repetition-measurement.zip?raw=true) |
| `semantic-tooling-first` | Looking up symbols, inspecting dependencies and refactoring with language-aware tools | [ZIP](downloads/coding-skills/semantic-tooling-first.zip?raw=true) |

Apply the general skill first and add the relevant specialist skills. For BookProof, use all the listed skills and read the repository's `AGENTS.md`. If needed, name the skills in the first message of a new session.

## ChatGPT and Claude

- In ChatGPT, open **Skills → Create → Upload from your computer** and upload each ZIP individually. This feature requires an eligible Business, Enterprise, Healthcare, or Edu workspace with skill uploads enabled. [OpenAI Help Center](https://help.openai.com/en/articles/20001066-skills-in-chatgpt)
- In Claude, open **Customize → Skills → + → Upload a skill** and upload each skill ZIP individually. [Claude Help Center](https://support.claude.com/en/articles/12512180-use-skills-in-claude)

Each archive contains a single named folder with its `SKILL.md`. After editing a skill, rebuild its ZIP and copy it into `docs/downloads/coding-skills/`. To regenerate the ZIPs from the checkout on Windows, run this from the repository root in PowerShell.

```powershell
$packagePath = Join-Path ([System.IO.Path]::GetTempPath()) 'bookproof-coding-skills'
$packageDirectory = New-Item -ItemType Directory -Force -Path $packagePath
Get-ChildItem -LiteralPath './.agents/skills' -Directory |
    Where-Object { Test-Path -LiteralPath (Join-Path $_.FullName 'SKILL.md') } |
    ForEach-Object {
        $archivePath = Join-Path $packageDirectory.FullName ($_.Name + '.zip')
        Compress-Archive -LiteralPath $_.FullName -DestinationPath $archivePath -Force
    }
$packageDirectory.FullName
```

## Codex and Claude Code

- Codex discovers the checked-in folders in `.agents/skills/`. For personal use across repositories, extract the desired folders under `~/.agents/skills/`. [Codex skills documentation](https://learn.chatgpt.com/docs/build-skills)
- For Claude Code, extract the same folders under `.claude/skills/` in a project or under `~/.claude/skills/` for personal use. In a project, the resulting path is `.claude/skills/<name>/SKILL.md`. [Claude Code skills documentation](https://code.claude.com/docs/en/skills)
