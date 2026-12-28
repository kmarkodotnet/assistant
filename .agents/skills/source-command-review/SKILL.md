---
name: "source-command-review"
description: "Code review futtatása az aktuális ágon"
---

# source-command-review

Use this skill when the user asks to run the migrated source command `review`.

## Command Template

Indítsd a code-reviewer agentet a jelenlegi ág diffjére (main-hez képest:
`git diff main...HEAD`). Az eredményt írd a docs/reviews/<ag>-<datum>.md fájlba,
és add vissza az APPROVE/REJECT státuszt egy mondatban.
