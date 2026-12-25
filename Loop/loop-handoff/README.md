# Loop handoff

Design, rules and server plan for Loop: Home, Loop, Learn and Settings.

- `docs/loop/screens/html/index.html`: all 29 screens, clickable, no internet needed. Start with screen 5.
- `docs/loop/screens/png/`: one picture per screen
- `docs/loop/guidelines.md` and `docs/loop/backend-plan.md`: the rules and the server plan
- `docs/loop/loop-guidelines-and-backend-plan.pdf`: both in one file
- `.claude/skills/`: three skills for Claude Code
- `app-bugfixes/`: fixes for bugs 1-5 and 11 in the current app, as a project zip and a diff. Not built or tested.

## Use it with Claude Code

Copy `docs` and `.claude` into the root of the Loop repository, then ask for a change or run `/loop-build`, `/loop-backend` or `/loop-release-check`. `.claude` is a hidden folder; on a Mac, press Cmd+Shift+. in Finder to see it. Replace the older `docs/loop` folder if you copied one before.

## Limits of the preview

- These are browser previews, not MAUI pages.
- Screen time runs fast: one minute passes every four seconds.
- Only "Fold a paper boat" plays, and its folds are simplified.
- The PIN and server tests accept anything in the right format, and nothing is saved between screens.
