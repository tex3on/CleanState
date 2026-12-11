# Third-party material

## Fonts (HUD)

All fonts are licensed under the **SIL Open Font License 1.1** (free to use, embed and redistribute with a game; the fonts may not be sold on their own). The full license texts sit next to the font files in `Assets/_Project/Fonts/Resources/`.

| Font | Files | Copyright | License text | Source |
|---|---|---|---|---|
| Bricolage Grotesque (12pt optical size: Medium, SemiBold) | `BricolageGrotesque12pt-*.ttf` | Copyright 2022 The Bricolage Grotesque Project Authors | `OFL-BricolageGrotesque.txt` | https://github.com/ateliertriay/bricolage (`fonts/ttf`) |
| IBM Plex Mono (Medium, SemiBold) | `IBMPlexMono-*.ttf` | Copyright 2017 IBM Corp., Reserved Font Name "Plex" | `OFL-IBMPlex.txt` | https://github.com/IBM/plex (`packages/plex-mono`) |
| IBM Plex Sans (Medium, SemiBold) | `IBMPlexSans-*.ttf` | Copyright 2017 IBM Corp., Reserved Font Name "Plex" | `OFL-IBMPlex.txt` | https://github.com/IBM/plex (`packages/plex-sans`) |
| Caveat (SemiBold: a static instance at weight 600 of the variable font, made with fontTools `varLib.instancer`; no Reserved Font Name) | `Caveat-SemiBold.ttf` | Copyright 2014 The Caveat Project Authors (https://github.com/googlefonts/caveat) | `OFL-Caveat.txt` | https://github.com/google/fonts (`ofl/caveat/Caveat[wght].ttf`) |

Why Plex Sans: Bricolage Grotesque has no Cyrillic, and Russian is a full translation of the game, so the Russian UI uses IBM Plex Sans in place of it. Only the two weights the HUD uses are in the project (Medium for text, SemiBold for headings and active states).

Why Caveat (Intro polish, items 2 and 3): the display face of the notebook (handwriting), with Latin AND Cyrillic, so the intro hint "Click the globe" / «Нажмите на глобус», the menu labels and logo variant (b) share one face in both languages. The logo variants (a), (c), (d) are drawn by our own script `Tools/ui/logo/make_logo.py` (no font in (a) and (d); (c) uses Bricolage Grotesque).

Design reference (not shipped): the colour palette comes from the artifact "The Hague Calling" by the project owner.

## Development tools

`.claude/skills`: six skills from Nice-Wolf-Studio/unity-claude-skills (MIT, markdown only; see CLAUDE.md). Not part of the game build.
