# Loop guidelines

Dec 25, 2026 · @Sisindry medagam

## The product

Loop is a self-hosted app with two parts: short videos the family adds, and short lessons that end with something made. Learn is the reason to buy it. Loop is the extra.

| Decision | Choice |
| --- | --- |
| Tabs | Home, Loop, Learn, Settings |
| Loop | Endless swiping until its timer ends |
| Learn | Chapters of 2–3 step lessons, with its own timer |
| Content | Parents upload their own; 20 starter lessons come with the app |
| Ages | 3–4, 5–8 and 9–12, one design with an age setting |
| First market | India |
| Hosting | Self-hosted for now, so no price or billing yet |

**Risks that come with these choices**

- **Endless Loop weakens the promise.** Parents want less scrolling. Keep the timer on by default and lead with Learn.
- **Self-hosting shrinks the market.** Few parents can run a server. Treat this stage as a trial with technical families.
- **Three ages means three sets of lessons.** The design is shared; the filming isn’t.
- **Parents stop uploading.** Without starter lessons, a new family sees an empty app.

**Never add:** automatic play into the next video, recommendations from tracking, likes, streaks, comments, ads, or extra Loop time as a reward for lessons.

## UI flow

Home leads to both parts. Loop always closes by timer, and Learn always closes with something made or saved.

![Loop UI flow](images/ui-flow.png)

Paused (9), no videos yet (11), the step for ages 3–4 (18), getting ready (26) and offline (27) are states of these screens.

## Screens

There are 27 app screens and 2 portal pages, all in [Loop Kids screens](https://claude.ai/artifact/DoS1kx3H3nd8g84onMGB99). Press Play on screen 5 to use the whole app. The screens they replaced are on the canvas page “First version”.

| # | Screen | What it does |
| --- | --- | --- |
| 1 | Server setup | Tests the HTTPS address before Continue turns on |
| 2 | Sign in | Parent’s email and password; shows the saved server |
| 3 | Set PIN | Four digits, entered twice |
| 4 | Add child | Nickname and age group |
| 5 | Home | Unfinished lesson first, then Learn and Loop with minutes left |
| 6 | Loop | Full-screen feed, title, who added it, minutes left |
| 7 | Learn | Chapters for the child’s age |
| 8 | Settings | Child, screen time, PIN, server, videos, sign out, full reset |
| 9 | Loop paused | Play button; minutes turn amber at 5 left |
| 10 | Loop time over | Offers Learn if it has minutes left |
| 11 | No Loop videos yet | Offers Learn |
| 12 | Chapter | Lessons with minutes and who can do them |
| 13 | Lesson info | Picture, time, steps, help needed, materials |
| 14 | Lesson step | Video with Replay, Slower and Need buttons |
| 15 | Step finished | Next step, Replay, I’m stuck |
| 16 | Lesson made | Shows the finished item; Done or Make it again |
| 17 | Learn time over | Saves the step for tomorrow |
| 18 | Lesson step, ages 3–4 | Larger text, read aloud, only Replay and Listen |
| 19 | PIN check | Opens from the Settings tab |
| 20 | Screen time | Separate limits for Loop and Learn |
| 21 | Child and age | Changes lessons and layout |
| 22 | Change PIN | Current PIN, then the new one twice |
| 23 | Change server | Keeps the old address until the new one passes |
| 24 | Sign out | Lists what goes and what stays |
| 25 | Full reset | Erases the phone’s data; back to screen 1 |
| 26 | Getting ready | First download |
| 27 | Offline, nothing saved | Explains and offers Try again |
| 28 | Loop videos portal | Upload, conversion status, who sees it |
| 29 | Lesson editor portal | Lesson details and 2–3 steps |

![Home, Loop, Learn and Settings screens](images/screens-tabs.png)

The four tabs: screens 5–8

![Chapter, lesson info, lesson step, step finished, lesson made, and the step screen for ages 3 to 4](images/screens-learn.png)

Learn: screens 12–16 and 18

![Loop paused with five minutes left, Loop time over, and no Loop videos yet](images/screens-loop.png)

Loop: screens 9–11

![Server setup, add child, PIN check, screen time, child and age, and full reset](images/screens-parent.png)

Parent screens: 1, 4, 19, 20, 21 and 25

![Portal page listing Loop videos, and the lesson editor with three steps](images/screens-portal.png)

Parent portal: screens 28 and 29

## Loop and Learn rules

Both use the same player. The rules differ.

|  | Loop | Learn |
| --- | --- | --- |
| Swipe up | Next video | Next step |
| Swipe down | Previous video | Previous step |
| Tap | Pause or play | Pause or play |
| Video ends | Repeats until they swipe | Stops on the last frame, shows screen 15 |
| Order | Shuffled; no video repeats within the last 10 | Fixed steps |
| Runs out | Starts the shuffle again | Screen 16 |
| Offline | Plays what is saved on the phone | A lesson starts only when all its steps are saved |

**Lessons**

- 2 or 3 steps, up to 60 seconds each. One step may hold two or three folds; split longer projects into two lessons.
- Each step has a sentence that says what to do. It is read aloud for ages 3–4 and on request for others.
- Slower plays at half speed. Need shows the materials without leaving the video.
- I’m stuck tells the child to show the step to a grown-up.
- Progress is saved after each step, so Home can offer Carry on.
- Scissors, needles, glue, heat and small loose parts always need “With a grown-up”.

## Screen time

Loop and Learn have separate limits for each child, so Loop can’t use up Learn’s minutes.

| Age | Loop at start | Learn at start |
| --- | --- | --- |
| 3–4 | Off | 15 min |
| 5–8 | 15 min | 30 min |
| 9–12 | 20 min | 40 min |

These starting values are a judgment, not medical advice.

- **Range:** Loop is Off to 30 minutes, Learn is 10 to 60, in steps of 5. Off hides the Loop tab.
- **What counts:** only playing video. Paused time and making time don’t count; replays do.
- **Loop at zero:** stop at once and show screen 10.
- **Learn at zero:** finish the current step, save it, then show screen 17.
- **Less time** applies on leaving Settings. **More time** starts tomorrow.
- **Phone and portal** can both change limits. The server keeps the latest change by its own clock.
- **Minutes used today:** take the higher of the phone’s and the server’s count, and fetch it after sign-in before playing.

## Settings, PIN and server

The Settings tab always opens the PIN check. Lock it again when the app leaves the screen.

- **PIN:** four digits, stored as a salted hash in secure storage. Reject the current PIN, repeats like 7777 and runs like 1234.
- **Wrong tries:** five lock it for five minutes, counted across screens 19 and 22 and kept after a restart.
- **Forgotten PIN:** reset with the account password, online. Keep videos and today’s minutes.
- **Server:** HTTPS only, stored in one place. Changing it signs the parent out.

| Data | Sign out | Full reset |
| --- | --- | --- |
| Server address | Kept | Erased |
| Sign-in and PIN | Erased | Erased |
| Saved videos and lessons | Erased | Erased |
| Today’s minutes and lesson progress | Kept on the phone | Erased on the phone, kept on the server |
| Next screen | 2 Sign in | 1 Server setup |

- Before either one, send unsent minutes and progress. If that fails, warn the parent and let them continue.
- `AuthService.LogoutAsync` calls `Preferences.Clear()`, which would erase the server address. Remove named keys on sign-out instead.
- Finish an interrupted reset at the next launch, before showing any screen.

## Motion, look and wording

Loop is amber and Learn is mint, so a child can tell them apart without reading. Parent screens are light.

| Moment | Animation |
| --- | --- |
| Swipe out | Slide 200 ms, fade 150 ms, `CubicIn` |
| Swipe in | Slide 220 ms, fade 180 ms, `CubicOut`, after `MediaOpened` |
| After a swipe | Ignore input for 120 ms |
| Short drag, under 70 px | Spring back in 220 ms |
| Pause | Dim to 35% in 250 ms; resume fades out in 200 ms, then hides |
| Step finished | Dim to 60% in 250 ms |
| Animations off on the phone | Swap instantly |

| Use | Child screens | Parent screens |
| --- | --- | --- |
| Background | `#12262B` | `#F1F5F4` |
| Card | `#1C363C` | `#FFFFFF` |
| Text | `#F3F1E7` | `#12262B` |
| Quiet text | `#B9CACA` | `#48605F` |
| Main button | Loop `#F6B73C`, Learn `#8FD6C2`, dark text | `#0E6B66`, white text |
| Destructive | Not shown | `#A32D22` |

Use Open Sans, nothing under 14, buttons at least 44 high and the child’s main button 60. Use `AspectFit`: the current `AspectFill` shows about a third of a widescreen video.

| Situation | Message |
| --- | --- |
| Wrong password | That email or password isn’t right. Try again. |
| Not a Loop server | No Loop server at that address. Check the spelling. |
| Session expired | Ask a parent to sign in again. |
| Update failed | Couldn’t check for new videos. Your saved ones still work. |
| PIN too simple | Too easy to guess. Avoid repeats and runs like 1234. |
| Reset while offline | Can’t reach the server, so today’s minutes will be lost. Erase anyway? |

Never show a server error or file path.

## Starter lessons

These 20 lessons need up to 60 short clips. Film Paper first and test it before filming the rest.

| Chapter | Lesson | Ages | Who |
| --- | --- | --- | --- |
| Paper | Torn-paper sun | 3–4 | With a grown-up |
| Paper | Fold a paper fan | 3–4, 5–8 | Alone |
| Paper | Fold a paper boat | 5–8 | Alone |
| Paper | Paper plane | 5–8, 9–12 | Alone |
| Paper | Jumping frog | 9–12 | Alone |
| Drawing | Thumbprint animals | 3–4 | With a grown-up |
| Drawing | Cat from circles | 3–4, 5–8 | Alone |
| Drawing | Draw your house | 5–8 | Alone |
| Drawing | 3D hand | 9–12 | Alone |
| Drawing | Bouncing-ball flip-book | 9–12 | Alone |
| Growing | Water a plant | 3–4 | With a grown-up |
| Growing | Bean in a jar | 3–4, 5–8 | With a grown-up |
| Growing | Regrow spring onions | 5–8 | With a grown-up |
| Growing | Leaf rubbing | 5–8 | Alone |
| Growing | Make seed tape | 9–12 | Alone |
| Useful | Match the socks | 3–4 | Alone |
| Useful | Tie a shoelace | 5–8 | Alone |
| Useful | Fold a T-shirt | 5–8, 9–12 | Alone |
| Useful | Sew on a button | 9–12 | With a grown-up |
| Useful | Wrap a gift | 9–12 | With a grown-up |

**Filming:** hands only, plain background, one action per step, natural sound, vertical 9:16. No faces, brands or music you don’t have rights to. Children aged 3–4 always have a grown-up nearby, whatever the label says.

**Parent uploads:** watch each video to the end first. Upload only what you filmed or have permission to use; copying from YouTube or Instagram generally breaks their terms.

## Bugs in the current app

Bugs 1–5 and 11 have fixes written on December 25, 2026, not yet built or tested on a phone. Pass the checks below before adding any screen. They come from reading the MAUI code; none has been reproduced on a phone.

| # | Problem | Where | Fix |
| --- | --- | --- | --- |
| 1 | Force Sync with no internet deletes every saved video, then says “Sync completed” | `SettingsViewModel.ForceSyncAsync`, `SyncService.SyncAsync` | Return success or failure from sync; never clear videos before new ones are saved |
| 2 | An expired sign-in wipes the video list and all downloads, even offline. If it happens during use, the screen goes blank with no way to sign in. | `AuthService.IsLoggedInAsync` | Keep the videos; ask for sign-in only when syncing |
| 3 | Sign-in expiry is compared in local time against UTC, so it is wrong by the phone’s time-zone offset | `AuthService.IsLoggedInAsync` | Parse with `DateTimeStyles.RoundtripKind` and compare in UTC |
| 4 | Offline use is mostly missing: only the current and next videos are downloaded | `ShortsViewModel.CacheVideo` | Download the whole playlist up front |
| 5 | A swipe to an undownloaded video shows a blank screen until the full file arrives, and ignores swipes meanwhile | `MainPage.AnimateAndSwitchAsync` | Download first; add a time limit and an error state |
| 6 | Every video loops, and the list wraps at both ends | `MainPage.xaml`, `ShortsViewModel.Next` and `Previous` | Intended in Loop, with the timer added. In Learn, turn repeat and wrapping off. |
| 7 | A trailing space after the email, common with phone keyboards, is rejected as invalid | `LoginViewModel.LoginAsync` | Trim before checking |
| 8 | A replaced video file keeps playing the old copy, and a rename appears only after a restart | `MediaCacheService.GetCachePath`, `ShortsViewModel.LoadOrSyncAsync` | Add a version to the file name; compare names as well as IDs |
| 9 | New videos are checked for only when the player is first opened | `MainPage.OnAppearing` | Also check when the app returns to the front |
| 10 | If secure storage fails, the sign-in token is saved as plain text | `SecureStorageService` | Fail and ask for sign-in again |
| 11 | When the server rejects a sign-in, the old account’s videos stay on the phone for the next account | `ApiService.HandleUnauthorized` | Clear them only when a different account signs in |

**Checks for the fixes to bugs 1–5 and 11**

- [ ] The project builds for Android with no errors
- [ ] Bug 1: Force Sync in airplane mode says it couldn’t check, and every saved video still plays
- [ ] Bug 2: with an expired sign-in, the app opens to saved videos and asks for a parent to sign in
- [ ] Bug 2: a wrong password on that sign-in leaves the saved videos in place
- [ ] Bug 3: with the phone set to India time, sign-in expires at the time the server set
- [ ] Bug 4: after a few minutes on Wi-Fi, every video plays in airplane mode, up to the 500 MB cap
- [ ] Bug 5: on a slow connection, a swipe keeps the current video playing and shows a message, never a blank screen
- [ ] Bug 11: signing in with a different account removes the first account’s videos

## Children’s data in India

India’s data protection law starts to bite in mid-May 2027, so build for it now. Get a lawyer’s advice before hosting other families’ data.

- **Under 18 is a child.** [Verified parental consent](https://www.amsshardul.com/insight/enforcement-of-the-dpdp-act-and-notification-of-the-dpdp-rules/) is needed before using a child’s personal data.
- **Tracking and behavioural monitoring of children are banned**, and so are [ads targeted at them](https://bestmediainfo.com/mediainfo/mediainfo-digital/dpdp-rules-targeted-ads-children-under-18-may-2027-brands-12916938).
- **Open question for the lawyer:** do minutes used and lesson progress count as monitoring? They are needed for the limit and Carry on, so store only today’s minutes and the last step.
- **Self-hosting:** ask whether a family running its own server is exempt, and what changes once you host it for them.
- **Collect little:** nickname and age group only. No birth date, photo, school or location.

## Build order

Learn comes before Loop, because Loop mostly exists already. Finish each step before starting the next.

1. Build the app with the written fixes for bugs 1–5 and 11, and pass their checks.
2. Review the server code, then close the security gaps in the Backend plan tab.
3. Add chapters, lessons and steps to the server and portal.
4. Film the five Paper lessons.
5. Build the four tabs, Learn and the lesson player.
6. Add children, ages, the PIN and both limits.
7. Add shuffle and the timer to Loop.
8. Add server setup, change server, sign-out and full reset.
9. Try it with families you don’t know before filming more.

**Don’t release until all of these pass on a phone**

- [ ] A child can’t reach Settings or the portal without the parent’s PIN or password
- [ ] No default password works, and a video link doesn’t open without signing in
- [ ] Loop closes when its time ends and stays closed after a restart
- [ ] Using all of Loop’s time leaves Learn’s minutes unchanged
- [ ] Learn finishes the current step, saves it, and offers Carry on tomorrow
- [ ] Both limits hold in airplane mode, and after reinstalling and signing in again
- [ ] More time doesn’t apply today; less time applies at once
- [ ] Turning Loop off hides its tab
- [ ] Each age group shows only its own lessons
- [ ] A saved lesson plays start to finish in airplane mode
- [ ] Checking for videos in airplane mode deletes nothing
- [ ] After a PIN change the old PIN is refused
- [ ] Sign out keeps the server address; full reset opens an empty Server setup
- [ ] A video filmed on an iPhone and on an Android phone both play

## Agent skills

Three skills carry these rules into Claude Code. They are in the handoff zip under `.claude/skills`.

| Skill | Use it when |
| --- | --- |
| `loop-build` | Changing the app: tabs, player, lessons, limits, PIN or reset |
| `loop-backend` | Changing the server: login, roles, lessons, sync, uploads or the portal |
| `loop-release-check` | Before giving a build to any family |

These guidelines are the source. If a rule changes here, change the skill too.
