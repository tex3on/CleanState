# Third-party material

## Fonts (HUD)

All fonts are licensed under the **SIL Open Font License 1.1** (free to use, embed and redistribute with a game; the fonts may not be sold on their own). The full license texts sit next to the font files in `Assets/_Project/Fonts/Resources/`.

| Font | Files | Copyright | License text | Source |
|---|---|---|---|---|
| Bricolage Grotesque (12pt optical size: Medium, SemiBold) | `BricolageGrotesque12pt-*.ttf` | Copyright 2022 The Bricolage Grotesque Project Authors | `OFL-BricolageGrotesque.txt` | https://github.com/ateliertriay/bricolage (`fonts/ttf`) |
| IBM Plex Mono (Medium, SemiBold) | `IBMPlexMono-*.ttf` | Copyright 2017 IBM Corp., Reserved Font Name "Plex" | `OFL-IBMPlex.txt` | https://github.com/IBM/plex (`packages/plex-mono`) |
| IBM Plex Sans (Medium, SemiBold) | `IBMPlexSans-*.ttf` | Copyright 2017 IBM Corp., Reserved Font Name "Plex" | `OFL-IBMPlex.txt` | https://github.com/IBM/plex (`packages/plex-sans`) |

Why Plex Sans: Bricolage Grotesque has no Cyrillic, and Russian is a full translation of the game, so the Russian UI uses IBM Plex Sans in place of it. Only the two weights the HUD uses are in the project (Medium for text, SemiBold for headings and active states).

Design reference (not shipped): the colour palette comes from the artifact "The Hague Calling" by the project owner.

## Development tools

`.claude/skills`: six skills from Nice-Wolf-Studio/unity-claude-skills (MIT, markdown only; see CLAUDE.md). Not part of the game build.
