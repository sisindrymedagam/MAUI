# Loop development plan

Dec 25, 2026. Covers the server, the app, and content and release checks. The rules live in `guidelines.md` and `backend-plan.md`; this file only orders the work. If they disagree, those two win.

## Where we are

| Done | State |
| --- | --- |
| App fixes for bugs 1–5 and 11 | Written, builds on Android, **not tried on a phone** |
| Server: default accounts removed, one-time Owner setup, roles, login throttle | Done, tested in memory |
| Server: videos in private storage behind sign-in, real file-type check | Done, tested in memory |
| Dokploy package (Dockerfile, compose, backup) | Written, **never built or run** |
| Everything else in this plan | Not started |

Open bugs from the guidelines still to fix: 6 (Learn must not loop or wrap), 7, 8, 9, 10.

## Rules for every step

- Finish a step, test it, commit it, then start the next. Small commits, one idea each.
- Android build must pass before a step is done. Run server tests with `dotnet test Loop.Web.Tests`.
- New endpoint: add a test that a signed-out caller gets 401 and another family gets 404.
- New migration: never edit one that has run. Try it on a copy of real data and write down what happens to existing users and shorts.
- Update `backend-plan.md` or `guidelines.md` in the same commit if the design changes.
- "Written" is not "done". Say what was tested and what was not.

## Phase 0: Prove what exists (1–2 days)

Do this first. Everything else builds on it.

| # | Task | Done when |
| --- | --- | --- |
| 0.1 | Run the Dokploy compose on a real Intel/AMD host | `/api/health` answers over HTTPS, Owner setup works, an upload survives a container restart |
| 0.2 | Run the SecurityBasics migration on a copy of the real database | Old seed accounts gone, first remaining user is Owner, no data lost |
| 0.3 | Restore a backup on a clean machine | Videos and database come back |
| 0.4 | Run the six bug checks from the guidelines on a phone | Every box ticked, or the failure written down |
| 0.5 | Rotate the Azure storage key found in `appsettings.Development.json` | Old key disabled |
| 0.6 | Send the lawyer the open questions (child data, self-hosting, minutes as monitoring) | Questions sent; answers can arrive later |

## Phase 1: Server

Order matters: each item needs the one before it.

| # | Task | Notes | Tests that matter |
| --- | --- | --- | --- |
| 1.1 | **Family, Child, Device tables** | `FamilyId` on every family-owned row. Move existing users and shorts into one family. Child: nickname and age group only. | Family A cannot read, change or guess the ID of anything in family B |
| 1.2 | **Per-phone sign-in** | `/api/v1/auth/login`, `refresh`, `logout`. 30-minute access token, 90-day refresh token stored hashed, changed on every use. Changing a password ends every session. | Refresh token used twice ends that phone's session |
| 1.3 | **Check the family everywhere** | Every read and write, including `/media/{id}`. Return 404 for another family's item. | Same as 1.1 across all endpoints |
| 1.4 | **Change numbers and `/api/v1/sync`** | One rising counter. Up to 200 changes, `next`, `more`, deletions. Keep `/api/sync` and `/account/token` until no phone uses them. | Sync interrupted at any point loses and repeats nothing |
| 1.5 | **Video versions and status** | Draft, Converting, Ready, Failed. Replaced video gets a higher `version`. Phone sees only Ready. | A replaced file downloads again |
| 1.6 | **Upload pieces and FFmpeg worker** | Resumable pieces up to 200 MB. Convert to H.264/AAC MP4, max 1080×1920, 30 fps, strip metadata. Refuse over 3 min (Loop) or 60 s (step). One job at a time, restarts unfinished jobs. Add FFmpeg to the Docker image. | A renamed text file uploaded as `.mp4` is refused; a phone video from iPhone and Android both convert |
| 1.7 | **Chapters, lessons, steps** | 2 or 3 Ready steps, ages, materials, needs-grown-up flag. Starter lessons read-only; parents hide or copy. Content pack installs on first start. | A lesson with fewer than 2 Ready steps never reaches a phone |
| 1.8 | **Limits, usage, progress** | `ScreenLimit`, `DailyUsage` (per device, per date, resend-safe), `LessonProgress`. Day follows the family time zone. Higher limit starts tomorrow, lower today. Latest change wins by server clock. Delete usage after 14 days. | Two phones used by one child share one limit |
| 1.9 | **Portal pages** | Loop videos (status, title, who sees it), Lessons editor, Children (limits, today's minutes), Phones (sign out), Users (Owner only, reset password). All work in a phone browser, anti-forgery on every form. | Screens 28 and 29 match the mockups |
| 1.10 | **Password change and reset** | Owner reset, optional email later. Wrong tries throttle already exists. | Old password refused after change |
| 1.11 | **Remove old endpoints** | Only when no phone uses them. | n/a |

**Exit gate for Phase 1:** all "tests that matter" in `backend-plan.md` pass, the Dokploy stack is rebuilt from scratch and a backup restores.

## Phase 2: App

Starts when 1.2 and 1.4 exist, so the phone has something real to talk to. The app can be built on the old endpoints for the first screens.

Work from the screen list in `guidelines.md`. Before each screen, open its PNG in `docs/loop/screens/png`.

| # | Task | Screens | Notes |
| --- | --- | --- | --- |
| 2.1 | **Shell with four tabs** | 5, 6, 7, 8 | Home, Loop, Learn, Settings. Tab bar hidden on 13–16 and 18. |
| 2.2 | **First-run setup** | 1, 2, 3, 4, 26 | Server address (HTTPS only, tested before Continue), sign in, set PIN, add child, first download. |
| 2.3 | **PIN** | 19, 22 | Salted hash in secure storage. Reject current PIN, repeats, runs. Five wrong tries lock for five minutes, kept after restart, counted across 19 and 22. Reset only with the account password, online. Settings re-locks when the app leaves the screen. |
| 2.4 | **Shared player** | 6, 14 | One player, two modes. `AspectFit`, portrait only. Swipe and pause animations from the guidelines, skipped when the phone has animations off. Fixes bug 6: Learn does not loop or wrap. |
| 2.5 | **Learn** | 7, 12, 13, 14, 15, 16, 18 | Chapters filtered by age. A lesson starts only when all steps are saved. Replay, Slower, Need. Ages 3–4: read aloud, larger text. Ages 9–12: extra tip. Progress saved after each step; Home offers Carry on. |
| 2.6 | **Screen time** | 17, 20, 10 | Separate timers. Count only playing video. Loop at zero closes at once and stays closed until tomorrow, even after restart. Learn at zero finishes and saves the step, then shows 17. Less time applies on leaving Settings; more starts tomorrow. Use the higher of phone and server minutes; fetch after sign-in before playing. |
| 2.7 | **Loop** | 6, 9, 10, 11 | Shuffle with no repeats in the last 10. Loop tab hidden when Off. Timer turns amber at 5 minutes. |
| 2.8 | **Child and age** | 21 | Changes lessons and layout. Starting limits by age. |
| 2.9 | **Sign out, change server, full reset** | 23, 24, 25 | Sign out removes named keys (never `Preferences.Clear()`); full reset clears all and finishes at next launch if interrupted. Send unsent minutes first; warn and allow continue if that fails. |
| 2.10 | **Remaining app bugs** | | 7 trim email, 8 file version in the cache name, 9 check for new content on resume, 10 secure-storage failure asks for sign-in again. |
| 2.11 | **Offline and error states** | 26, 27 | Plain messages from the guidelines. Never show a raw error or file path. |
| 2.12 | **Look** | all | Colours, Open Sans, nothing under 14, buttons 44+ (child's main button 60). |

**Tests for the app:** sign-in, sync, limits, lesson progress, PIN lockout. Add a test project for the view-model and service logic; these rules are easy to get wrong and hard to check by hand.

**Exit gate for Phase 2:** every box in "Don't release until all of these pass on a phone" that concerns the app is ticked.

## Phase 3: Content and release checks

Runs partly in parallel with Phases 1 and 2.

### Content

| # | Task | Done when |
| --- | --- | --- |
| 3.1 | **Film the five Paper lessons first** (torn-paper sun, paper fan, paper boat, paper plane, jumping frog) | They play on an Android phone and an iPhone-filmed copy converts and plays |
| 3.2 | **Test with children before filming more** | Try with families you don't know. Note where children get stuck and fix lessons, not children |
| 3.3 | **Film the other 15 lessons** | Drawing, Growing, Useful, per the starter table |
| 3.4 | **Content pack** | 20 lessons install on first start, update by version |
| 3.5 | **Decide the language question** | Hindi or others means text and audio per language in `LessonStep`. Decide before filming more than Paper |

Filming rules: hands only, plain background, one action per step, natural sound, vertical 9:16, no faces, brands or music you don't own. Scissors, needles, glue, heat and small parts are always "With a grown-up".

### Release checks

Run the `loop-release-check` skill before any family gets a build. The full list is in `guidelines.md` ("Don't release until all of these pass on a phone") and `backend-plan.md` ("Tests that matter most"). Summary:

| Area | Must pass |
| --- | --- |
| Access | A child cannot reach Settings or the portal without the PIN or password. No default password works. A video link doesn't open without signing in. |
| Limits | Loop closes at zero and stays closed after restart. Using all of Loop leaves Learn unchanged. Learn finishes the step and offers Carry on tomorrow. Limits hold in airplane mode and after reinstall and sign-in. More time doesn't apply today; less applies at once. Loop Off hides the tab. |
| Lessons | Each age sees only its lessons. A saved lesson plays start to finish in airplane mode. |
| Data | Checking for videos offline deletes nothing. After a PIN change the old PIN is refused. Sign out keeps the server address; full reset opens an empty Server setup. |
| Video | iPhone and Android recordings both play. |
| Server | Family isolation, refresh-token reuse, interrupted sync, shared limits, fake `.mp4` refused, backup restores on a clean machine. |
| Law | Lawyer's answers received; children's data limited to nickname, age group, today's minutes and last step. |

### Trial

1. Give the build to two or three technical families you know, on their own Dokploy or Docker hosts.
2. Collect what broke, what children skipped, and whether parents kept uploading.
3. Only then decide on more lessons, other languages, or hosting for families (which brings billing, support and India's child-data duties).

## Decisions needed from you

| Decision | Needed by | Default if you don't decide |
| --- | --- | --- |
| Which host runs the Dokploy trial (VPS size, domain) | Phase 0 | Small Intel/AMD VPS, one domain |
| Languages for the starter lessons | Before Phase 3.3 | English only |
| Reset by email, or Owner reset only | Phase 1.10 | Owner reset only |
| Who films the lessons, and when | Phase 3.1 | You, with a phone |
| Lawyer | Phase 0.6 | Ask before hosting anyone else's data |

## Suggested order of work

1. Phase 0 (prove what exists).
2. Phase 1.1 to 1.4 (families, per-phone sign-in, new sync).
3. Phase 2.1 to 2.4 (tabs, setup, PIN, shared player) alongside Phase 1.5 to 1.7.
4. Film the Paper lessons (3.1) while Phase 2.5 is built.
5. Phase 2.6 to 2.9 with Phase 1.8 and 1.9.
6. Remaining bugs, polish, release checks, trial.

## Risks

- **Scope.** This is months of work for one person. The order above puts Learn first and keeps Loop small so a usable Learn trial exists early.
- **Self-hosting limits the market.** Treat this stage as a trial with technical families.
- **Untested deploy.** Nothing has run in Docker yet. Phase 0 exists to find out early.
- **Child data law.** Mid-May 2027 is the date India's rules begin to bite. Collect little, and ask the lawyer before hosting anyone else's data.

## Status (2026-12-25)

- Server: items 1.1 to 1.10 done and tested (26 tests). Item 1.11 (remove `/api/sync` and `/account/token`) is held back on purpose: remove it only after every phone runs the new app.
- App: rebuilt on `Loop.Core` with all 27 screens written; Android build succeeds; 49 Core tests pass. The screens have **not been run on a phone or emulator**.
- Not done by me, needs people or hardware: Dokploy run on a real host, backup restore, real FFmpeg run, phone checks of bugs 1 to 5 and 11, release checks on a phone, filming the 20 starter videos, lawyer check, rotate the exposed Azure Storage key, try with real families.
