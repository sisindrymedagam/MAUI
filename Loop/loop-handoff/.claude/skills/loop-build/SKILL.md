---
name: loop-build
description: Use when adding or changing Loop app code or screens, including the Home, Loop, Learn and Settings tabs, the player, lessons, screen time, ages, sync, sign-in, server address, PIN, sign-out or full reset.
---

# Build the Loop app

Loop is a self-hosted .NET 10 MAUI app, Android first. Loop is an endless feed of the family's own videos that closes by timer. Learn is short lessons that end with something made. Learn matters more.

## Before writing code

1. Read the files you will change. Do not assume an earlier bug fix is present; check the code.
2. If `docs/loop/guidelines.md` exists, read the sections that apply. It overrides this skill.
3. If `docs/loop/screens/png` exists, open the picture of each screen you will change.
4. State which screens and rules the change touches. If a request breaks a rule below, say so and stop for a decision.

## Rules that never bend

- No automatic play into the next video, tracking-based recommendations, likes, streaks, badges, comments, ads, notifications or search.
- Lessons never earn Loop time.
- Loop and Learn have separate limits. Loop can never use Learn's minutes.
- When Loop's time ends, it closes at once and stays closed until tomorrow, including after a restart.
- The Settings tab always opens the PIN check.
- A failed or offline sync never deletes a saved video or lesson.
- An expired sign-in never deletes saved content. Ask for sign-in only when syncing.
- Never show a raw error, server response or file path.

## Screens

1 Server setup, 2 Sign in, 3 Set PIN, 4 Add child, 5 Home, 6 Loop, 7 Learn, 8 Settings, 9 Loop paused, 10 Loop time over, 11 No Loop videos yet, 12 Chapter, 13 Lesson info, 14 Lesson step, 15 Step finished, 16 Lesson made, 17 Learn time over, 18 Lesson step for ages 3-4, 19 PIN check, 20 Screen time, 21 Child and age, 22 Change PIN, 23 Change server, 24 Sign out, 25 Full reset, 26 Getting ready, 27 Offline.

- Setup runs 1 to 4, then 26, then 5.
- Loop: 6 to 10 when time ends; 10 offers Learn.
- Learn: 7, 12, 13, 14, 15, back to 14 for the next step, then 16, then 5.
- Settings: 19, 8, then 20 to 25. Sign out goes to 2. Full reset goes to 1.
- The tab bar is hidden on 13 to 16 and 18.

## Player

| | Loop | Learn |
| --- | --- | --- |
| Swipe up / down | Next / previous video | Next / previous step |
| Video ends | Repeats until they swipe | Stops on the last frame, shows screen 15 |
| Order | Shuffled, none repeated within the last 10 | Fixed |
| After the last | Shuffles again | Screen 16 |

- Tap pauses or plays.
- Swipe out: translate 200 ms and fade 150 ms, `CubicIn`. Swipe in: translate 220 ms and fade 180 ms, `CubicOut`, after `MediaOpened`. Then ignore input for 120 ms.
- Pause dims to 35% over 250 ms. Resume fades out over 200 ms, then hides the overlay. Step finished dims to 60% over 250 ms.
- Skip animations when the phone has them turned off.
- `Aspect="AspectFit"`, portrait only. `ShouldLoopPlayback` is true in Loop and false in Learn.

## Lessons

- 2 or 3 steps, up to 60 seconds each. A lesson starts only when all its steps are saved on the phone.
- Buttons: Replay, Slower (half speed), Need (materials). Screen 15 has Next step, Replay and I'm stuck.
- Save progress after each step. Home shows an unfinished lesson first with Carry on.
- Ages 3-4: read each step aloud, larger text, only Replay and Listen. Ages 9-12: add the step's extra tip.
- Show only lessons for the child's age group.

## Screen time

- Loop: Off to 30 minutes. Learn: 10 to 60. Steps of 5. Off hides the Loop tab.
- Starting values: ages 3-4 Loop off, Learn 15; ages 5-8 Loop 15, Learn 30; ages 9-12 Loop 20, Learn 40.
- Count only playing video. Replays count; paused and making time do not.
- Loop at zero stops at once. Learn at zero finishes the current step, saves it, then shows screen 17.
- Less time applies on leaving Settings. More time starts tomorrow.
- The phone and portal can both change limits; the server keeps the latest change by its own clock.
- Use the higher of the phone's and server's minutes for today. Fetch them after sign-in, before playing anything. The day follows the family's time zone from the server.

## PIN

- Four digits, stored as a salted hash in secure storage. Never log it or send it to the server.
- Reject the current PIN, four repeated digits and runs such as 1234 or 4321.
- Five wrong tries lock it for five minutes, counted across screens 19 and 22 and kept after a restart.
- Reset a forgotten PIN only with the account password, online. Keep content and today's minutes.
- Lock Settings again when the app leaves the screen.

## Sign out and full reset

| Data | Sign out | Full reset |
| --- | --- | --- |
| Server address | Keep | Erase |
| Sign-in and PIN | Erase | Erase |
| Saved videos and lessons | Erase | Erase |
| Today's minutes and progress | Keep on phone | Erase on phone, keep on server |
| Other phone settings | Erase | Erase |

- On sign-out, remove named keys. Never call `Preferences.Clear()`; only full reset may clear everything.
- Send unsent minutes and progress first. If that fails, warn the parent and let them continue.
- If a reset is interrupted, finish it at the next launch before showing any screen.
- Keep the server address in one place. Accept HTTPS only. Replace it only after the new one passes the test.
- If secure storage fails, ask for sign-in again. Never fall back to plain text.

## Look

- Child screens: background `#12262B`, card `#1C363C`, text `#F3F1E7`, quiet text `#B9CACA`. Loop buttons `#F6B73C`, Learn buttons `#8FD6C2`, both with dark text.
- Parent screens: background `#F1F5F4`, card `#FFFFFF`, text `#12262B`, quiet text `#48605F`, button `#0E6B66` with white text, destructive `#A32D22`.
- Open Sans. Nothing under 14. Buttons at least 44 high; the child's main button is 60.

## Finish

1. Build for Android. If you cannot build, say so plainly.
2. Add or update tests for sign-in, sync, limits and lesson progress.
3. Report what changed, what was tested and what was not. Code that was only written is not "done".
