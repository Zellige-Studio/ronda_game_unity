# Zellige: Unity technical revision report (soutenance)

A study guide to the Zellige Unity client, written from its source code.
It has 14 chapters, 9 diagrams, 62 verbatim code excerpts and 68 practice questions.

## Languages

- `en/index.html`: English version.
- `fr/index.html`: version française.
- `index.html` at the top of this folder is the original English report, kept unchanged.

Each copy has its own `style.css` and a link to the other language at the top of the page. In the French
copy the code excerpts, code comments and in-game English text stay in English, exactly as in the project.

## Opening it

Open `index.html` in a browser by double-clicking it. You don't need a server, an internet
connection or any install: the page uses only `index.html`, `style.css` and a little inline JavaScript.

- **Contents:** the left sidebar (the "Contents" button on phones).
- **Search:** press `/` or use the search box.
- **Expand all / Collapse all:** opens or closes every collapsible section.
- **Chapter 13:** tick "Mark as mastered" on each question. Ticks are saved in this browser's local
  storage, and "Hide mastered" filters them out.
- **PDF:** use the *Print / PDF* button, or Ctrl+P → *Save as PDF*. Collapsed sections open
  automatically for printing, and the print layout uses a light theme.

## How it was produced

- Every code excerpt is copied automatically from the file and line range shown in its caption.
  If the code changes, those excerpts can go out of date.
- Scenes were analysed from their YAML files, because Unity MCP was not connected. The tests were read
  and counted but **not run**. Items that could not be checked are marked *Not verified*.
- The server address, keystore details and tokens were deliberately left out.

This folder is outside `Assets/`, so Unity ignores it. It is not committed to Git.
